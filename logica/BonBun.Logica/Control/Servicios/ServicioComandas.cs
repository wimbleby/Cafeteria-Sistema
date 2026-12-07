
namespace BonBun.Control.Servicios;

/// <summary>
/// Comandas de barra y cocina: lo que hay que preparar en cada sector, del
/// más viejo al más nuevo, con su cambio de estado.
///
/// Los pedidos de mostrador, retiro y delivery avanzan solos: cuando barra o
/// cocina empiezan, pasan a "en preparación"; cuando todo está listo, a
/// "listo". En las mesas, lo listo queda marcado para que el mozo lo lleve.
/// Los pedidos de la app aparecen recién cuando el local los acepta.
/// </summary>
public sealed class ServicioComandas
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloPedidos pedidos;
    private readonly ServicioInventario inventario;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioComandas(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloPedidos pedidos,
        ServicioInventario inventario,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.pedidos = pedidos;
        this.inventario = inventario;
        this.actor = actor;
        this.reloj = reloj;
    }

    /// <summary>Lo listo se sigue viendo un rato, por si hubo un error y hay que volverlo atrás.</summary>
    public static readonly TimeSpan ListosVisibles = TimeSpan.FromMinutes(15);

    private static readonly string[] EstadosConComanda =
        [EstadosPedido.Abierto, EstadosPedido.CuentaPedida, EstadosPedido.Confirmado, EstadosPedido.EnPreparacion, EstadosPedido.Listo, EstadosPedido.EnCamino];

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    private bool AtiendeSector(string sector) => sector switch
    {
        Sectores.Barra => actor.Tiene(Permisos.ComandasBarra),
        Sectores.Cocina => actor.Tiene(Permisos.ComandasCocina),
        _ => false,
    };

    public async Task<Resultado<IReadOnlyList<ComandaDto>>> listar(long sucursalId, string? sector)
    {
        var s = sector?.Trim().ToUpperInvariant() ?? "";
        if (s is not (Sectores.Barra or Sectores.Cocina))
            return Error.Validacion(new ErroresValidacion().Agregar("sector", "El sector es BARRA o COCINA."));
        if (!AtiendeSector(s)) return Error.Prohibido("No tenés permiso para las comandas de ese sector.");
        if (!VeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");

        var filas = await pedidos.listarComandas(sucursalId, s, Ahora - ListosVisibles);
        return filas.GroupBy(f => f.PedidoId)
            .Select(g =>
            {
                var f = g.First();
                return new ComandaDto(f.PedidoId, f.Numero, f.Canal, f.MesaNumero, f.Nombre, f.EstadoPedido,
                    g.Min(x => x.CreadoEn),
                    g.Select(x => new ComandaItemDto(x.ItemId, x.Ronda, x.Producto, x.Variante, x.Complementos, x.Cantidad, x.Notas, x.Estado,
                        x.CreadoEn, x.IniciadoEn, x.ListoEn)).ToList());
            })
            .OrderBy(c => c.Items.All(i => i.Estado == EstadosItem.Listo)) // lo listo, al final
            .ThenBy(c => c.CreadoEn)
            .ToList();
    }

    public async Task<Resultado> cambiarEstadoItem(long itemId, PeticionEstadoItem p)
    {
        var nuevo = p.Estado?.Trim().ToUpperInvariant() ?? "";
        if (nuevo is not (EstadosItem.Pendiente or EstadosItem.EnPreparacion or EstadosItem.Listo))
            return Error.Validacion(new ErroresValidacion().Agregar("estado", "El estado es PENDIENTE, EN_PREPARACION o LISTO."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var item = await pedidos.obtenerItem(itemId);
        var pedido = item is null ? null : await pedidos.obtener(item.PedidoId, bloquearFila: true);
        // Con el pedido bloqueado, se relee el producto (todo cambio de productos bloquea primero su pedido).
        if (pedido is not null) item = await pedidos.obtenerItem(itemId);
        if (item is null || pedido is null || !VeSucursal(pedido.SucursalId) || item.Anulado)
            return Error.NoEncontrado("Ese producto ya no está en preparación.");
        if (!AtiendeSector(item.Sector)) return Error.Prohibido("No tenés permiso para las comandas de ese sector.");
        if (!EstadosConComanda.Contains(pedido.Estado)) return Error.Conflicto("Ese pedido ya no está en curso.");
        if (item.Estado == nuevo) return Resultado.Ok();
        if (!EstadosItem.PuedePasar(item.Estado, nuevo)) return Error.Conflicto("Ese producto ya no se puede cambiar.");

        var ahora = Ahora;
        await pedidos.cambiarEstadoItem(item.Id, nuevo, ahora);
        await avanzarPedido(pedido, ahora);
        await tx.confirmar();
        return Resultado.Ok();
    }

    /// <summary>
    /// Un producto salió mal y se tira: lo que llevaba se descuenta del stock como merma
    /// y vuelve a "por preparar" para rehacerlo.
    /// </summary>
    public async Task<Resultado> desechar(long itemId, PeticionDesechar p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is null || motivo.Length > 150)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá qué pasó (hasta 150 caracteres)."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var item = await pedidos.obtenerItem(itemId);
        var pedido = item is null ? null : await pedidos.obtener(item.PedidoId, bloquearFila: true);
        if (pedido is not null) item = (await pedidos.listarItems([pedido.Id])).FirstOrDefault(i => i.Id == itemId);
        if (item is null || pedido is null || !VeSucursal(pedido.SucursalId) || item.Anulado)
            return Error.NoEncontrado("Ese producto ya no está en preparación.");
        if (!AtiendeSector(item.Sector)) return Error.Prohibido("No tenés permiso para las comandas de ese sector.");
        if (!EstadosConComanda.Contains(pedido.Estado)) return Error.Conflicto("Ese pedido ya no está en curso.");
        if (item.Estado is not (EstadosItem.EnPreparacion or EstadosItem.Listo))
            return Error.Conflicto("Ese producto todavía no se empezó a preparar: no hay nada que tirar.");

        var ahora = Ahora;
        await inventario.desechar(pedido, item, motivo, ahora);
        await pedidos.cambiarEstadoItem(item.Id, EstadosItem.Pendiente, ahora);
        if (pedido.Canal != CanalesPedido.Salon && pedido.Estado == EstadosPedido.Listo)
        {
            // Hay que rehacer algo: el pedido vuelve a preparación.
            await pedidos.actualizarEstado(pedido.Id, EstadosPedido.EnPreparacion, null, null, ahora);
            await pedidos.insertarHistorial(pedido.Id, pedido.Estado, EstadosPedido.EnPreparacion, actor.UsuarioId,
                $"Se rehace {item.NombreProducto}", ahora);
        }
        await tx.confirmar();
        return Resultado.Ok();
    }

    /// <summary>Marca listo todo lo del sector en ese pedido (un toque para la comanda entera).</summary>
    public async Task<Resultado> marcarListo(long pedidoId, string? sector)
    {
        var s = sector?.Trim().ToUpperInvariant() ?? "";
        if (s is not (Sectores.Barra or Sectores.Cocina))
            return Error.Validacion(new ErroresValidacion().Agregar("sector", "El sector es BARRA o COCINA."));
        if (!AtiendeSector(s)) return Error.Prohibido("No tenés permiso para las comandas de ese sector.");

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(pedidoId, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (!EstadosConComanda.Contains(pedido.Estado)) return Error.Conflicto("Ese pedido ya no está en curso.");
        var ahora = Ahora;
        foreach (var item in (await pedidos.listarItems([pedido.Id]))
                 .Where(i => !i.Anulado && i.Sector == s && i.Estado is EstadosItem.Pendiente or EstadosItem.EnPreparacion))
            await pedidos.cambiarEstadoItem(item.Id, EstadosItem.Listo, ahora);
        await avanzarPedido(pedido, ahora);
        await tx.confirmar();
        return Resultado.Ok();
    }

    /// <summary>Mostrador, retiro y delivery: el pedido sigue a sus productos (empezado → en preparación; todo listo → listo).</summary>
    private async Task avanzarPedido(Pedido pedido, DateTime ahora)
    {
        if (pedido.Canal == CanalesPedido.Salon) return;
        var items = (await pedidos.listarItems([pedido.Id])).Where(i => !i.Anulado).ToList();
        if (items.Count == 0) return;
        string? destino = null;
        if (items.All(i => i.Estado is EstadosItem.Listo or EstadosItem.Entregado)
            && pedido.Estado is EstadosPedido.Confirmado or EstadosPedido.EnPreparacion)
            destino = EstadosPedido.Listo;
        else if (pedido.Estado == EstadosPedido.Confirmado
                 && items.Any(i => i.Sector != Sectores.Mostrador && i.Estado is EstadosItem.EnPreparacion or EstadosItem.Listo))
            destino = EstadosPedido.EnPreparacion;
        if (destino is null) return;
        await pedidos.actualizarEstado(pedido.Id, destino, null, null, ahora);
        await pedidos.insertarHistorial(pedido.Id, pedido.Estado, destino, actor.UsuarioId,
            destino == EstadosPedido.Listo ? "Todo listo en barra y cocina" : "Empezó la preparación", ahora);
        pedido.Estado = destino;
    }
}
