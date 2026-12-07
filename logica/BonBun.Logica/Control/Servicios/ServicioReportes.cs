
namespace BonBun.Control.Servicios;

/// <summary>
/// Reportes e indicadores (etapa 9). Solo lectura.
///
/// Alcance: con "reportes.global" se puede ver una sucursal cualquiera o todas
/// juntas; con "reportes.sucursal", solo las sucursales asignadas.
/// Las definiciones de cada indicador están en ContratosReportes.cs.
/// </summary>
public sealed class ServicioReportes
{
    // Atributos de instancia
    private readonly modeloReportes repo;
    private readonly modeloSucursales sucursales;
    private readonly modeloInventario inventario;
    private readonly modeloCatalogo catalogo;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioReportes(
        modeloReportes repo,
        modeloSucursales sucursales,
        modeloInventario inventario,
        modeloCatalogo catalogo,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.repo = repo;
        this.sucursales = sucursales;
        this.inventario = inventario;
        this.catalogo = catalogo;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int DiasMaximos = 366;

    private static readonly TimeZoneInfo? Zona =
        TimeZoneInfo.TryFindSystemTimeZoneById("America/Argentina/Buenos_Aires", out var z) ? z : null;

    private static DateTime ALocal(DateTime utc) => Zona is null ? utc.AddHours(-3) : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zona);

    private static DateTime AUtc(DateTime local) =>
        Zona is null ? local.AddHours(3) : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zona);

    private DateOnly Hoy => DateOnly.FromDateTime(ALocal(reloj.GetUtcNow().UtcDateTime));

    private static bool EsValido(string estado) => estado is EstadosPedido.Entregado or EstadosPedido.Cerrado;
    private static bool EsCancelado(string estado) => estado is EstadosPedido.Cancelado or EstadosPedido.Rechazado;

    private sealed record Alcance(IReadOnlyCollection<long>? Sucursales, string Nombre, long? Unica);

    private async Task<Resultado<Alcance>> alcance(long? sucursalId)
    {
        var global = actor.Tiene(Permisos.ReportesGlobal) || actor.Tiene(Permisos.SucursalesTodas);
        if (sucursalId is null)
        {
            if (global) return new Alcance(null, "Todas las sucursales", null);
            if (actor.SucursalIds.Count == 1) sucursalId = actor.SucursalIds[0];
            else return Error.Validacion(new ErroresValidacion().Agregar("sucursalId", "Elegí una sucursal."));
        }
        if (!global && !actor.SucursalIds.Contains(sucursalId.Value)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var s = await sucursales.obtenerPorId(sucursalId.Value);
        if (s is null) return Error.NoEncontrado("No existe la sucursal.");
        return new Alcance([s.Id], s.Nombre, s.Id);
    }

    private Resultado<PeriodoDto> Periodo(DateOnly? desde, DateOnly? hasta)
    {
        var h = hasta ?? Hoy;
        var d = desde ?? h;
        if (d > h) return Error.Validacion(new ErroresValidacion().Agregar("desde", "La fecha de inicio no puede ser posterior a la de fin."));
        if (h.DayNumber - d.DayNumber + 1 > DiasMaximos)
            return Error.Validacion(new ErroresValidacion().Agregar("desde", $"Elegí un período de hasta {DiasMaximos} días."));
        return new PeriodoDto(d, h);
    }

    private static PeriodoDto Anterior(PeriodoDto p)
    {
        var dias = p.Hasta.DayNumber - p.Desde.DayNumber + 1;
        return new PeriodoDto(p.Desde.AddDays(-dias), p.Desde.AddDays(-1));
    }

    private static DateTime Fecha(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);
    private static (DateTime Desde, DateTime Hasta) LimitesUtc(PeriodoDto p) => (AUtc(Fecha(p.Desde)), AUtc(Fecha(p.Hasta.AddDays(1))));

    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static IndicadoresVentasDto Indicadores(IReadOnlyList<PedidoReporte> pedidos, IReadOnlyList<ItemReporte>? items)
    {
        var validos = pedidos.Where(p => EsValido(p.Estado)).ToList();
        var cancelados = pedidos.Where(p => EsCancelado(p.Estado)).ToList();
        var netas = validos.Sum(p => p.Total);
        return new IndicadoresVentasDto(
            validos.Sum(p => p.Subtotal), validos.Sum(p => p.Descuento), validos.Sum(p => p.CostoEnvio), netas, validos.Count,
            validos.Count == 0 ? 0 : R(netas / validos.Count), items?.Sum(i => i.Cantidad) ?? 0,
            cancelados.Count, cancelados.Sum(p => p.Subtotal));
    }

    // =================================================================
    // Resumen (panel principal)
    // =================================================================

    public async Task<Resultado<ResumenReporteDto>> resumen(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        var a = await this.alcance(sucursalId);
        if (!a.Exito) return a.Error!;
        var p = Periodo(desde, hasta);
        if (!p.Exito) return p.Error!;
        var alcance = a.Valor!;
        var periodo = p.Valor!;
        var anterior = Anterior(periodo);

        var pedidos = await repo.pedidos(Fecha(periodo.Desde), Fecha(periodo.Hasta), alcance.Sucursales);
        var items = await repo.itemsVendidos(Fecha(periodo.Desde), Fecha(periodo.Hasta), alcance.Sucursales);
        var pedidosAnteriores = await repo.pedidos(Fecha(anterior.Desde), Fecha(anterior.Hasta), alcance.Sucursales);
        var itemsAnteriores = await repo.itemsVendidos(Fecha(anterior.Desde), Fecha(anterior.Hasta), alcance.Sucursales);
        var (desdeUtc, hastaUtc) = LimitesUtc(periodo);
        var pagos = await repo.pagos(desdeUtc, hastaUtc, alcance.Sucursales);

        var aprobados = pagos.Where(x => x.Estado == EstadosPago.Aprobado).ToList();
        var anulados = pagos.Where(x => x.Estado == EstadosPago.Anulado).ToList();
        var cobros = MediosPago.Todos
            .Select(m => new MedioCobroDto(m, aprobados.Count(x => x.Medio == m), aprobados.Where(x => x.Medio == m).Sum(x => x.Monto)))
            .Where(m => m.Operaciones > 0).ToList();

        var validos = pedidos.Where(x => EsValido(x.Estado)).ToList();
        var porCanal = validos.GroupBy(x => x.Canal).OrderByDescending(g => g.Sum(x => x.Total))
            .Select(g => new SerieDto(g.Key, g.Count(), g.Sum(x => x.Total))).ToList();
        var porHora = Enumerable.Range(0, 24).Select(h =>
        {
            var deLaHora = validos.Where(x => ALocal(x.CreadoEn).Hour == h).ToList();
            return new SerieDto($"{h:00}", deLaHora.Count, deLaHora.Sum(x => x.Total));
        }).ToList();
        // Recorta las horas sin movimiento al principio y al final (la cafetería no abre de madrugada).
        var conVentas = porHora.Where(x => x.Pedidos > 0).ToList();
        if (conVentas.Count > 0)
        {
            var primera = porHora.IndexOf(conVentas[0]);
            var ultima = porHora.IndexOf(conVentas[^1]);
            porHora = porHora.Skip(primera).Take(ultima - primera + 1).ToList();
        }
        else porHora = [];
        var porDia = new List<SerieDto>();
        for (var d = periodo.Desde; d <= periodo.Hasta; d = d.AddDays(1))
        {
            var delDia = validos.Where(x => DateOnly.FromDateTime(x.FechaLocal) == d).ToList();
            porDia.Add(new SerieDto(d.ToString("dd/MM"), delDia.Count, delDia.Sum(x => x.Total)));
        }

        int? stockBajo = null, porVencer = null;
        if (alcance.Unica is { } unica && actor.Tiene(Permisos.InventarioVer))
        {
            var hoy = Fecha(Hoy);
            stockBajo = (await inventario.listarExistencias(unica, hoy))
                .Count(e => e.Activo && e.Estado != "OK" && (e.Minimo > 0 || e.Cantidad < 0));
            porVencer = (await inventario.lotesPorVencer(unica, hoy.AddDays(ReglasInventario.DiasAvisoVencimiento), hoy)).Count;
        }

        var costosActuales = await this.costosActuales();
        return new ResumenReporteDto(periodo, anterior, alcance.Nombre,
            Indicadores(pedidos, items), Indicadores(pedidosAnteriores, itemsAnteriores),
            cobros, aprobados.Sum(x => x.Monto), anulados.Count, anulados.Sum(x => x.Monto),
            porCanal, porHora, porDia, Ranking(items, costosActuales).OrderByDescending(x => x.Unidades).ThenByDescending(x => x.Ingresos).Take(5).ToList(),
            stockBajo, porVencer, await repo.pedidosEnCurso(alcance.Sucursales),
            items.Count == 0 ? await repo.ultimaVenta(alcance.Sucursales) : null);
    }

    // =================================================================
    // Productos: ranking, sin ventas, se venden juntos, por franja horaria
    // =================================================================

    public async Task<Resultado<ProductosReporteDto>> productos(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        var a = await this.alcance(sucursalId);
        if (!a.Exito) return a.Error!;
        var p = Periodo(desde, hasta);
        if (!p.Exito) return p.Error!;
        var alcance = a.Valor!;
        var periodo = p.Valor!;
        var items = await repo.itemsVendidos(Fecha(periodo.Desde), Fecha(periodo.Hasta), alcance.Sucursales);
        var pedidos = (await repo.pedidos(Fecha(periodo.Desde), Fecha(periodo.Hasta), alcance.Sucursales))
            .Where(x => EsValido(x.Estado)).ToDictionary(x => x.Id);

        var ranking = Ranking(items, await this.costosActuales()).OrderByDescending(x => x.Unidades).ThenByDescending(x => x.Ingresos).ToList();
        var vendidos = items.Select(i => i.ProductoId).ToHashSet();
        var sinVentas = (await catalogo.listarProductos()).Where(x => x.Activo && !vendidos.Contains(x.Id))
            .Select(x => x.Nombre).OrderBy(x => x).ToList();

        // Pares de productos distintos en un mismo pedido.
        var pares = new Dictionary<(string, string), int>();
        foreach (var g in items.GroupBy(i => i.PedidoId))
        {
            var nombres = g.Select(i => i.Producto).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            for (var i = 0; i < nombres.Count; i++)
                for (var j = i + 1; j < nombres.Count; j++)
                    pares[(nombres[i], nombres[j])] = pares.GetValueOrDefault((nombres[i], nombres[j])) + 1;
        }
        var juntos = pares.Where(kv => kv.Value >= 2).OrderByDescending(kv => kv.Value).Take(10)
            .Select(kv => new ParProductosDto(kv.Key.Item1, kv.Key.Item2, kv.Value)).ToList();

        // Unidades por franja: mañana (antes de 12), mediodía (12 a 16), tarde (16 a 20), noche (20 en adelante).
        static string Franja(int hora) => hora < 12 ? "Mañana" : hora < 16 ? "Mediodía" : hora < 20 ? "Tarde" : "Noche";
        var franjas = new[] { "Mañana", "Mediodía", "Tarde", "Noche" }
            .Select(f =>
            {
                var its = items.Where(i => pedidos.TryGetValue(i.PedidoId, out var ped) && Franja(ALocal(ped.CreadoEn).Hour) == f).ToList();
                return new SerieDto(f, its.Sum(i => i.Cantidad), its.Sum(i => i.Subtotal));
            }).ToList();

        // Si el período quedó vacío se informa la última venta, para que la pantalla ofrezca ir a esa fecha.
        return new ProductosReporteDto(periodo, alcance.Nombre, ranking, sinVentas, juntos, franjas,
            items.Count == 0 ? await repo.ultimaVenta(alcance.Sucursales) : null);
    }

    /// <summary>
    /// Agrupa lo vendido por producto. El costo es el que quedó guardado al vender
    /// (histórico); si una venta vieja no lo tiene, se estima con el costo actual de la receta.
    /// </summary>
    private static List<ProductoVendidoDto> Ranking(IReadOnlyList<ItemReporte> items, IReadOnlyDictionary<long, decimal?> costosActuales) =>
        items.GroupBy(i => i.ProductoId).Select(g =>
        {
            var primero = g.First();
            decimal? costo = 0;
            var estimado = false;
            foreach (var i in g)
            {
                var unitario = i.CostoUnitario;
                if (unitario is null)
                {
                    unitario = costosActuales.GetValueOrDefault(i.VarianteId);
                    estimado = true;
                }
                if (unitario is null) { costo = null; break; }
                costo += unitario.Value * i.Cantidad;
            }
            var ingresos = g.Sum(i => i.Subtotal);
            decimal? margen = costo is null ? null : R(ingresos - costo.Value);
            return new ProductoVendidoDto(g.Key, primero.Producto, primero.Categoria, g.Sum(i => i.Cantidad), ingresos,
                costo is null ? null : R(costo.Value), margen,
                margen is null || ingresos == 0 ? null : Math.Round(margen.Value / ingresos * 100, 1), estimado && costo is not null);
        }).ToList();

    /// <summary>Costo actual de una unidad de cada tamaño según su receta (null: sin receta).</summary>
    private async Task<IReadOnlyDictionary<long, decimal?>> costosActuales()
    {
        var lineas = (await repo.lineasReceta()).ToLookup(l => l.VarianteId);
        return (await repo.variantes()).ToDictionary(v => v.VarianteId,
            v => lineas[v.VarianteId].Any() ? R(lineas[v.VarianteId].Sum(l => l.Cantidad * (l.CostoUnitario ?? 0))) : (decimal?)null);
    }

    // =================================================================
    // Costos y rentabilidad por receta (con los costos actuales)
    // =================================================================

    public async Task<Resultado<IReadOnlyList<RentabilidadDto>>> rentabilidad(long? sucursalId, long? insumoId)
    {
        var a = await this.alcance(sucursalId);
        if (!a.Exito) return a.Error!;
        var precios = a.Valor!.Unica is { } unica ? await catalogo.preciosVariantes(unica) : new Dictionary<long, decimal>();
        var lineas = (await repo.lineasReceta()).ToLookup(l => l.VarianteId);
        var lista = new List<RentabilidadDto>();
        foreach (var v in (await repo.variantes()).Where(x => x.Activo == 1))
        {
            var receta = lineas[v.VarianteId].ToList();
            if (insumoId is { } iid && receta.All(l => l.InsumoId != iid)) continue;
            var precio = precios.TryGetValue(v.VarianteId, out var ps) ? ps : v.PrecioLista;
            var detalle = receta.Select(l => new LineaCostoDto(l.Insumo, l.Cantidad, l.Unidad, l.CostoUnitario, R(l.Cantidad * (l.CostoUnitario ?? 0)))).ToList();
            decimal? costo = receta.Count == 0 ? null : detalle.Sum(l => l.Costo);
            decimal? margen = costo is null ? null : R(precio - costo.Value);
            lista.Add(new RentabilidadDto(v.ProductoId, v.VarianteId, v.Producto, v.Variante, v.Categoria, precio, costo, margen,
                margen is null || precio == 0 ? null : Math.Round(margen.Value / precio * 100, 1),
                receta.Count == 0, receta.Any(l => l.CostoUnitario is null), detalle));
        }
        return lista;
    }

    // =================================================================
    // Reportes complementarios: mermas, compras, fidelización, clientes y caja
    // =================================================================

    public async Task<Resultado<ComplementariosDto>> complementarios(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        var a = await this.alcance(sucursalId);
        if (!a.Exito) return a.Error!;
        var p = Periodo(desde, hasta);
        if (!p.Exito) return p.Error!;
        var alcance = a.Valor!;
        var periodo = p.Valor!;
        var (desdeUtc, hastaUtc) = LimitesUtc(periodo);

        var mermas = await repo.mermas(desdeUtc, hastaUtc, alcance.Sucursales);
        var compras = await repo.comprasPorProveedor(desdeUtc, hastaUtc, alcance.Sucursales);
        var puntos = await repo.puntosPorTipo(desdeUtc, hastaUtc);
        var canjes = await repo.canjesPorRecompensa(desdeUtc, hastaUtc);
        var caja = await repo.caja(desdeUtc, hastaUtc, alcance.Sucursales);

        var pedidos = (await repo.pedidos(Fecha(periodo.Desde), Fecha(periodo.Hasta), alcance.Sucursales))
            .Where(x => EsValido(x.Estado) && x.ClienteUsuarioId is not null).ToList();
        var porCliente = pedidos.GroupBy(x => x.ClienteUsuarioId!.Value).ToList();

        return new ComplementariosDto(periodo, alcance.Nombre,
            mermas.Sum(m => m.Valor), mermas.Take(10).ToList(), await repo.desechos(desdeUtc, hastaUtc, alcance.Sucursales),
            compras.Sum(c => c.Valor), compras,
            puntos.GetValueOrDefault("GANADOS") + puntos.GetValueOrDefault("CUMPLEANOS"),
            -puntos.GetValueOrDefault("CANJE") - puntos.GetValueOrDefault("DEVOLUCION"), -puntos.GetValueOrDefault("VENCIDOS"), canjes,
            await repo.clientesNuevos(desdeUtc, hastaUtc), porCliente.Count, porCliente.Count(g => g.Count() >= 2),
            pedidos.Count == 0 ? 0 : R(pedidos.Sum(x => x.Total) / pedidos.Count),
            (int)caja.Turnos, caja.Sobrantes, caja.Faltantes, caja.Ingresos, caja.Egresos,
            await repo.promociones(Fecha(periodo.Desde), Fecha(periodo.Hasta), alcance.Sucursales));
    }
}
