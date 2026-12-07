
namespace BonBun.Control.Servicios;

/// <summary>
/// Pedidos de todos los canales: salón (mesas), mostrador, retiro y delivery.
///
/// Reglas:
///  * Los precios los calcula el servidor con los de la sucursal y se guardan
///    en el pedido (si después cambia la carta, el pedido no cambia).
///  * Una mesa tiene a lo sumo un pedido abierto.
///  * Los estados siguen <see cref="MaquinaEstadosPedido"/> y cada cambio queda en el historial.
///  * Enviar dos veces el mismo pedido (misma clave de idempotencia) no lo duplica.
///  * El personal solo opera pedidos de sus sucursales (salvo "sucursales.todas").
///  * Delivery: dirección del cliente dentro del radio de la sucursal; envío fijo,
///    gratis desde el monto que fije la sucursal.
/// </summary>
public sealed class ServicioPedidos
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloPedidos pedidos;
    private readonly modeloMesas mesas;
    private readonly modeloSucursales sucursales;
    private readonly modeloUsuarios usuarios;
    private readonly modeloPerfiles perfiles;
    private readonly modeloDirecciones direcciones;
    private readonly modeloCaja cajas;
    private readonly ServicioInventario inventario;
    private readonly ServicioFidelizacion fidelizacion;
    private readonly ServicioPromociones promociones;
    private readonly ArmadorItems armador;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioPedidos(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloPedidos pedidos,
        modeloMesas mesas,
        modeloSucursales sucursales,
        modeloUsuarios usuarios,
        modeloPerfiles perfiles,
        modeloDirecciones direcciones,
        modeloCaja cajas,
        ServicioInventario inventario,
        ServicioFidelizacion fidelizacion,
        ServicioPromociones promociones,
        ArmadorItems armador,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.pedidos = pedidos;
        this.mesas = mesas;
        this.sucursales = sucursales;
        this.usuarios = usuarios;
        this.perfiles = perfiles;
        this.direcciones = direcciones;
        this.cajas = cajas;
        this.inventario = inventario;
        this.fidelizacion = fidelizacion;
        this.promociones = promociones;
        this.armador = armador;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoPedidosActivosPorCliente = 3;
    public const string AccionAgregarItems = "AGREGAR_ITEMS";
    public const string AccionAnularItem = "ANULAR_ITEM";
    public const string AccionCobrar = "COBRAR";
    public const string AccionEntregarListos = "ENTREGAR_LISTOS";
    public const string AccionIdentificarCliente = "IDENTIFICAR_CLIENTE";
    public const string AccionCupones = "CUPONES";
    public const string AccionPromociones = "PROMOCIONES";

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    private bool EsPersonal => actor.Tiene(Permisos.PedidosVer) || actor.Tiene(Permisos.PedidosCrear) || actor.Tiene(Permisos.PedidosGestionar);

    // =================================================================
    // Pedidos cargados en el local (mozo o caja)
    // =================================================================

    public async Task<Resultado<PedidoDto>> crearLocal(PeticionPedidoLocal p)
    {
        var canal = p.Canal?.Trim().ToUpperInvariant();
        var errores = new ErroresValidacion()
            .AgregarSi(canal is not (CanalesPedido.Salon or CanalesPedido.Mostrador), "canal", "Elegí si el pedido es para una mesa o de mostrador.")
            .AgregarSi(p.Comensales is < 1 or > 50, "comensales", "La cantidad de personas debe estar entre 1 y 50.")
            .AgregarSi(p.NombreCliente is { Length: > 80 }, "nombreCliente", "El nombre no puede superar los 80 caracteres.")
            .AgregarSi(p.Notas is { Length: > 300 }, "notas", "Las notas no pueden superar los 300 caracteres.")
            .AgregarSi(canal == CanalesPedido.Salon && p.MesaId is null, "mesaId", "Elegí la mesa.")
            .AgregarSi(canal == CanalesPedido.Mostrador && (p.Items ?? []).Count == 0, "items", "Agregá al menos un producto.");
        if (errores.HayErrores) return Error.Validacion(errores);

        if (p.SucursalId is not { } sucursalId || await sucursales.obtenerPorId(sucursalId) is not { Activa: true } sucursal || !VeSucursal(sucursalId))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");

        var clave = p.ClaveIdempotencia;
        if (clave is { } c && await pedidos.obtenerPorIdempotencia(actor.UsuarioId!.Value, c) is { } repetido)
            return await armarDto(repetido);

        var ahora = Ahora;
        var (items, erroresItems) = await armador.armar(sucursalId, p.Items ?? [], 1, actor.UsuarioId, ahora);
        if (erroresItems.HayErrores) return Error.Validacion(erroresItems);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        Mesa? mesa = null;
        if (canal == CanalesPedido.Salon)
        {
            mesa = await mesas.obtener(p.MesaId!.Value, bloquearFila: true);
            if (mesa is null || mesa.SucursalId != sucursalId)
                return Error.Validacion(new ErroresValidacion().Agregar("mesaId", "Esa mesa no es de esta sucursal."));
            if (!mesa.Activa)
                return Error.Validacion(new ErroresValidacion().Agregar("mesaId", $"La mesa {mesa.Numero} está desactivada."));
            if (await pedidos.pedidoAbiertoEnMesa(mesa.Id) is { } abierto)
                return Error.Conflicto($"La mesa {mesa.Numero} ya está ocupada (pedido #{abierto.Numero}).");
        }

        var subtotal = items.Sum(i => i.Subtotal);
        var pedido = new Pedido
        {
            SucursalId = sucursalId,
            FechaLocal = FechaLocal(sucursal, ahora),
            Canal = canal!,
            Origen = actor.Tiene(Permisos.CajaOperar) ? OrigenesPedido.Caja : OrigenesPedido.Mozo,
            Estado = MaquinaEstadosPedido.EstadoInicial(canal!),
            MesaId = mesa?.Id,
            Comensales = p.Comensales,
            NombreCliente = ReglasDatos.LimpiarOpcional(p.NombreCliente),
            Notas = ReglasDatos.LimpiarOpcional(p.Notas),
            Subtotal = subtotal,
            Total = subtotal,
            ClaveIdempotencia = clave,
            CreadoPorId = actor.UsuarioId,
            CreadoEn = ahora,
            ActualizadoEn = ahora,
        };
        pedido.Numero = await pedidos.siguienteNumero(sucursalId, pedido.FechaLocal);
        try
        {
            pedido.Id = await pedidos.insertar(pedido);
        }
        catch (ExcepcionDuplicado) when (clave is not null)
        {
            await tx.DisposeAsync();
            var existente = await pedidos.obtenerPorIdempotencia(actor.UsuarioId!.Value, clave.Value);
            return existente is null ? Error.Conflicto("No se pudo registrar el pedido. Probá de nuevo.") : await armarDto(existente);
        }
        foreach (var item in items)
        {
            item.PedidoId = pedido.Id;
            await pedidos.insertarItem(item);
        }
        await recalcular(pedido, ahora); // promociones automáticas
        await pedidos.insertarHistorial(pedido.Id, null, pedido.Estado, actor.UsuarioId, null, ahora);
        await tx.confirmar();
        return await armarDto(pedido);
    }

    /// <summary>Suma una ronda de productos a un pedido de mesa abierto (o con la cuenta pedida, que se reabre).</summary>
    public async Task<Resultado<PedidoDto>> agregarItems(long pedidoId, PeticionAgregarItems p)
    {
        if ((p.Items ?? []).Count == 0)
            return Error.Validacion(new ErroresValidacion().Agregar("items", "Agregá al menos un producto."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(pedidoId, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (pedido.Canal != CanalesPedido.Salon || pedido.Estado is not (EstadosPedido.Abierto or EstadosPedido.CuentaPedida))
            return Error.Conflicto("Solo se pueden sumar productos a una mesa abierta.");

        var ahora = Ahora;
        var ronda = await pedidos.ultimaRonda(pedido.Id) + 1;
        var (items, errores) = await armador.armar(pedido.SucursalId, p.Items!, ronda, actor.UsuarioId, ahora);
        if (errores.HayErrores) return Error.Validacion(errores);
        foreach (var item in items)
        {
            item.PedidoId = pedido.Id;
            await pedidos.insertarItem(item);
        }
        if (pedido.Estado == EstadosPedido.CuentaPedida)
        {
            await pedidos.actualizarEstado(pedido.Id, EstadosPedido.Abierto, null, null, ahora);
            await pedidos.insertarHistorial(pedido.Id, pedido.Estado, EstadosPedido.Abierto, actor.UsuarioId, "Se sumaron productos", ahora);
            pedido.Estado = EstadosPedido.Abierto;
        }
        await recalcular(pedido, ahora);
        await tx.confirmar();
        return await armarDto(pedido);
    }

    public async Task<Resultado<PedidoDto>> anularItem(long pedidoId, long itemId, PeticionAnularItem p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is null || motivo.Length > 200)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo (hasta 200 caracteres)."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(pedidoId, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (EstadosPedido.EsFinal(pedido.Estado)) return Error.Conflicto("El pedido ya está terminado.");
        var item = (await pedidos.listarItems([pedido.Id])).FirstOrDefault(i => i.Id == itemId);
        if (item is null) return Error.NoEncontrado("Ese producto no está en el pedido.");
        if (item.Anulado) return Error.Conflicto("Ese producto ya estaba anulado.");
        if (pedido.Total - item.Subtotal < pedido.Pagado)
            return Error.Conflicto("Ese producto ya está cobrado: primero anulá el cobro en Caja y después el producto.");

        var ahora = Ahora;
        await pedidos.anularItem(item.Id, motivo);
        await recalcular(pedido, ahora);
        if (pedido.Total < pedido.Pagado)
            return Error.Conflicto("Ese producto ya está cobrado: primero anulá el cobro en Caja y después el producto.");
        await auditor.registrar(AccionesAuditoria.ItemAnulado, ResultadosAuditoria.Exito, "pedido", pedido.Id, motivo,
            new { item.NombreProducto, item.Cantidad, item.Subtotal }, sucursalId: pedido.SucursalId);
        await tx.confirmar();
        return await armarDto(pedido);
    }

    public async Task<Resultado<PedidoDto>> cambiarEstado(long pedidoId, PeticionCambioEstadoPedido p)
    {
        var nuevo = p.Estado?.Trim().ToUpperInvariant() ?? "";
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is { Length: > 200 })
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "El motivo no puede superar los 200 caracteres."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(pedidoId, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (!MaquinaEstadosPedido.PuedePasar(pedido.Canal, pedido.Estado, nuevo))
            return Error.Conflicto($"El pedido está {NombreEstado(pedido.Estado)}: no puede pasar a {NombreEstado(nuevo)}.");
        if (!PuedeHacer(pedido, nuevo))
            return Error.Prohibido("No tenés permiso para ese cambio.");
        if (nuevo is EstadosPedido.Cancelado or EstadosPedido.Rechazado && motivo is null)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo."));
        if (ReglasCaja.ExigeCobroCompleto(nuevo) && pedido.Pagado < pedido.Total)
            return Error.Conflicto($"Falta cobrar {ReglasCaja.Saldo(pedido.Total, pedido.Pagado):N2}. Cobralo y después "
                                   + (nuevo == EstadosPedido.Cerrado ? "cerrá la mesa." : "marcalo entregado."));
        if (nuevo is EstadosPedido.Cancelado or EstadosPedido.Rechazado && pedido.Pagado > 0)
            return Error.Conflicto("El pedido tiene cobros: anulalos en Caja (devolución) antes de cancelarlo.");

        var ahora = Ahora;
        await pedidos.actualizarEstado(pedido.Id, nuevo,
            nuevo is EstadosPedido.Cancelado or EstadosPedido.Rechazado ? motivo : null,
            EstadosPedido.EsFinal(nuevo) ? ahora : null, ahora);
        await pedidos.insertarHistorial(pedido.Id, pedido.Estado, nuevo, actor.UsuarioId, motivo, ahora);
        if (nuevo is EstadosPedido.Entregado or EstadosPedido.Cerrado)
        {
            await pedidos.entregarItems(pedido.Id, [EstadosItem.Pendiente, EstadosItem.EnPreparacion, EstadosItem.Listo], ahora);
            // Pedido completo: sale del stock lo que llevan sus productos (según las recetas).
            await inventario.descontarPedido(pedido, ahora);
            // Y el cliente identificado suma sus puntos.
            await fidelizacion.acreditarPedido(pedido);
        }
        if (nuevo is EstadosPedido.Cancelado or EstadosPedido.Rechazado)
        {
            // Los cupones aplicados vuelven a estar disponibles.
            await fidelizacion.liberarCupones(pedido.Id);
            await recalcular(pedido, ahora);
        }
        if (nuevo is EstadosPedido.Cancelado or EstadosPedido.Rechazado)
            await auditor.registrar(nuevo == EstadosPedido.Cancelado ? AccionesAuditoria.PedidoCancelado : AccionesAuditoria.PedidoRechazado,
                ResultadosAuditoria.Exito, "pedido", pedido.Id, motivo, new { pedido.Numero, pedido.Canal, pedido.Total }, sucursalId: pedido.SucursalId);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    /// <summary>El mozo llevó a la mesa lo que estaba listo.</summary>
    public async Task<Resultado<PedidoDto>> entregarListos(long pedidoId)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(pedidoId, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (pedido.Canal != CanalesPedido.Salon || pedido.Estado is not (EstadosPedido.Abierto or EstadosPedido.CuentaPedida))
            return Error.Conflicto("Solo se entregan productos de una mesa abierta.");
        var cambiados = await pedidos.entregarItems(pedido.Id, [EstadosItem.Listo], Ahora);
        if (cambiados == 0) return Error.Conflicto("No hay productos listos para llevar.");
        await tx.confirmar();
        return await armarDto(pedido);
    }

    public async Task<Resultado<Paginado<PedidoResumenDto>>> listar(FiltroPedidos filtro)
    {
        if (filtro.SucursalId is { } s && !VeSucursal(s)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var (pagina, tamano) = Paginacion.Normalizar(filtro.Pagina, filtro.Tamano);
        var visibles = actor.Tiene(Permisos.SucursalesTodas) ? null : actor.SucursalIds;
        return await pedidos.listar(filtro with { Canal = filtro.Canal?.ToUpperInvariant(), Estado = filtro.Estado?.ToUpperInvariant() },
            pagina, tamano, visibles);
    }

    /// <summary>El personal ve los pedidos de sus sucursales; un cliente, solo los suyos.</summary>
    public async Task<Resultado<PedidoDto>> obtener(long id)
    {
        var pedido = await pedidos.obtener(id);
        if (pedido is null) return Error.NoEncontrado("No existe el pedido.");
        var esDelCliente = pedido.ClienteUsuarioId is { } c && c == actor.UsuarioId;
        if (!esDelCliente && !(actor.Tiene(Permisos.PedidosVer) && VeSucursal(pedido.SucursalId)))
            return Error.NoEncontrado("No existe el pedido.");
        return await armarDto(pedido);
    }

    // =================================================================
    // Pedidos del cliente desde la app (retiro o delivery)
    // =================================================================

    public async Task<Resultado<CotizacionPedidoDto>> cotizarCliente(PeticionPedidoCliente p)
    {
        var preparado = await prepararCliente(p);
        if (!preparado.Exito) return preparado.Error!;
        var x = preparado.Valor!;
        var cupones = await cuponesDelCliente(p.Cupones, x.Items);
        if (!cupones.Exito) return cupones.Error!;
        var (aplicados, entidades) = cupones.Valor;
        var descuentoCupones = aplicados.Sum(c => c.Descuento);
        var codigos = await codigosPromocion(p.CodigosPromocion);
        if (!codigos.Exito) return codigos.Error!;
        var calculadas = await promociones.calcular(
            new ContextoPromocion(0, x.Sucursal.Id, x.Tipo, OrigenesPedido.App, actor.UsuarioId, Ahora, x.Subtotal),
            x.Items, entidades.Select(c => new CuponEnPedido(c.Tipo, c.VarianteId)).ToList(), descuentoCupones,
            codigos.Valor!.Select(c => new PromocionForzada(c.Id, AplicacionesPromocion.Codigo)).ToList());
        var descuento = descuentoCupones + calculadas.Sum(c => c.Calculo.Descuento);
        return new CotizacionPedidoDto(x.Subtotal, x.CostoEnvio, x.Subtotal + x.CostoEnvio - descuento,
            x.Tipo == CanalesPedido.Delivery ? x.Sucursal.DeliveryGratisDesde : null, x.DistanciaKm,
            x.Items.Select(i => new ItemCotizadoDto(i.NombreProducto, i.NombreVariante, i.Complementos.Select(c => c.Nombre).ToList(),
                i.Cantidad, i.PrecioUnitario, i.Subtotal)).ToList(), descuento, aplicados,
            calculadas.Select(c => new PromocionAplicadaDto(c.Promo.Id, c.Promo.Nombre, c.Origen, c.Calculo.Descuento, c.Calculo.Detalle, null, null)).ToList());
    }

    public async Task<Resultado<PedidoDto>> crearCliente(PeticionPedidoCliente p)
    {
        var clave = p.ClaveIdempotencia;
        if (clave is { } c && await pedidos.obtenerPorIdempotencia(actor.UsuarioId!.Value, c) is { } repetido)
            return await armarDto(repetido);

        var preparado = await prepararCliente(p);
        if (!preparado.Exito) return preparado.Error!;
        var x = preparado.Valor!;
        var codigosPromo = await codigosPromocion(p.CodigosPromocion);
        if (!codigosPromo.Exito) return codigosPromo.Error!;
        var usuario = (await usuarios.obtenerPorId(actor.UsuarioId!.Value))!;
        if (x.Tipo == CanalesPedido.Delivery && string.IsNullOrWhiteSpace(usuario.Telefono))
            return Error.Validacion(new ErroresValidacion().Agregar("telefono",
                "Para delivery necesitamos un teléfono: agregalo en Mi cuenta y volvé a confirmar."));
        if (await pedidos.contarActivosDelCliente(usuario.Id) >= MaximoPedidosActivosPorCliente)
            return Error.Conflicto($"Ya tenés {MaximoPedidosActivosPorCliente} pedidos en curso. Esperá a que se entregue alguno para hacer otro.");

        var ahora = Ahora;
        var pedido = new Pedido
        {
            SucursalId = x.Sucursal.Id,
            FechaLocal = FechaLocal(x.Sucursal, ahora),
            Canal = x.Tipo,
            Origen = OrigenesPedido.App,
            Estado = MaquinaEstadosPedido.EstadoInicial(x.Tipo),
            ClienteUsuarioId = usuario.Id,
            NombreCliente = usuario.NombreCompleto,
            TelefonoContacto = usuario.Telefono,
            DireccionTexto = x.Direccion?.TextoCompleto,
            DireccionLatitud = x.Direccion?.Latitud,
            DireccionLongitud = x.Direccion?.Longitud,
            DistanciaKm = x.DistanciaKm,
            Notas = ReglasDatos.LimpiarOpcional(p.Notas),
            Subtotal = x.Subtotal,
            CostoEnvio = x.CostoEnvio,
            Total = x.Subtotal + x.CostoEnvio,
            ClaveIdempotencia = clave,
            CreadoPorId = usuario.Id,
            CreadoEn = ahora,
            ActualizadoEn = ahora,
        };

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        pedido.Numero = await pedidos.siguienteNumero(pedido.SucursalId, pedido.FechaLocal);
        try
        {
            pedido.Id = await pedidos.insertar(pedido);
        }
        catch (ExcepcionDuplicado) when (clave is not null)
        {
            await tx.DisposeAsync();
            var existente = await pedidos.obtenerPorIdempotencia(usuario.Id, clave.Value);
            return existente is null ? Error.Conflicto("No se pudo registrar el pedido. Probá de nuevo.") : await armarDto(existente);
        }
        foreach (var item in x.Items)
        {
            item.PedidoId = pedido.Id;
            item.Id = await pedidos.insertarItem(item);
        }
        if ((p.Cupones ?? []).Count > 0)
        {
            // Los cupones que eligió el cliente quedan aplicados (se validan de nuevo, ahora bloqueados).
            var cupones = await cuponesDelCliente(p.Cupones, x.Items);
            if (!cupones.Exito) return cupones.Error!;
            foreach (var aplicado in cupones.Valor.Aplicados)
                await fidelizacion.marcarCuponUsado((await fidelizacion.cuponPorCodigoParaUsar(aplicado.Codigo))!, pedido);
        }
        foreach (var promo in codigosPromo.Valor!)
            await promociones.guardarForzada(new PedidoPromocion
            {
                PedidoId = pedido.Id, PromocionId = promo.Id, Nombre = promo.Nombre, Origen = AplicacionesPromocion.Codigo,
                ClienteUsuarioId = usuario.Id, CreadoEn = ahora, ActualizadoEn = ahora,
            });
        await recalcular(pedido, ahora); // cupones y promociones
        await pedidos.insertarHistorial(pedido.Id, null, pedido.Estado, usuario.Id, null, ahora);
        await tx.confirmar();
        return await armarDto(pedido);
    }

    public async Task<Resultado<Paginado<PedidoResumenDto>>> listarMisPedidos(int? pagina, int? tamano)
    {
        var (p, t) = Paginacion.Normalizar(pagina, tamano);
        return await pedidos.listar(new FiltroPedidos(null, null, null, null, p, t), p, t, null, actor.UsuarioId!.Value);
    }

    /// <summary>El cliente puede cancelar mientras el local no lo aceptó.</summary>
    public async Task<Resultado<PedidoDto>> cancelarMio(long id)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(id, bloquearFila: true);
        if (pedido is null || pedido.ClienteUsuarioId != actor.UsuarioId) return Error.NoEncontrado("No existe el pedido.");
        if (pedido.Estado != EstadosPedido.Pendiente)
            return Error.Conflicto("El local ya aceptó tu pedido: para cancelarlo, comunicate con la sucursal.");
        var ahora = Ahora;
        const string motivo = "Cancelado por el cliente";
        await pedidos.actualizarEstado(pedido.Id, EstadosPedido.Cancelado, motivo, ahora, ahora);
        await pedidos.insertarHistorial(pedido.Id, pedido.Estado, EstadosPedido.Cancelado, actor.UsuarioId, motivo, ahora);
        await fidelizacion.liberarCupones(pedido.Id);
        await recalcular(pedido, ahora);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    private sealed record PedidoClientePreparado(
        Sucursal Sucursal, string Tipo, List<PedidoItem> Items, decimal Subtotal, decimal CostoEnvio, decimal? DistanciaKm, ClienteDireccion? Direccion);

    private async Task<Resultado<PedidoClientePreparado>> prepararCliente(PeticionPedidoCliente p)
    {
        var tipo = p.Tipo?.Trim().ToUpperInvariant();
        var errores = new ErroresValidacion()
            .AgregarSi(tipo is not (CanalesPedido.Retiro or CanalesPedido.Delivery), "tipo", "Elegí si lo retirás o te lo llevamos.")
            .AgregarSi((p.Items ?? []).Count == 0, "items", "Tu pedido está vacío.")
            .AgregarSi(p.Notas is { Length: > 300 }, "notas", "Las notas no pueden superar los 300 caracteres.");
        if (errores.HayErrores) return Error.Validacion(errores);

        var cliente = actor.UsuarioId is { } uid ? await perfiles.obtenerCliente(uid) : null;
        if (cliente is null) return Error.Prohibido("Los pedidos desde la app son para cuentas de cliente.");
        if (p.SucursalId is not { } sucursalId || await sucursales.obtenerPorId(sucursalId) is not { Activa: true } sucursal)
            return Error.NoEncontrado("No existe la sucursal o está cerrada.");

        decimal? distancia = null;
        ClienteDireccion? direccion = null;
        if (tipo == CanalesPedido.Retiro && !sucursal.RetiroActivo)
            return Error.Validacion(new ErroresValidacion().Agregar("tipo", $"{sucursal.Nombre} no toma pedidos para retirar por ahora."));
        if (tipo == CanalesPedido.Delivery)
        {
            if (!sucursal.DeliveryActivo)
                return Error.Validacion(new ErroresValidacion().Agregar("tipo", $"{sucursal.Nombre} no hace delivery por ahora."));
            direccion = p.DireccionId is { } did ? await direcciones.obtener(did) : null;
            if (direccion is null || direccion.ClienteId != cliente.Id || !direccion.Activa)
                return Error.Validacion(new ErroresValidacion().Agregar("direccionId", "Elegí una de tus direcciones."));
            // La distancia solo se controla si la sucursal y la dirección tienen coordenadas cargadas.
            if (sucursal.Latitud is not null && sucursal.Longitud is not null && direccion.Latitud is not null && direccion.Longitud is not null)
            {
                Punto local = new Punto(sucursal.Latitud.Value, sucursal.Longitud.Value);
                Punto destino = new Punto(direccion.Latitud.Value, direccion.Longitud.Value);
                distancia = local.distancia(destino);
                if (distancia > sucursal.DeliveryRadioKm)
                    return Error.Validacion(new ErroresValidacion().Agregar("direccionId",
                        $"Tu dirección está a {distancia:0.#} km y {sucursal.Nombre} entrega hasta {sucursal.DeliveryRadioKm:0.#} km. Podés pedir para retirar."));
            }
        }

        var (items, erroresItems) = await armador.armar(sucursal.Id, p.Items!, 1, actor.UsuarioId, Ahora);
        if (erroresItems.HayErrores) return Error.Validacion(erroresItems);
        var subtotal = items.Sum(i => i.Subtotal);
        var envio = tipo == CanalesPedido.Delivery ? ReglasDelivery.CostoEnvio(subtotal, sucursal.DeliveryCosto, sucursal.DeliveryGratisDesde) : 0;
        return new PedidoClientePreparado(sucursal, tipo!, items, subtotal, envio, distancia, direccion);
    }

    // =================================================================
    // Fidelización en el pedido: identificar al cliente y aplicar cupones
    // =================================================================

    /// <summary>Un pedido terminado sin cliente todavía puede sumar puntos si se identifica dentro de las 24 horas.</summary>
    private bool PuedeSumarDespues(Pedido pedido) =>
        EstadosPedido.EsFinal(pedido.Estado) && pedido.Estado is not (EstadosPedido.Cancelado or EstadosPedido.Rechazado)
        && pedido.ClienteUsuarioId is null && pedido.PuntosGanados is null
        && pedido.CerradoEn is { } cerrado && cerrado >= Ahora.AddHours(-ServicioFidelizacion.HorasParaSumarDespues);

    private async Task<Resultado<Pedido>> pedidoParaFidelizacion(long pedidoId)
    {
        var pedido = await pedidos.obtener(pedidoId, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (!ReglasFidelizacion.OrigenSumaPuntos(pedido.Origen))
            return Error.Conflicto("Los pedidos de otras plataformas (PedidosYa, Rappi…) no suman puntos ni aceptan cupones.");
        if (pedido.Estado is EstadosPedido.Cancelado or EstadosPedido.Rechazado) return Error.Conflicto("El pedido está cancelado.");
        return pedido;
    }

    /// <summary>La caja o el mozo identifican al cliente con su tarjeta (QR o código): el pedido suma sus puntos.</summary>
    public async Task<Resultado<PedidoDto>> identificarCliente(long pedidoId, PeticionCodigo p)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await pedidoParaFidelizacion(pedidoId);
        if (!r.Exito) return r.Error!;
        var pedido = r.Valor!;
        var tarjeta = await fidelizacion.tarjetaPorCodigo(p.Codigo);
        if (!tarjeta.Exito) return tarjeta.Error!;
        var (cuenta, datos) = tarjeta.Valor;
        if (pedido.ClienteUsuarioId is { } actual)
            return actual == cuenta.UsuarioId ? await armarDto(pedido) : Error.Conflicto("El pedido ya tiene otro cliente: quitalo primero.");
        var terminado = EstadosPedido.EsFinal(pedido.Estado);
        if (terminado && !PuedeSumarDespues(pedido))
            return Error.Conflicto($"Pasaron más de {ServicioFidelizacion.HorasParaSumarDespues} horas desde que se cerró: ese pedido ya no suma puntos.");
        await fidelizacion.asignarClientePedido(pedido.Id, cuenta.UsuarioId, datos.Nombre);
        pedido.ClienteUsuarioId = cuenta.UsuarioId;
        if (terminado) await fidelizacion.acreditarPedido(pedido);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    public async Task<Resultado<PedidoDto>> quitarCliente(long pedidoId)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await pedidoParaFidelizacion(pedidoId);
        if (!r.Exito) return r.Error!;
        var pedido = r.Valor!;
        if (pedido.ClienteUsuarioId is null) return await armarDto(pedido);
        if (pedido.Origen == OrigenesPedido.App) return Error.Conflicto("Es un pedido hecho desde la app: el cliente no se puede quitar.");
        if (EstadosPedido.EsFinal(pedido.Estado)) return Error.Conflicto("El pedido ya está terminado.");
        if ((await fidelizacion.cuponesDePedido(pedido.Id)).Count > 0) return Error.Conflicto("Primero quitá los cupones del cliente.");
        await fidelizacion.asignarClientePedido(pedido.Id, null, null);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    /// <summary>Aplica un cupón (de producto o de descuento). Si el pedido no tenía cliente, queda identificado con el dueño del cupón.</summary>
    public async Task<Resultado<PedidoDto>> aplicarCupon(long pedidoId, PeticionCodigo p)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await pedidoParaFidelizacion(pedidoId);
        if (!r.Exito) return r.Error!;
        var pedido = r.Valor!;
        if (EstadosPedido.EsFinal(pedido.Estado)) return Error.Conflicto("El pedido ya está terminado.");
        var cupon = await fidelizacion.cuponPorCodigoParaUsar(p.Codigo);
        if (cupon is not null && cupon.PedidoId == pedido.Id) return Error.Conflicto("Ese cupón ya está aplicado en este pedido.");
        var aplicados = await fidelizacion.cuponesDePedido(pedido.Id);
        if (fidelizacion.ValidarCuponParaPedido(cupon, pedido.ClienteUsuarioId, aplicados) is { } error) return error;
        if (pedido.ClienteUsuarioId is null)
        {
            await fidelizacion.asignarClientePedido(pedido.Id, cupon!.UsuarioId, await fidelizacion.nombreCliente(cupon.UsuarioId));
            pedido.ClienteUsuarioId = cupon.UsuarioId;
        }
        var ahora = Ahora;
        await fidelizacion.marcarCuponUsado(cupon!, pedido);
        await recalcular(pedido, ahora);
        var aplicado = (await fidelizacion.cuponesDePedido(pedido.Id)).First(c => c.Id == cupon!.Id);
        if (aplicado.Tipo == TiposRecompensa.Producto && aplicado.Descuento is null or 0)
            return Error.Validacion(new ErroresValidacion().Agregar("codigo",
                $"Para usar «{cupon!.Nombre}» el pedido tiene que tener ese producto: agregalo y volvé a aplicar el cupón."));
        if (pedido.Total < pedido.Pagado)
            return Error.Conflicto("El pedido ya está cobrado: con el descuento quedaría saldo a favor. Anulá el cobro en Caja y aplicá el cupón antes de cobrar.");
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    public async Task<Resultado<PedidoDto>> quitarCupon(long pedidoId, long cuponId)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await pedidoParaFidelizacion(pedidoId);
        if (!r.Exito) return r.Error!;
        var pedido = r.Valor!;
        if (EstadosPedido.EsFinal(pedido.Estado)) return Error.Conflicto("El pedido ya está terminado.");
        var cupon = (await fidelizacion.cuponesDePedido(pedido.Id)).FirstOrDefault(c => c.Id == cuponId);
        if (cupon is null) return Error.NoEncontrado("Ese cupón no está en el pedido.");
        await fidelizacion.liberarCupon(cupon);
        await recalcular(pedido, Ahora);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    /// <summary>Los cupones que el cliente quiere usar en su pedido de la app, con lo que descuenta cada uno.</summary>
    private async Task<Resultado<(IReadOnlyList<CuponAplicadoDto> Aplicados, IReadOnlyList<Cupon> Cupones)>> cuponesDelCliente(
        IReadOnlyList<string>? codigos, IReadOnlyList<PedidoItem> items)
    {
        if (codigos is null || codigos.Count == 0) return Resultado<(IReadOnlyList<CuponAplicadoDto>, IReadOnlyList<Cupon>)>.Ok(([], []));
        if (codigos.Count > 5) return Error.Validacion(new ErroresValidacion().Agregar("cupones", "Podés usar hasta 5 cupones por pedido."));
        var cupones = new List<Cupon>();
        foreach (var codigo in codigos.Select(ReglasFidelizacion.NormalizarCodigo).Distinct())
        {
            var cupon = await fidelizacion.cuponPorCodigoParaUsar(codigo);
            if (fidelizacion.ValidarCuponParaPedido(cupon, actor.UsuarioId, cupones) is { } error)
                return Error.Validacion(new ErroresValidacion().Agregar("cupones", error.Campos?.Values.SelectMany(m => m).FirstOrDefault() ?? error.Mensaje));
            cupones.Add(cupon!);
        }
        var descuentos = ReglasFidelizacion.Descuentos(
            cupones.Select(c => new CuponParaPedido(c.Id, c.Tipo, c.VarianteId, c.Porcentaje, c.Tope)).ToList(), ServicioFidelizacion.ItemsParaCupon(items));
        var sinProducto = cupones.FirstOrDefault(c => c.Tipo == TiposRecompensa.Producto && descuentos.GetValueOrDefault(c.Id) == 0);
        if (sinProducto is not null)
            return Error.Validacion(new ErroresValidacion().Agregar("cupones",
                $"Para usar «{sinProducto.Nombre}» sumá ese producto a tu pedido (o sacá el cupón)."));
        IReadOnlyList<CuponAplicadoDto> aplicados = cupones.Select(c => new CuponAplicadoDto(c.Id, c.Codigo, c.Nombre, c.Tipo, descuentos.GetValueOrDefault(c.Id))).ToList();
        return (aplicados, cupones);
    }

    /// <summary>Códigos de promoción que escribió el cliente (tienen que existir, ser de código y estar activos).</summary>
    private async Task<Resultado<IReadOnlyList<Promocion>>> codigosPromocion(IReadOnlyList<string>? codigos)
    {
        var lista = new List<Promocion>();
        foreach (var codigo in (codigos ?? []).Select(ReglasPromociones.NormalizarCodigo).Where(c => c.Length > 0).Distinct().Take(3))
        {
            var promo = await promociones.porCodigo(codigo);
            if (promo is not { Activa: true, Aplicacion: AplicacionesPromocion.Codigo })
                return Error.Validacion(new ErroresValidacion().Agregar("codigosPromocion", $"El código «{codigo}» no existe o no está vigente."));
            lista.Add(promo);
        }
        return lista;
    }

    // =================================================================
    // Promociones cargadas por la caja (código o manuales con motivo)
    // =================================================================

    private async Task<Resultado<Pedido>> pedidoParaPromocion(long pedidoId)
    {
        if (!actor.Tiene(Permisos.PromocionesAplicar)) return Error.Prohibido("No tenés permiso para aplicar promociones.");
        var r = await pedidoParaFidelizacion(pedidoId);
        if (!r.Exito) return r.Error!;
        if (EstadosPedido.EsFinal(r.Valor!.Estado)) return Error.Conflicto("El pedido ya está terminado.");
        return r.Valor!;
    }

    public async Task<Resultado<IReadOnlyList<PromocionDisponibleDto>>> promocionesDisponibles(long pedidoId)
    {
        var r = await pedidoParaPromocion(pedidoId);
        if (!r.Exito) return r.Error!;
        return Resultado<IReadOnlyList<PromocionDisponibleDto>>.Ok(await promociones.disponibles(r.Valor!));
    }

    public async Task<Resultado<PedidoDto>> aplicarPromocion(long pedidoId, PeticionAplicarPromocion p)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await pedidoParaPromocion(pedidoId);
        if (!r.Exito) return r.Error!;
        var pedido = r.Valor!;
        Promocion? promo;
        string origen;
        string? motivo = null;
        if (!string.IsNullOrWhiteSpace(p.Codigo))
        {
            promo = await promociones.porCodigo(p.Codigo);
            if (promo is not { Aplicacion: AplicacionesPromocion.Codigo, Activa: true })
                return Error.Validacion(new ErroresValidacion().Agregar("codigo", "Ese código no existe o no está vigente."));
            origen = AplicacionesPromocion.Codigo;
        }
        else
        {
            promo = p.PromocionId is { } id ? await promociones.porId(id) : null;
            if (promo is not { Aplicacion: AplicacionesPromocion.Manual, Activa: true })
                return Error.Validacion(new ErroresValidacion().Agregar("promocionId", "Elegí una promoción manual vigente."));
            motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
            if (motivo is not { Length: >= 3 and <= 200 })
                return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Contá por qué la aplicás (por ejemplo, «libreta universitaria vigente»)."));
            origen = AplicacionesPromocion.Manual;
        }
        if ((await promociones.dePedido(pedido.Id)).Any(x => x.PromocionId == promo.Id && x.Origen != AplicacionesPromocion.Automatica))
            return Error.Conflicto("Esa promoción ya está cargada en el pedido.");

        var ahora = Ahora;
        await promociones.guardarForzada(new PedidoPromocion
        {
            PedidoId = pedido.Id, PromocionId = promo.Id, Nombre = promo.Nombre, Origen = origen, Motivo = motivo,
            ClienteUsuarioId = pedido.ClienteUsuarioId, AplicadaPorId = actor.UsuarioId, CreadoEn = ahora, ActualizadoEn = ahora,
        });
        await recalcular(pedido, ahora);
        var resultado = (await promociones.dePedido(pedido.Id)).First(x => x.PromocionId == promo.Id);
        // Si no aplica, no queda cargada: se avisa por qué (la transacción se descarta).
        if (resultado.Descuento <= 0) return Error.Conflicto($"«{promo.Nombre}» no aplica: {resultado.Detalle}");
        if (pedido.Total < pedido.Pagado)
            return Error.Conflicto("El pedido ya está cobrado: con el descuento quedaría saldo a favor. Anulá el cobro en Caja y aplicá la promoción antes de cobrar.");
        await auditor.registrar(AccionesAuditoria.PromocionAplicada, ResultadosAuditoria.Exito, "pedido", pedido.Id, motivo,
            new { promocion = promo.Id, promo.Nombre, origen, resultado.Descuento }, sucursalId: pedido.SucursalId);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    public async Task<Resultado<PedidoDto>> quitarPromocion(long pedidoId, long promocionId)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await pedidoParaPromocion(pedidoId);
        if (!r.Exito) return r.Error!;
        var pedido = r.Valor!;
        var cargada = (await promociones.dePedido(pedido.Id)).FirstOrDefault(x => x.PromocionId == promocionId);
        if (cargada is null || cargada.Origen == AplicacionesPromocion.Automatica)
            return Error.NoEncontrado("Esa promoción no se cargó a mano en el pedido (las automáticas se calculan solas).");
        await promociones.quitarDePedido(pedido.Id, promocionId);
        await recalcular(pedido, Ahora);
        await auditor.registrar(AccionesAuditoria.PromocionQuitada, ResultadosAuditoria.Exito, "pedido", pedido.Id,
            detalle: new { promocion = promocionId, cargada.Nombre }, sucursalId: pedido.SucursalId);
        await tx.confirmar();
        return await armarDto((await pedidos.obtener(pedido.Id))!);
    }

    // =================================================================

    private bool PuedeHacer(Pedido pedido, string estado) => estado switch
    {
        EstadosPedido.Cancelado => actor.Tiene(Permisos.PedidosCancelar),
        EstadosPedido.Abierto or EstadosPedido.CuentaPedida => actor.Tiene(Permisos.PedidosCrear) || actor.Tiene(Permisos.PedidosGestionar),
        _ => actor.Tiene(Permisos.PedidosGestionar),
    };

    private async Task recalcular(Pedido pedido, DateTime ahora)
    {
        var items = await pedidos.listarItems([pedido.Id]);
        var subtotal = items.Where(i => !i.Anulado).Sum(i => i.Subtotal);
        var descuentoCupones = await fidelizacion.recalcularDescuento(pedido.Id, items);
        var cupones = await fidelizacion.cuponesDePedido(pedido.Id);
        var descuentoPromos = await promociones.recalcularPedido(pedido, items, subtotal, cupones, descuentoCupones);
        var descuento = descuentoCupones + descuentoPromos;
        pedido.Subtotal = subtotal;
        pedido.Descuento = descuento;
        pedido.Total = subtotal + pedido.CostoEnvio - descuento;
        await fidelizacion.actualizarImportesPedido(pedido.Id, pedido.Subtotal, pedido.Descuento, pedido.Total, ahora);
    }

    private static DateTime FechaLocal(Sucursal sucursal, DateTime utc)
    {
        var local = TimeZoneInfo.TryFindSystemTimeZoneById(sucursal.ZonaHoraria, out var zona)
            ? TimeZoneInfo.ConvertTimeFromUtc(utc, zona)
            : utc.AddHours(-3);
        return local.Date;
    }

    public static string NombreEstado(string estado) => estado switch
    {
        EstadosPedido.Abierto => "abierto",
        EstadosPedido.CuentaPedida => "con la cuenta pedida",
        EstadosPedido.Pendiente => "pendiente",
        EstadosPedido.Confirmado => "confirmado",
        EstadosPedido.EnPreparacion => "en preparación",
        EstadosPedido.Listo => "listo",
        EstadosPedido.EnCamino => "en camino",
        EstadosPedido.Entregado => "entregado",
        EstadosPedido.Cerrado => "cerrado",
        EstadosPedido.Cancelado => "cancelado",
        EstadosPedido.Rechazado => "rechazado",
        _ => estado.ToLowerInvariant(),
    };

    private async Task<PedidoDto> armarDto(Pedido pedido)
    {
        var sucursal = await sucursales.obtenerPorId(pedido.SucursalId);
        var items = await pedidos.listarItems([pedido.Id]);
        var historial = await pedidos.listarHistorial(pedido.Id);
        var mesa = pedido.MesaId is { } mid ? await mesas.obtener(mid) : null;
        var esPersonal = EsPersonal && VeSucursal(pedido.SucursalId);
        var cupones = await fidelizacion.cuponesAplicados(pedido.Id);
        var atiende = esPersonal && actor.Tiene(Permisos.FidelizacionAtender);
        var clientePrograma = atiende && pedido.ClienteUsuarioId is { } cu ? await fidelizacion.clienteDePedido(cu) : null;

        var acciones = new List<string>();
        if (esPersonal)
        {
            acciones.AddRange(MaquinaEstadosPedido.Siguientes(pedido.Canal, pedido.Estado).Where(e => PuedeHacer(pedido, e)));
            if (pedido.Canal == CanalesPedido.Salon && pedido.Estado is EstadosPedido.Abierto or EstadosPedido.CuentaPedida
                && actor.Tiene(Permisos.PedidosCrear))
                acciones.Add(AccionAgregarItems);
            if (!EstadosPedido.EsFinal(pedido.Estado) && actor.Tiene(Permisos.PedidosCancelar))
                acciones.Add(AccionAnularItem);
            if (actor.Tiene(Permisos.CajaOperar) && pedido.Pagado < pedido.Total
                && pedido.Estado is not (EstadosPedido.Pendiente or EstadosPedido.Cancelado or EstadosPedido.Rechazado or EstadosPedido.Entregado or EstadosPedido.Cerrado))
                acciones.Add(AccionCobrar);
            if (pedido.Canal == CanalesPedido.Salon && pedido.Estado is EstadosPedido.Abierto or EstadosPedido.CuentaPedida
                && actor.Tiene(Permisos.PedidosCrear) && items.Any(i => !i.Anulado && i.Estado == EstadosItem.Listo))
                acciones.Add(AccionEntregarListos);
            if (atiende && ReglasFidelizacion.OrigenSumaPuntos(pedido.Origen) && pedido.Estado is not (EstadosPedido.Cancelado or EstadosPedido.Rechazado))
            {
                if (!EstadosPedido.EsFinal(pedido.Estado))
                {
                    acciones.Add(AccionCupones);
                    if (actor.Tiene(Permisos.PromocionesAplicar)) acciones.Add(AccionPromociones);
                    if (pedido.ClienteUsuarioId is null) acciones.Add(AccionIdentificarCliente);
                }
                else if (PuedeSumarDespues(pedido)) acciones.Add(AccionIdentificarCliente);
            }
        }
        else if (pedido.ClienteUsuarioId == actor.UsuarioId && pedido.Estado == EstadosPedido.Pendiente)
        {
            acciones.Add(EstadosPedido.Cancelado);
        }

        return new PedidoDto(
            pedido.Id, pedido.Numero, pedido.SucursalId, sucursal?.Nombre ?? "", pedido.Canal, pedido.Origen, pedido.Estado,
            pedido.NombreCliente, mesa?.Numero, pedido.Comensales, pedido.NombreCliente,
            esPersonal || pedido.ClienteUsuarioId == actor.UsuarioId ? pedido.TelefonoContacto : null,
            pedido.DireccionTexto, pedido.DistanciaKm, pedido.Notas, pedido.Subtotal, pedido.CostoEnvio, pedido.Total,
            pedido.CreadoEn, pedido.ActualizadoEn, pedido.MotivoCancelacion,
            items.OrderBy(i => i.Ronda).ThenBy(i => i.Id).Select(i => new ItemPedidoDto(
                i.Id, i.Ronda, i.ProductoId, i.NombreProducto, i.NombreVariante, i.Complementos.Select(c => c.Nombre).ToList(),
                i.PrecioUnitario, i.Cantidad, i.Subtotal, i.Notas, i.Sector, i.Anulado, i.MotivoAnulacion, i.Estado)).ToList(),
            historial.Select(h => new HistorialPedidoDto(h.EstadoAnterior, h.EstadoNuevo, h.UsuarioNombre, h.Motivo, h.OcurridoEn)).ToList(),
            acciones, pedido.Pagado, ReglasCaja.Saldo(pedido.Total, pedido.Pagado),
            esPersonal ? await cajas.listarPagosDePedido(pedido.Id) : [],
            pedido.Descuento, cupones, clientePrograma, pedido.PuntosGanados, await promociones.dePedido(pedido.Id));
    }
}
