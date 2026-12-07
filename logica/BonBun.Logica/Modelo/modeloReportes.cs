
namespace BonBun.Modelo;

/// <summary>Consultas de solo lectura para los reportes (etapa 9).</summary>
public sealed class modeloReportes : modeloBase
{
    /// <summary>Condición por sucursal: null = todas; lista vacía = ninguna.</summary>
    private static string Filtro(string columna, IReadOnlyCollection<long>? sucursales) =>
        sucursales is null ? "" : sucursales.Count == 0 ? " AND 1 = 0" : $" AND {columna} IN @sucursales";

    private static long[] Ids(IReadOnlyCollection<long>? sucursales) => sucursales?.ToArray() ?? [];

    public Task<IReadOnlyList<PedidoReporte>> pedidos(DateTime desde, DateTime hasta, IReadOnlyCollection<long>? sucursales) =>
        consultar<PedidoReporte>(
            $"""
            SELECT id, sucursal_id, fecha_local, creado_en, canal, origen, estado, subtotal, costo_envio, descuento, total, cliente_usuario_id
            FROM pedido
            WHERE fecha_local BETWEEN @desde AND @hasta {Filtro("sucursal_id", sucursales)}
            """, new { desde = desde.Date, hasta = hasta.Date, sucursales = Ids(sucursales) });

    public Task<IReadOnlyList<ItemReporte>> itemsVendidos(DateTime desde, DateTime hasta, IReadOnlyCollection<long>? sucursales) =>
        consultar<ItemReporte>(
            $"""
            SELECT i.pedido_id, i.producto_id, i.variante_id, i.nombre_producto AS producto, COALESCE(c.nombre, 'Sin categoría') AS categoria,
                   i.cantidad, i.subtotal, i.costo_unitario
            FROM pedido_item i
            JOIN pedido p ON p.id = i.pedido_id
            LEFT JOIN producto pr ON pr.id = i.producto_id
            LEFT JOIN categoria c ON c.id = pr.categoria_id
            WHERE i.anulado = 0 AND p.estado IN ('ENTREGADO', 'CERRADO')
              AND p.fecha_local BETWEEN @desde AND @hasta {Filtro("p.sucursal_id", sucursales)}
            """, new { desde = desde.Date, hasta = hasta.Date, sucursales = Ids(sucursales) });

    public Task<IReadOnlyList<PagoReporte>> pagos(DateTime desdeUtc, DateTime hastaUtc, IReadOnlyCollection<long>? sucursales) =>
        consultar<PagoReporte>(
            $"""
            SELECT pa.medio, pa.monto, pa.estado
            FROM pago pa JOIN turno_caja t ON t.id = pa.turno_id
            WHERE pa.creado_en >= @desdeUtc AND pa.creado_en < @hastaUtc {Filtro("t.sucursal_id", sucursales)}
            """, new { desdeUtc, hastaUtc, sucursales = Ids(sucursales) });

    /// <summary>Fecha de la última venta (pedido entregado o cerrado); null si todavía no hubo ninguna.</summary>
    public Task<DateOnly?> ultimaVenta(IReadOnlyCollection<long>? sucursales) =>
        escalar<DateOnly?>(
            $"""
            SELECT MAX(fecha_local) FROM pedido
            WHERE estado IN ('ENTREGADO', 'CERRADO') {Filtro("sucursal_id", sucursales)}
            """, new { sucursales = Ids(sucursales) });

    public async Task<int> pedidosEnCurso(IReadOnlyCollection<long>? sucursales) =>
        (int)await escalar<long>(
            $"""
            SELECT COUNT(*) FROM pedido
            WHERE estado NOT IN ('ENTREGADO', 'CERRADO', 'CANCELADO', 'RECHAZADO') {Filtro("sucursal_id", sucursales)}
            """, new { sucursales = Ids(sucursales) });

    public Task<IReadOnlyList<VarianteReporte>> variantes() =>
        consultar<VarianteReporte>(
            """
            SELECT p.id AS producto_id, v.id AS variante_id, p.nombre AS producto, v.nombre AS variante, c.nombre AS categoria,
                   v.precio_lista, CAST(p.activo = 1 AND v.activa = 1 AND c.activa = 1 AS SIGNED) AS activo
            FROM producto_variante v JOIN producto p ON p.id = v.producto_id JOIN categoria c ON c.id = p.categoria_id
            ORDER BY c.orden, c.nombre, p.orden, p.nombre, v.orden, v.id
            """);

    public Task<IReadOnlyList<LineaRecetaReporte>> lineasReceta() =>
        consultar<LineaRecetaReporte>(
            """
            SELECT r.variante_id, r.insumo_id, i.nombre AS insumo, i.unidad, r.cantidad, i.costo_unitario
            FROM receta_variante r JOIN insumo i ON i.id = r.insumo_id
            ORDER BY i.nombre
            """);

    public Task<IReadOnlyList<ItemValorDto>> mermas(DateTime desdeUtc, DateTime hastaUtc, IReadOnlyCollection<long>? sucursales) =>
        consultarFilasValor(
            $"""
            SELECT i.nombre AS nombre, SUM(-m.cantidad) AS cantidad, SUM(-m.cantidad * COALESCE(m.costo_unitario, i.costo_unitario, 0)) AS valor
            FROM movimiento_inventario m JOIN insumo i ON i.id = m.insumo_id
            WHERE m.tipo = 'MERMA' AND m.creado_en >= @desdeUtc AND m.creado_en < @hastaUtc {Filtro("m.sucursal_id", sucursales)}
            GROUP BY i.id, i.nombre
            ORDER BY valor DESC
            """, new { desdeUtc, hastaUtc, sucursales = Ids(sucursales) });

    public async Task<int> desechos(DateTime desdeUtc, DateTime hastaUtc, IReadOnlyCollection<long>? sucursales) =>
        (int)await escalar<long>(
            $"""
            SELECT COUNT(DISTINCT m.item_id, m.creado_en) FROM movimiento_inventario m
            WHERE m.tipo = 'MERMA' AND m.item_id IS NOT NULL AND m.creado_en >= @desdeUtc AND m.creado_en < @hastaUtc
            {Filtro("m.sucursal_id", sucursales)}
            """, new { desdeUtc, hastaUtc, sucursales = Ids(sucursales) });

    public Task<IReadOnlyList<ItemValorDto>> comprasPorProveedor(DateTime desdeUtc, DateTime hastaUtc, IReadOnlyCollection<long>? sucursales) =>
        consultarFilasValor(
            $"""
            SELECT pr.nombre AS nombre, CAST(COUNT(DISTINCT m.orden_id) AS DECIMAL(14,3)) AS cantidad, SUM(m.cantidad * COALESCE(m.costo_unitario, 0)) AS valor
            FROM movimiento_inventario m
            JOIN orden_compra o ON o.id = m.orden_id
            JOIN proveedor pr ON pr.id = o.proveedor_id
            WHERE m.tipo = 'COMPRA' AND m.creado_en >= @desdeUtc AND m.creado_en < @hastaUtc {Filtro("m.sucursal_id", sucursales)}
            GROUP BY pr.id, pr.nombre
            ORDER BY valor DESC
            """, new { desdeUtc, hastaUtc, sucursales = Ids(sucursales) });

    public async Task<IReadOnlyDictionary<string, int>> puntosPorTipo(DateTime desdeUtc, DateTime hastaUtc) =>
        (await consultar<FilaTipo>(
            """
            SELECT tipo, CAST(COALESCE(SUM(puntos), 0) AS SIGNED) AS puntos
            FROM movimiento_puntos WHERE creado_en >= @desdeUtc AND creado_en < @hastaUtc
            GROUP BY tipo
            """, new { desdeUtc, hastaUtc })).ToDictionary(f => f.Tipo, f => (int)f.Puntos);

    public Task<IReadOnlyList<ItemValorDto>> canjesPorRecompensa(DateTime desdeUtc, DateTime hastaUtc) =>
        consultarFilasValor(
            """
            SELECT nombre, CAST(COUNT(*) AS DECIMAL(14,3)) AS cantidad, CAST(SUM(puntos) AS DECIMAL(14,2)) AS valor
            FROM cupon WHERE creado_en >= @desdeUtc AND creado_en < @hastaUtc
            GROUP BY nombre ORDER BY cantidad DESC, nombre LIMIT 10
            """, new { desdeUtc, hastaUtc });

    public async Task<int> clientesNuevos(DateTime desdeUtc, DateTime hastaUtc) =>
        (int)await escalar<long>(
            "SELECT COUNT(*) FROM usuario WHERE tipo_cuenta = 'CLIENTE' AND creado_en >= @desdeUtc AND creado_en < @hastaUtc",
            new { desdeUtc, hastaUtc });

    public Task<IReadOnlyList<ItemValorDto>> promociones(DateTime desde, DateTime hasta, IReadOnlyCollection<long>? sucursales) =>
        consultarFilasValor(
            $"""
            SELECT pp.nombre AS nombre, CAST(COUNT(*) AS DECIMAL(14,3)) AS cantidad, SUM(pp.descuento) AS valor
            FROM pedido_promocion pp JOIN pedido p ON p.id = pp.pedido_id
            WHERE pp.descuento > 0 AND p.estado IN ('ENTREGADO', 'CERRADO')
              AND p.fecha_local BETWEEN @desde AND @hasta {Filtro("p.sucursal_id", sucursales)}
            GROUP BY pp.nombre ORDER BY valor DESC
            """, new { desde = desde.Date, hasta = hasta.Date, sucursales = Ids(sucursales) });

    public async Task<CajaReporte> caja(DateTime desdeUtc, DateTime hastaUtc, IReadOnlyCollection<long>? sucursales)
    {
        var p = new { desdeUtc, hastaUtc, sucursales = Ids(sucursales) };
        var turnos = await consultarUno<CajaReporte>(
            $"""
            SELECT CAST(COUNT(*) AS SIGNED) AS turnos,
                   COALESCE(SUM(CASE WHEN diferencia > 0 THEN diferencia ELSE 0 END), 0) AS sobrantes,
                   COALESCE(SUM(CASE WHEN diferencia < 0 THEN -diferencia ELSE 0 END), 0) AS faltantes
            FROM turno_caja
            WHERE estado = 'CERRADO' AND cerrado_en >= @desdeUtc AND cerrado_en < @hastaUtc {Filtro("sucursal_id", sucursales)}
            """, p) ?? new CajaReporte();
        var movimientos = await consultar<FilaTipoMonto>(
            $"""
            SELECT mc.tipo, COALESCE(SUM(mc.monto), 0) AS monto
            FROM movimiento_caja mc JOIN turno_caja t ON t.id = mc.turno_id
            WHERE mc.creado_en >= @desdeUtc AND mc.creado_en < @hastaUtc {Filtro("t.sucursal_id", sucursales)}
            GROUP BY mc.tipo
            """, p);
        turnos.Ingresos = movimientos.Where(m => m.Tipo == "INGRESO").Sum(m => m.Monto);
        turnos.Egresos = movimientos.Where(m => m.Tipo == "EGRESO").Sum(m => m.Monto);
        return turnos;
    }

    private async Task<IReadOnlyList<ItemValorDto>> consultarFilasValor(string sql, object parametros) =>
        (await consultar<FilaValor>(sql, parametros)).Select(f => new ItemValorDto(f.Nombre, f.Cantidad, Math.Round(f.Valor, 2))).ToList();

    private sealed class FilaValor
    {
        public string Nombre { get; set; } = "";
        public decimal Cantidad { get; set; }
        public decimal Valor { get; set; }
    }

    private sealed class FilaTipo
    {
        public string Tipo { get; set; } = "";
        public long Puntos { get; set; }
    }

    private sealed class FilaTipoMonto
    {
        public string Tipo { get; set; } = "";
        public decimal Monto { get; set; }
    }
}
