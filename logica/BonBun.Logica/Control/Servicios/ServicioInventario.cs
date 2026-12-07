
namespace BonBun.Control.Servicios;

/// <summary>
/// Inventario: insumos, existencias por sucursal, movimientos, mermas,
/// ajustes por conteo, alertas (stock bajo y vencimientos) y recetas.
///
/// Reglas:
///  * La existencia solo cambia con movimientos (compra, venta, merma, ajuste),
///    y cada uno guarda quién, cuándo, por qué y con cuánto quedó.
///  * Al entregar o cerrar un pedido se descuenta lo que llevan sus productos
///    según la receta y las opciones elegidas (una sola vez por producto).
///  * Si barra o cocina desechan un producto, lo que llevaba se descuenta como merma.
///  * Las salidas se toman del lote que vence primero.
/// </summary>
public sealed class ServicioInventario
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloInventario inventario;
    private readonly modeloSucursales sucursales;
    private readonly modeloPedidos pedidos;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioInventario(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloInventario inventario,
        modeloSucursales sucursales,
        modeloPedidos pedidos,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.inventario = inventario;
        this.sucursales = sucursales;
        this.pedidos = pedidos;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    private async Task<Error?> validarSucursal(long? sucursalId) =>
        sucursalId is { } s && VeSucursal(s) && await sucursales.obtenerPorId(s) is not null
            ? null
            : Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");

    // =================================================================
    // Insumos y existencias
    // =================================================================

    public async Task<Resultado<IReadOnlyList<ExistenciaDto>>> existencias(long sucursalId)
    {
        if (await validarSucursal(sucursalId) is { } e) return e;
        return Resultado<IReadOnlyList<ExistenciaDto>>.Ok(await inventario.listarExistencias(sucursalId, Ahora.Date));
    }

    public async Task<Resultado<ExistenciaDto>> crearInsumo(long sucursalId, PeticionInsumo p)
    {
        if (await validarSucursal(sucursalId) is { } e) return e;
        var errores = ValidarInsumo(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        var nombre = p.Nombre!.Trim();
        if (await inventario.existeInsumo(nombre)) return Error.Conflicto($"Ya existe el insumo \"{nombre}\".");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var insumo = new Insumo
        {
            Nombre = nombre, Categoria = p.Categoria!.Trim(), Unidad = p.Unidad!.Trim().ToUpperInvariant(), CostoUnitario = p.CostoUnitario,
            Activo = p.Activo ?? true,
        };
        insumo.Id = await inventario.insertarInsumo(insumo, Ahora);
        await auditor.registrar(AccionesAuditoria.InsumoCreado, ResultadosAuditoria.Exito, "insumo", insumo.Id, detalle: new { insumo.Nombre, insumo.Unidad });
        await tx.confirmar();
        return await existencia(sucursalId, insumo.Id);
    }

    public async Task<Resultado<ExistenciaDto>> actualizarInsumo(long sucursalId, long id, PeticionInsumo p)
    {
        if (await validarSucursal(sucursalId) is { } e) return e;
        var errores = ValidarInsumo(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var insumo = await inventario.obtenerInsumo(id);
        if (insumo is null) return Error.NoEncontrado("No existe el insumo.");
        var nombre = p.Nombre!.Trim();
        if (await inventario.existeInsumo(nombre, id)) return Error.Conflicto($"Ya existe el insumo \"{nombre}\".");
        var unidad = p.Unidad!.Trim().ToUpperInvariant();
        if (unidad != insumo.Unidad && await inventario.tieneMovimientos(id))
            return Error.Conflicto("No se puede cambiar la unidad de un insumo que ya tiene movimientos (las cantidades dejarían de tener sentido). Creá uno nuevo.");
        var antes = new { insumo.Nombre, insumo.Categoria, insumo.Unidad, insumo.CostoUnitario, insumo.Activo };
        insumo.Nombre = nombre;
        insumo.Categoria = p.Categoria!.Trim();
        insumo.Unidad = unidad;
        insumo.CostoUnitario = p.CostoUnitario;
        insumo.Activo = p.Activo ?? insumo.Activo;
        await inventario.actualizarInsumo(insumo, Ahora);
        await auditor.registrar(AccionesAuditoria.InsumoActualizado, ResultadosAuditoria.Exito, "insumo", id,
            detalle: new { antes, despues = new { insumo.Nombre, insumo.Categoria, insumo.Unidad, insumo.CostoUnitario, insumo.Activo } });
        await tx.confirmar();
        return await existencia(sucursalId, id);
    }

    private static ErroresValidacion ValidarInsumo(PeticionInsumo p) => new ErroresValidacion()
        .AgregarSi(string.IsNullOrWhiteSpace(p.Nombre) || p.Nombre.Trim().Length > 80, "nombre", "Poné un nombre (hasta 80 caracteres).")
        .AgregarSi(string.IsNullOrWhiteSpace(p.Categoria) || p.Categoria.Trim().Length > 40, "categoria", "Poné una categoría (hasta 40 caracteres), por ejemplo \"Lácteos\".")
        .AgregarSi(!UnidadesInsumo.EsValida(p.Unidad?.Trim().ToUpperInvariant()), "unidad", "La unidad es gramos, mililitros o unidades.")
        .AgregarSi(p.CostoUnitario is { } c && (c < 0 || c > 9_999_999 || decimal.Round(c, 4) != c), "costoUnitario", "El costo no es válido.");

    public async Task<Resultado<ExistenciaDto>> guardarMinimo(long insumoId, PeticionMinimo p)
    {
        if (await validarSucursal(p.SucursalId) is { } e) return e;
        if (!ReglasInventario.CantidadValida(p.Minimo, permiteCero: true))
            return Error.Validacion(new ErroresValidacion().Agregar("minimo", "El mínimo tiene que ser 0 o más (con hasta tres decimales)."));
        if (await inventario.obtenerInsumo(insumoId) is null) return Error.NoEncontrado("No existe el insumo.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await inventario.guardarMinimo(p.SucursalId!.Value, insumoId, p.Minimo!.Value, Ahora);
        await auditor.registrar(AccionesAuditoria.MinimoActualizado, ResultadosAuditoria.Exito, "insumo", insumoId,
            detalle: new { p.Minimo }, sucursalId: p.SucursalId);
        await tx.confirmar();
        return await existencia(p.SucursalId.Value, insumoId);
    }

    /// <summary>Algo que se tiró (venció, se cayó, salió mal): sale del stock con su motivo.</summary>
    public async Task<Resultado<ExistenciaDto>> registrarMerma(PeticionMerma p)
    {
        if (await validarSucursal(p.SucursalId) is { } e) return e;
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasInventario.CantidadValida(p.Cantidad), "cantidad", "Indicá cuánto se tiró (mayor a 0, con hasta tres decimales).")
            .AgregarSi(motivo is null || motivo.Length > 200, "motivo", "Indicá el motivo (hasta 200 caracteres).");
        if (errores.HayErrores) return Error.Validacion(errores);
        var insumo = p.InsumoId is { } id ? await inventario.obtenerInsumo(id) : null;
        if (insumo is null) return Error.NoEncontrado("No existe el insumo.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await inventario.mover(new NuevoMovimiento(p.SucursalId!.Value, insumo.Id, TiposMovimientoInventario.Merma, -p.Cantidad!.Value,
            actor.UsuarioId, Ahora, motivo, CostoUnitario: insumo.CostoUnitario));
        await auditor.registrar(AccionesAuditoria.Merma, ResultadosAuditoria.Exito, "insumo", insumo.Id, motivo,
            new { insumo.Nombre, p.Cantidad, insumo.Unidad }, sucursalId: p.SucursalId);
        await tx.confirmar();
        return await existencia(p.SucursalId.Value, insumo.Id);
    }

    /// <summary>Conteo físico: la existencia pasa a ser lo contado y la diferencia queda como ajuste.</summary>
    public async Task<Resultado<ExistenciaDto>> ajustar(PeticionAjuste p)
    {
        if (await validarSucursal(p.SucursalId) is { } e) return e;
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo) ?? "Conteo";
        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasInventario.CantidadValida(p.CantidadContada, permiteCero: true), "cantidadContada",
                "Indicá cuánto contaste (0 o más, con hasta tres decimales).")
            .AgregarSi(motivo.Length > 200, "motivo", "El motivo no puede superar los 200 caracteres.");
        if (errores.HayErrores) return Error.Validacion(errores);
        var insumo = p.InsumoId is { } id ? await inventario.obtenerInsumo(id) : null;
        if (insumo is null) return Error.NoEncontrado("No existe el insumo.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var (actual, _) = await inventario.obtenerExistencia(p.SucursalId!.Value, insumo.Id, bloquearFila: true);
        var diferencia = p.CantidadContada!.Value - actual;
        if (diferencia != 0)
        {
            await inventario.mover(new NuevoMovimiento(p.SucursalId.Value, insumo.Id, TiposMovimientoInventario.Ajuste, diferencia,
                actor.UsuarioId, Ahora, motivo, CostoUnitario: insumo.CostoUnitario,
                VenceEn: p.VenceEn?.ToDateTime(TimeOnly.MinValue)));
            await auditor.registrar(AccionesAuditoria.AjusteInventario, ResultadosAuditoria.Exito, "insumo", insumo.Id, motivo,
                new { insumo.Nombre, antes = actual, contado = p.CantidadContada, diferencia }, sucursalId: p.SucursalId);
        }
        await tx.confirmar();
        return await existencia(p.SucursalId.Value, insumo.Id);
    }

    public async Task<Resultado<Paginado<MovimientoInventarioDto>>> movimientos(long sucursalId, long? insumoId, string? tipo, int? pagina, int? tamano)
    {
        if (await validarSucursal(sucursalId) is { } e) return e;
        var (p, t) = Paginacion.Normalizar(pagina, tamano);
        return await inventario.listarMovimientos(sucursalId, insumoId, tipo?.Trim().ToUpperInvariant(), p, t);
    }

    public async Task<Resultado<AlertasInventarioDto>> alertas(long sucursalId)
    {
        if (await validarSucursal(sucursalId) is { } e) return e;
        var hoy = Ahora.Date;
        var existencias = await inventario.listarExistencias(sucursalId, hoy);
        var bajos = existencias.Where(x => x.Activo && x.Estado != "OK" && (x.Minimo > 0 || x.Cantidad < 0 || x.UsadoEnRecetas > 0))
            .OrderBy(x => x.Estado == "NEGATIVO" ? 0 : x.Estado == "SIN_STOCK" ? 1 : 2).ThenBy(x => x.Nombre).ToList();
        var lotes = await inventario.lotesPorVencer(sucursalId, hoy.AddDays(ReglasInventario.DiasAvisoVencimiento), hoy);
        return new AlertasInventarioDto(bajos, lotes);
    }

    private async Task<ExistenciaDto> existencia(long sucursalId, long insumoId) =>
        (await inventario.listarExistencias(sucursalId, Ahora.Date)).First(x => x.InsumoId == insumoId);

    // =================================================================
    // Recetas
    // =================================================================

    public async Task<Resultado<RecetasDto>> recetas() => await inventario.listarRecetas();

    public async Task<Resultado<RecetasDto>> guardarRecetaVariante(long varianteId, PeticionReceta p)
    {
        if (!await inventario.existeVariante(varianteId)) return Error.NoEncontrado("No existe ese tamaño.");
        var (lineas, errores) = await validarLineas(p, permiteReemplazo: false);
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await inventario.reemplazarRecetaVariante(varianteId, lineas.Select(l => new LineaReceta(l.InsumoId, l.Cantidad)).ToList());
        await auditor.registrar(AccionesAuditoria.RecetaActualizada, ResultadosAuditoria.Exito, "producto_variante", varianteId,
            detalle: new { lineas = lineas.Select(l => new { l.InsumoId, l.Cantidad }) });
        await tx.confirmar();
        return await inventario.listarRecetas();
    }

    public async Task<Resultado<RecetasDto>> guardarRecetaComplemento(long complementoId, PeticionReceta p)
    {
        if (!await inventario.existeComplemento(complementoId)) return Error.NoEncontrado("No existe esa opción.");
        var (lineas, errores) = await validarLineas(p, permiteReemplazo: true);
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await inventario.reemplazarRecetaComplemento(complementoId, lineas);
        await auditor.registrar(AccionesAuditoria.RecetaActualizada, ResultadosAuditoria.Exito, "complemento", complementoId,
            detalle: new { lineas });
        await tx.confirmar();
        return await inventario.listarRecetas();
    }

    private async Task<(List<LineaRecetaComplemento> Lineas, ErroresValidacion Errores)> validarLineas(PeticionReceta p, bool permiteReemplazo)
    {
        var errores = new ErroresValidacion();
        var resultado = new List<LineaRecetaComplemento>();
        var lineas = p.Lineas ?? [];
        if (lineas.Count > 30) errores.Agregar("lineas", "Una receta puede tener hasta 30 insumos.");
        var insumos = (await inventario.listarInsumos()).ToDictionary(i => i.Id);
        foreach (var l in lineas)
        {
            if (l.InsumoId is not { } id || !insumos.ContainsKey(id)) { errores.Agregar("lineas", "Hay un insumo que no existe."); continue; }
            var reemplazo = l.ReemplazaInsumoId;
            if (reemplazo is not null && !permiteReemplazo) { errores.Agregar("lineas", "Solo las opciones reemplazan insumos."); continue; }
            if (reemplazo is { } r && (!insumos.ContainsKey(r) || r == id)) { errores.Agregar("lineas", "El insumo a reemplazar no es válido."); continue; }
            if (reemplazo is null && !ReglasInventario.CantidadValida(l.Cantidad))
            {
                errores.Agregar("lineas", $"{insumos[id].Nombre}: la cantidad tiene que ser mayor a 0 (con hasta tres decimales).");
                continue;
            }
            if (resultado.Any(x => x.InsumoId == id)) { errores.Agregar("lineas", $"{insumos[id].Nombre} está repetido."); continue; }
            resultado.Add(new LineaRecetaComplemento(id, reemplazo is null ? l.Cantidad!.Value : 0, reemplazo));
        }
        return (resultado, errores);
    }

    // =================================================================
    // Descuentos automáticos (los llaman pedidos y comandas, dentro de su transacción)
    // =================================================================

    private async Task<Dictionary<long, IReadOnlyDictionary<long, decimal>>> consumoPorItem(IReadOnlyList<PedidoItem> items)
    {
        var recetas = (await inventario.recetasDeVariantes(items.Select(i => i.VarianteId).Distinct().ToList()))
            .ToLookup(x => x.VarianteId, x => x.Linea);
        var opciones = (await inventario.recetasDeComplementos(
                items.SelectMany(i => i.Complementos.Select(c => c.ComplementoId)).Distinct().ToList()))
            .ToLookup(x => x.ComplementoId, x => x.Linea);
        return items.ToDictionary(i => i.Id, i => ReglasInventario.Consumo(recetas[i.VarianteId],
            i.Complementos.SelectMany(c => opciones[c.ComplementoId]), i.Cantidad));
    }

    /// <summary>Al entregar o cerrar un pedido: descuenta lo que llevan sus productos (los que no se habían descontado).</summary>
    public async Task descontarPedido(Pedido pedido, DateTime ahora)
    {
        var items = (await pedidos.listarItems([pedido.Id])).Where(i => !i.Anulado && !i.StockDescontado).ToList();
        if (items.Count == 0) return;
        var consumo = await consumoPorItem(items);
        var total = new Dictionary<long, decimal>();
        foreach (var c in consumo.Values)
            foreach (var (insumo, cantidad) in c) total[insumo] = total.GetValueOrDefault(insumo) + cantidad;
        var insumos = (await inventario.listarInsumos()).ToDictionary(i => i.Id);
        foreach (var (insumoId, cantidad) in total.OrderBy(x => x.Key))
            await inventario.mover(new NuevoMovimiento(pedido.SucursalId, insumoId, TiposMovimientoInventario.Venta, -cantidad, actor.UsuarioId,
                ahora, $"Pedido #{pedido.Numero}", PedidoId: pedido.Id, CostoUnitario: insumos.GetValueOrDefault(insumoId)?.CostoUnitario));
        await inventario.marcarDescontados(items.Select(i => i.Id).ToList());
        // Costo directo de una unidad según la receta y el costo de hoy de cada insumo (histórico para los reportes).
        foreach (var item in items)
        {
            var c = consumo[item.Id];
            decimal? costo = c.Count == 0 || item.Cantidad == 0 ? null
                : Math.Round(c.Sum(kv => kv.Value * (insumos.GetValueOrDefault(kv.Key)?.CostoUnitario ?? 0)) / item.Cantidad, 4);
            await inventario.guardarCostoItem(item.Id, costo);
        }
    }

    /// <summary>Barra o cocina tiraron un producto: lo que llevaba sale como merma.</summary>
    public async Task desechar(Pedido pedido, PedidoItem item, string motivo, DateTime ahora)
    {
        var consumo = (await consumoPorItem([item]))[item.Id];
        var insumos = (await inventario.listarInsumos()).ToDictionary(i => i.Id);
        foreach (var (insumoId, cantidad) in consumo.OrderBy(x => x.Key))
            await inventario.mover(new NuevoMovimiento(pedido.SucursalId, insumoId, TiposMovimientoInventario.Merma, -cantidad, actor.UsuarioId,
                ahora, $"Desechado ({item.NombreProducto}, pedido #{pedido.Numero}): {motivo}", PedidoId: pedido.Id, ItemId: item.Id,
                CostoUnitario: insumos.GetValueOrDefault(insumoId)?.CostoUnitario));
        await inventario.sumarDesecho(item.Id);
        await auditor.registrar(AccionesAuditoria.ProductoDesechado, ResultadosAuditoria.Exito, "pedido", pedido.Id, motivo,
            new { item.NombreProducto, item.NombreVariante, item.Cantidad, insumos = consumo.Count }, sucursalId: pedido.SucursalId);
    }
}
