
namespace BonBun.Control.Servicios;

/// <summary>
/// Proveedores y órdenes de compra.
///
/// Circuito: la inicia quien gestiona compras (los gerentes) como borrador,
/// la envía a aprobación, la aprueba (o rechaza con motivo) el encargado de
/// esa sucursal, y al llegar la mercadería se registra lo recibido (con
/// precio y vencimiento): entra al stock como compra.
///
/// Reglas de aprobación:
///  * Aprueba quien tiene "compras.aprobar" y la sucursal asignada.
///  * Quien puede iniciar compras ("compras.gestionar") no aprueba: así la
///    aprobación es siempre del encargado, y nadie aprueba lo que pidió.
/// </summary>
public sealed class ServicioCompras
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloCompras compras;
    private readonly modeloInventario inventario;
    private readonly modeloSucursales sucursales;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioCompras(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloCompras compras,
        modeloInventario inventario,
        modeloSucursales sucursales,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.compras = compras;
        this.inventario = inventario;
        this.sucursales = sucursales;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoLineas = 60;

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    /// <summary>El encargado de esa sucursal (con la sucursal asignada, que no inicia compras).</summary>
    private bool PuedeAprobar(OrdenCompra o) =>
        actor.Tiene(Permisos.ComprasAprobar) && !actor.Tiene(Permisos.ComprasGestionar)
        && actor.SucursalIds.Contains(o.SucursalId) && o.CreadoPorId != actor.UsuarioId;

    // =================================================================
    // Proveedores
    // =================================================================

    public async Task<Resultado<IReadOnlyList<ProveedorDto>>> proveedores() =>
        Resultado<IReadOnlyList<ProveedorDto>>.Ok((await compras.listarProveedores()).Select(ADto).ToList());

    public async Task<Resultado<ProveedorDto>> crearProveedor(PeticionProveedor p)
    {
        var errores = ValidarProveedor(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        var nombre = p.Nombre!.Trim();
        if (await compras.existeProveedor(nombre)) return Error.Conflicto($"Ya existe el proveedor \"{nombre}\".");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var proveedor = Completar(new Proveedor { Activo = true }, p);
        proveedor.Id = await compras.insertarProveedor(proveedor, Ahora);
        await auditor.registrar(AccionesAuditoria.ProveedorCreado, ResultadosAuditoria.Exito, "proveedor", proveedor.Id, detalle: new { proveedor.Nombre });
        await tx.confirmar();
        return ADto(proveedor);
    }

    public async Task<Resultado<ProveedorDto>> actualizarProveedor(long id, PeticionProveedor p)
    {
        var errores = ValidarProveedor(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        var proveedor = await compras.obtenerProveedor(id);
        if (proveedor is null) return Error.NoEncontrado("No existe el proveedor.");
        var nombre = p.Nombre!.Trim();
        if (await compras.existeProveedor(nombre, id)) return Error.Conflicto($"Ya existe el proveedor \"{nombre}\".");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        Completar(proveedor, p);
        await compras.actualizarProveedor(proveedor, Ahora);
        await auditor.registrar(AccionesAuditoria.ProveedorActualizado, ResultadosAuditoria.Exito, "proveedor", id, detalle: new { proveedor.Nombre, proveedor.Activo });
        await tx.confirmar();
        return ADto(proveedor);
    }

    private static Proveedor Completar(Proveedor x, PeticionProveedor p)
    {
        x.Nombre = p.Nombre!.Trim();
        x.Cuit = ReglasDatos.LimpiarOpcional(p.Cuit);
        x.Contacto = ReglasDatos.LimpiarOpcional(p.Contacto);
        x.Telefono = ReglasDatos.LimpiarOpcional(p.Telefono);
        x.Email = ReglasDatos.LimpiarOpcional(p.Email)?.ToLowerInvariant();
        x.Notas = ReglasDatos.LimpiarOpcional(p.Notas);
        x.Activo = p.Activo ?? x.Activo;
        return x;
    }

    private static ErroresValidacion ValidarProveedor(PeticionProveedor p) => new ErroresValidacion()
        .AgregarSi(string.IsNullOrWhiteSpace(p.Nombre) || p.Nombre.Trim().Length > 100, "nombre", "Poné el nombre del proveedor (hasta 100 caracteres).")
        .AgregarSi(!string.IsNullOrWhiteSpace(p.Cuit) && !System.Text.RegularExpressions.Regex.IsMatch(p.Cuit.Trim(), @"^\d{2}-?\d{8}-?\d$"),
            "cuit", "El CUIT tiene 11 números (por ejemplo 30-12345678-9).")
        .AgregarSi(p.Contacto is { Length: > 80 }, "contacto", "El contacto no puede superar los 80 caracteres.")
        .AgregarSi(!ReglasDatos.TelefonoValido(p.Telefono), "telefono", "El teléfono no es válido.")
        .AgregarSi(!string.IsNullOrWhiteSpace(p.Email) && !ReglasDatos.EmailValido(p.Email), "email", "El email no es válido.")
        .AgregarSi(p.Notas is { Length: > 300 }, "notas", "Las notas no pueden superar los 300 caracteres.");

    private static ProveedorDto ADto(Proveedor p) => new(p.Id, p.Nombre, p.Cuit, p.Contacto, p.Telefono, p.Email, p.Notas, p.Activo);

    // =================================================================
    // Órdenes de compra
    // =================================================================

    public async Task<Resultado<IReadOnlyList<OrdenCompraResumenDto>>> listar(long sucursalId, string? estado)
    {
        if (!VeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        return Resultado<IReadOnlyList<OrdenCompraResumenDto>>.Ok(await compras.listarOrdenes(sucursalId, estado?.Trim().ToUpperInvariant()));
    }

    public async Task<Resultado<OrdenCompraDto>> obtener(long id)
    {
        var orden = await compras.obtenerOrden(id);
        if (orden is null || !VeSucursal(orden.SucursalId)) return Error.NoEncontrado("No existe la orden de compra.");
        return await armar(orden);
    }

    public async Task<Resultado<OrdenCompraDto>> crear(PeticionOrdenCompra p)
    {
        if (p.SucursalId is not { } sucursalId || !VeSucursal(sucursalId) || await sucursales.obtenerPorId(sucursalId) is null)
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var (lineas, errores) = await validarOrden(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var orden = new OrdenCompra
        {
            SucursalId = sucursalId, ProveedorId = p.ProveedorId!.Value, Estado = EstadosOrdenCompra.Borrador,
            Notas = ReglasDatos.LimpiarOpcional(p.Notas), TotalEstimado = lineas.Sum(l => decimal.Round(l.Cantidad * l.PrecioUnitario, 2)),
            CreadoPorId = actor.UsuarioId!.Value, CreadoEn = ahora, ActualizadoEn = ahora,
        };
        orden.Id = await compras.insertarOrden(orden);
        await compras.reemplazarLineas(orden.Id, lineas);
        await auditor.registrar(AccionesAuditoria.OrdenCreada, ResultadosAuditoria.Exito, "orden_compra", orden.Id,
            detalle: new { orden.ProveedorId, lineas = lineas.Count, orden.TotalEstimado }, sucursalId: sucursalId);
        await tx.confirmar();
        return await armar(orden);
    }

    public async Task<Resultado<OrdenCompraDto>> actualizar(long id, PeticionOrdenCompra p)
    {
        var (lineas, errores) = await validarOrden(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var orden = await compras.obtenerOrden(id, bloquearFila: true);
        if (orden is null || !VeSucursal(orden.SucursalId)) return Error.NoEncontrado("No existe la orden de compra.");
        if (!EstadosOrdenCompra.Editable(orden.Estado)) return Error.Conflicto("Solo se edita una orden en borrador o rechazada.");
        orden.ProveedorId = p.ProveedorId!.Value;
        orden.Notas = ReglasDatos.LimpiarOpcional(p.Notas);
        orden.TotalEstimado = lineas.Sum(l => decimal.Round(l.Cantidad * l.PrecioUnitario, 2));
        orden.Estado = EstadosOrdenCompra.Borrador;
        orden.ActualizadoEn = Ahora;
        await compras.actualizarOrden(orden);
        await compras.reemplazarLineas(orden.Id, lineas);
        await auditor.registrar(AccionesAuditoria.OrdenActualizada, ResultadosAuditoria.Exito, "orden_compra", orden.Id,
            detalle: new { lineas = lineas.Count, orden.TotalEstimado }, sucursalId: orden.SucursalId);
        await tx.confirmar();
        return await armar(orden);
    }

    private async Task<(List<OrdenCompraLinea> Lineas, ErroresValidacion Errores)> validarOrden(PeticionOrdenCompra p)
    {
        var errores = new ErroresValidacion();
        var proveedor = p.ProveedorId is { } pid ? await compras.obtenerProveedor(pid) : null;
        if (proveedor is not { Activo: true }) errores.Agregar("proveedorId", "Elegí un proveedor activo.");
        if (p.Notas is { Length: > 300 }) errores.Agregar("notas", "Las notas no pueden superar los 300 caracteres.");
        var pedidas = p.Lineas ?? [];
        if (pedidas.Count == 0) errores.Agregar("lineas", "Agregá al menos un insumo.");
        if (pedidas.Count > MaximoLineas) errores.Agregar("lineas", $"Una orden puede tener hasta {MaximoLineas} insumos.");
        var insumos = (await inventario.listarInsumos()).ToDictionary(i => i.Id);
        var lineas = new List<OrdenCompraLinea>();
        foreach (var l in pedidas)
        {
            if (l.InsumoId is not { } id || !insumos.TryGetValue(id, out var insumo)) { errores.Agregar("lineas", "Hay un insumo que no existe."); continue; }
            if (!ReglasInventario.CantidadValida(l.Cantidad)) { errores.Agregar("lineas", $"{insumo.Nombre}: la cantidad tiene que ser mayor a 0."); continue; }
            if (l.PrecioUnitario is { } pr && (pr < 0 || pr > 9_999_999 || decimal.Round(pr, 4) != pr))
            {
                errores.Agregar("lineas", $"{insumo.Nombre}: el precio no es válido."); continue;
            }
            if (lineas.Any(x => x.InsumoId == id)) { errores.Agregar("lineas", $"{insumo.Nombre} está repetido."); continue; }
            lineas.Add(new OrdenCompraLinea { InsumoId = id, Cantidad = l.Cantidad!.Value, PrecioUnitario = l.PrecioUnitario ?? insumo.CostoUnitario ?? 0 });
        }
        return (lineas, errores);
    }

    public async Task<Resultado<OrdenCompraDto>> enviar(long id)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var orden = await compras.obtenerOrden(id, bloquearFila: true);
        if (orden is null || !VeSucursal(orden.SucursalId)) return Error.NoEncontrado("No existe la orden de compra.");
        if (!EstadosOrdenCompra.Editable(orden.Estado)) return Error.Conflicto("La orden ya fue enviada a aprobación.");
        orden.Estado = EstadosOrdenCompra.Pendiente;
        orden.EnviadaEn = orden.ActualizadoEn = Ahora;
        orden.MotivoRechazo = null;
        await compras.actualizarOrden(orden);
        await auditor.registrar(AccionesAuditoria.OrdenEnviada, ResultadosAuditoria.Exito, "orden_compra", orden.Id, sucursalId: orden.SucursalId);
        await tx.confirmar();
        return await armar(orden);
    }

    public async Task<Resultado<OrdenCompraDto>> aprobar(long id) => await decidir(id, aprobar: true, null);

    public async Task<Resultado<OrdenCompraDto>> rechazar(long id, PeticionMotivo p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is null || motivo.Length > 200)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo (hasta 200 caracteres)."));
        return await decidir(id, aprobar: false, motivo);
    }

    private async Task<Resultado<OrdenCompraDto>> decidir(long id, bool aprobar, string? motivo)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var orden = await compras.obtenerOrden(id, bloquearFila: true);
        if (orden is null || !VeSucursal(orden.SucursalId)) return Error.NoEncontrado("No existe la orden de compra.");
        if (orden.Estado != EstadosOrdenCompra.Pendiente) return Error.Conflicto("La orden no está esperando aprobación.");
        if (orden.CreadoPorId == actor.UsuarioId) return Error.Prohibido("No podés aprobar ni rechazar una orden que iniciaste vos.");
        if (!PuedeAprobar(orden))
            return Error.Prohibido("Las órdenes de compra las aprueba el encargado de la sucursal.");
        orden.Estado = aprobar ? EstadosOrdenCompra.Aprobada : EstadosOrdenCompra.Rechazada;
        orden.AprobadoPorId = actor.UsuarioId;
        orden.AprobadoEn = orden.ActualizadoEn = Ahora;
        orden.MotivoRechazo = motivo;
        await compras.actualizarOrden(orden);
        await auditor.registrar(aprobar ? AccionesAuditoria.OrdenAprobada : AccionesAuditoria.OrdenRechazada, ResultadosAuditoria.Exito,
            "orden_compra", orden.Id, motivo, new { orden.TotalEstimado }, sucursalId: orden.SucursalId);
        await tx.confirmar();
        return await armar(orden);
    }

    public async Task<Resultado<OrdenCompraDto>> cancelar(long id, PeticionMotivo p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is null || motivo.Length > 200)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo (hasta 200 caracteres)."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var orden = await compras.obtenerOrden(id, bloquearFila: true);
        if (orden is null || !VeSucursal(orden.SucursalId)) return Error.NoEncontrado("No existe la orden de compra.");
        if (!EstadosOrdenCompra.Cancelable(orden.Estado)) return Error.Conflicto("Esa orden ya no se puede cancelar (ya se recibió mercadería).");
        orden.Estado = EstadosOrdenCompra.Cancelada;
        orden.MotivoRechazo = motivo;
        orden.ActualizadoEn = Ahora;
        await compras.actualizarOrden(orden);
        await auditor.registrar(AccionesAuditoria.OrdenCancelada, ResultadosAuditoria.Exito, "orden_compra", orden.Id, motivo, sucursalId: orden.SucursalId);
        await tx.confirmar();
        return await armar(orden);
    }

    /// <summary>Registra lo que llegó: entra al stock como compra (con su vencimiento) y actualiza el costo del insumo.</summary>
    public async Task<Resultado<OrdenCompraDto>> recibir(long id, PeticionRecepcion p)
    {
        var pedidas = p.Lineas ?? [];
        var errores = new ErroresValidacion();
        foreach (var l in pedidas)
        {
            if (l.LineaId is null) errores.Agregar("lineas", "Falta la línea de la orden.");
            if (!ReglasInventario.CantidadValida(l.Cantidad, permiteCero: true)) errores.Agregar("lineas", "Las cantidades recibidas tienen que ser 0 o más.");
            if (l.PrecioUnitario is { } pr && (pr < 0 || pr > 9_999_999 || decimal.Round(pr, 4) != pr)) errores.Agregar("lineas", "Hay un precio que no es válido.");
        }
        if (pedidas.All(l => (l.Cantidad ?? 0) == 0) && p.Finalizar != true)
            errores.Agregar("lineas", "Indicá cuánto llegó de al menos un insumo.");
        if (errores.HayErrores) return Error.Validacion(errores);

        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var orden = await compras.obtenerOrden(id, bloquearFila: true);
        if (orden is null || !VeSucursal(orden.SucursalId)) return Error.NoEncontrado("No existe la orden de compra.");
        if (!EstadosOrdenCompra.Recibible(orden.Estado)) return Error.Conflicto("Solo se recibe mercadería de una orden aprobada.");
        var lineas = (await compras.listarLineas(orden.Id)).ToDictionary(l => l.Id);
        var proveedor = await compras.obtenerProveedor(orden.ProveedorId);
        foreach (var l in pedidas.Where(l => l.Cantidad > 0))
        {
            if (!lineas.TryGetValue(l.LineaId!.Value, out var linea))
                return Error.Validacion(new ErroresValidacion().Agregar("lineas", "Hay una línea que no es de esta orden."));
            var precio = l.PrecioUnitario ?? linea.PrecioUnitario;
            await compras.sumarRecibido(linea.Id, l.Cantidad!.Value, precio);
            linea.Recibido += l.Cantidad.Value;
            await inventario.mover(new NuevoMovimiento(orden.SucursalId, linea.InsumoId, TiposMovimientoInventario.Compra, l.Cantidad.Value,
                actor.UsuarioId, ahora, $"Orden de compra #{orden.Id} ({proveedor?.Nombre})", OrdenId: orden.Id, CostoUnitario: precio,
                VenceEn: l.VenceEn?.ToDateTime(TimeOnly.MinValue)));
            if (precio > 0) await inventario.actualizarCosto(linea.InsumoId, precio, ahora);
        }
        var completa = lineas.Values.All(l => l.Recibido >= l.Cantidad);
        orden.Estado = completa || p.Finalizar == true ? EstadosOrdenCompra.Recibida : EstadosOrdenCompra.RecibidaParcial;
        orden.ActualizadoEn = ahora;
        await compras.actualizarOrden(orden);
        await auditor.registrar(AccionesAuditoria.OrdenRecibida, ResultadosAuditoria.Exito, "orden_compra", orden.Id,
            detalle: new { lineas = pedidas.Count(l => l.Cantidad > 0), orden.Estado }, sucursalId: orden.SucursalId);
        await tx.confirmar();
        return await armar(orden);
    }

    /// <summary>Lo que está en el mínimo o por debajo, con cuánto conviene pedir.</summary>
    public async Task<Resultado<IReadOnlyList<SugerenciaCompraDto>>> sugerencia(long sucursalId)
    {
        if (!VeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var existencias = await inventario.listarExistencias(sucursalId, Ahora.Date);
        return existencias.Where(e => e.Activo && e.Minimo > 0 && e.Cantidad <= e.Minimo)
            .Select(e => new SugerenciaCompraDto(e.InsumoId, e.Nombre, e.Unidad, e.Cantidad, e.Minimo,
                ReglasInventario.CantidadSugerida(e.Cantidad, e.Minimo), e.CostoUnitario))
            .OrderBy(s => s.Insumo).ToList();
    }

    public async Task<Resultado<IReadOnlyList<PrecioProveedorDto>>> precios(long insumoId) =>
        Resultado<IReadOnlyList<PrecioProveedorDto>>.Ok(await compras.precios(insumoId));

    private async Task<OrdenCompraDto> armar(OrdenCompra o)
    {
        var lineas = await compras.listarLineas(o.Id);
        var insumos = (await inventario.listarInsumos()).ToDictionary(i => i.Id);
        var proveedor = await compras.obtenerProveedor(o.ProveedorId);
        var sucursal = await sucursales.obtenerPorId(o.SucursalId);
        var acciones = new List<string>();
        var gestiona = actor.Tiene(Permisos.ComprasGestionar) && VeSucursal(o.SucursalId);
        if (gestiona && EstadosOrdenCompra.Editable(o.Estado)) acciones.AddRange(["EDITAR", "ENVIAR"]);
        if (o.Estado == EstadosOrdenCompra.Pendiente && PuedeAprobar(o)) acciones.AddRange(["APROBAR", "RECHAZAR"]);
        if (EstadosOrdenCompra.Recibible(o.Estado) && actor.Tiene(Permisos.InventarioGestionar) && VeSucursal(o.SucursalId)) acciones.Add("RECIBIR");
        if (gestiona && EstadosOrdenCompra.Cancelable(o.Estado)) acciones.Add("CANCELAR");
        return new OrdenCompraDto(o.Id, o.SucursalId, sucursal?.Nombre ?? "", o.ProveedorId, proveedor?.Nombre ?? "",
            string.Join(" · ", new[] { proveedor?.Contacto, proveedor?.Telefono, proveedor?.Email }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } c ? c : null,
            o.Estado, o.Notas, o.TotalEstimado, await compras.nombreUsuario(o.CreadoPorId), o.CreadoEn, o.EnviadaEn,
            o.AprobadoPorId is { } a ? await compras.nombreUsuario(a) : null, o.AprobadoEn, o.MotivoRechazo,
            lineas.Select(l => new LineaOrdenDto(l.Id, l.InsumoId, insumos.GetValueOrDefault(l.InsumoId)?.Nombre ?? "", insumos.GetValueOrDefault(l.InsumoId)?.Unidad ?? "",
                l.Cantidad, l.PrecioUnitario, l.Recibido, decimal.Round(l.Cantidad * l.PrecioUnitario, 2))).ToList(),
            acciones);
    }
}
