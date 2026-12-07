
namespace BonBun.Control.Servicios;

/// <summary>
/// Mesas del salón. El estado (libre, ocupada, cuenta pedida) sale del pedido
/// abierto en cada mesa. No se puede desactivar una mesa ocupada.
/// </summary>
public sealed class ServicioMesas
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloMesas mesas;
    private readonly modeloPedidos pedidos;
    private readonly modeloSucursales sucursales;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioMesas(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloMesas mesas,
        modeloPedidos pedidos,
        modeloSucursales sucursales,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.mesas = mesas;
        this.pedidos = pedidos;
        this.sucursales = sucursales;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoMesasPorLote = 100;

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    public async Task<Resultado<IReadOnlyList<MesaDto>>> listar(long sucursalId)
    {
        if (await sucursales.obtenerPorId(sucursalId) is null || !VeSucursal(sucursalId))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var abiertos = (await pedidos.pedidosAbiertosEnMesas(sucursalId)).ToDictionary(p => p.MesaId);
        return Resultado<IReadOnlyList<MesaDto>>.Ok((await mesas.listar(sucursalId)).OrderBy(m => m.Numero)
            .Select(m => ADto(m, abiertos.GetValueOrDefault(m.Id))).ToList());
    }

    public async Task<Resultado<MesaDto>> crear(PeticionMesa p)
    {
        var errores = Validar(p.Numero, p.Capacidad);
        if (errores.HayErrores) return Error.Validacion(errores);
        if (p.SucursalId is not { } sucursalId || await sucursales.obtenerPorId(sucursalId) is null || !VeSucursal(sucursalId))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        if (await mesas.existeNumero(sucursalId, p.Numero!.Value))
            return Error.Conflicto($"Ya existe la mesa {p.Numero}.");

        var mesa = new Mesa { SucursalId = sucursalId, Numero = p.Numero.Value, Capacidad = p.Capacidad ?? 4, Activa = p.Activa ?? true };
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            mesa.Id = await mesas.insertar(mesa, reloj.GetUtcNow().UtcDateTime);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto($"Ya existe la mesa {p.Numero}.");
        }
        await auditor.registrar(AccionesAuditoria.MesaCreada, ResultadosAuditoria.Exito, "mesa", mesa.Id,
            detalle: new { mesa.Numero, mesa.Capacidad }, sucursalId: sucursalId);
        await tx.confirmar();
        return ADto(mesa, null);
    }

    /// <summary>Crea varias mesas de una vez (por ejemplo de la 1 a la 40). Las que ya existen se saltean.</summary>
    public async Task<Resultado<IReadOnlyList<MesaDto>>> crearLote(PeticionMesasLote p)
    {
        var errores = new ErroresValidacion()
            .AgregarSi(p.Desde is not (>= 1 and <= 9999), "desde", "El primer número debe estar entre 1 y 9999.")
            .AgregarSi(p.Hasta is not (>= 1 and <= 9999), "hasta", "El último número debe estar entre 1 y 9999.")
            .AgregarSi(p.Capacidad is not (>= 1 and <= 50), "capacidad", "La capacidad debe estar entre 1 y 50 personas.");
        if (!errores.HayErrores && p.Hasta < p.Desde) errores.Agregar("hasta", "El último número no puede ser menor que el primero.");
        if (!errores.HayErrores && p.Hasta - p.Desde + 1 > MaximoMesasPorLote)
            errores.Agregar("hasta", $"Se pueden crear hasta {MaximoMesasPorLote} mesas por vez.");
        if (errores.HayErrores) return Error.Validacion(errores);
        if (p.SucursalId is not { } sucursalId || await sucursales.obtenerPorId(sucursalId) is null || !VeSucursal(sucursalId))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var existentes = (await mesas.listar(sucursalId)).Select(m => m.Numero).ToHashSet();
        var creadas = new List<int>();
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        for (var n = p.Desde!.Value; n <= p.Hasta!.Value; n++)
        {
            if (existentes.Contains(n)) continue;
            await mesas.insertar(new Mesa { SucursalId = sucursalId, Numero = n, Capacidad = p.Capacidad!.Value, Activa = true }, ahora);
            creadas.Add(n);
        }
        if (creadas.Count > 0)
            await auditor.registrar(AccionesAuditoria.MesaCreada, ResultadosAuditoria.Exito, "sucursal", sucursalId,
                detalle: new { mesas = creadas, p.Capacidad }, sucursalId: sucursalId);
        await tx.confirmar();
        return await listar(sucursalId);
    }

    public async Task<Resultado<MesaDto>> actualizar(long id, PeticionMesa p)
    {
        var errores = Validar(p.Numero, p.Capacidad);
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var mesa = await mesas.obtener(id, bloquearFila: true);
        if (mesa is null || !VeSucursal(mesa.SucursalId)) return Error.NoEncontrado("No existe la mesa.");
        var abierto = await pedidos.pedidoAbiertoEnMesa(mesa.Id);
        var activa = p.Activa ?? mesa.Activa;
        if (!activa && abierto is not null)
            return Error.Conflicto($"La mesa {mesa.Numero} está ocupada: cerrala antes de desactivarla.");
        if (p.Numero != mesa.Numero && await mesas.existeNumero(mesa.SucursalId, p.Numero!.Value, mesa.Id))
            return Error.Conflicto($"Ya existe la mesa {p.Numero}.");

        var antes = new { mesa.Numero, mesa.Capacidad, mesa.Activa };
        mesa.Numero = p.Numero!.Value;
        mesa.Capacidad = p.Capacidad ?? mesa.Capacidad;
        mesa.Activa = activa;
        await mesas.actualizar(mesa, reloj.GetUtcNow().UtcDateTime);
        await auditor.registrar(AccionesAuditoria.MesaActualizada, ResultadosAuditoria.Exito, "mesa", mesa.Id,
            detalle: new { antes, despues = new { mesa.Numero, mesa.Capacidad, mesa.Activa } }, sucursalId: mesa.SucursalId);
        await tx.confirmar();
        return ADto(mesa, abierto);
    }

    private static ErroresValidacion Validar(int? numero, int? capacidad) => new ErroresValidacion()
        .AgregarSi(numero is not (>= 1 and <= 9999), "numero", "El número de mesa debe estar entre 1 y 9999.")
        .AgregarSi(capacidad is not null and not (>= 1 and <= 50), "capacidad", "La capacidad debe estar entre 1 y 50 personas.");

    private static MesaDto ADto(Mesa m, PedidoEnMesa? abierto) => new(
        m.Id, m.SucursalId, m.Numero, m.Capacidad, m.Activa,
        abierto is null ? "LIBRE" : abierto.Estado == EstadosPedido.CuentaPedida ? "CUENTA_PEDIDA" : "OCUPADA",
        abierto?.PedidoId, abierto?.Numero, abierto?.Comensales, abierto?.Total, abierto?.CreadoEn, abierto?.Pagado, (int)(abierto?.ItemsListos ?? 0));
}
