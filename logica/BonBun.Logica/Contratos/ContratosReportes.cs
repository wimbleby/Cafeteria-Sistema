namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 9: reportes. Copias en cliente-godot/scripts/Modelos/ContratosReportes.cs.
//
// Definiciones (iguales en todos los reportes):
//  * Pedido válido: entregado o cerrado. Los cancelados y rechazados se cuentan aparte.
//  * Ventas brutas: lo que suman los productos (sin envío ni descuentos).
//  * Descuentos: cupones y promociones.  Ventas netas: lo que pagó el cliente (con envío).
//  * Ticket promedio: ventas netas ÷ pedidos válidos.
//  * Cobrado: pagos aprobados en el período (dinero que entró), aparte de las ventas.
//  * Costo: costo directo según la receta (insumos), sin mano de obra ni gastos fijos.
// ---------------------------------------------------------------------

public sealed record PeriodoDto(DateOnly Desde, DateOnly Hasta);

public sealed record IndicadoresVentasDto(
    decimal VentasBrutas, decimal Descuentos, decimal Envios, decimal VentasNetas, int Pedidos, decimal TicketPromedio,
    int Unidades, int Cancelados, decimal ImporteCancelado);

public sealed record MedioCobroDto(string Medio, int Operaciones, decimal Importe);

/// <summary>Un punto de una serie (por canal, por hora del día o por fecha).</summary>
public sealed record SerieDto(string Etiqueta, int Pedidos, decimal Importe);

public sealed record ProductoVendidoDto(
    long ProductoId, string Producto, string Categoria, int Unidades, decimal Ingresos, decimal? Costo, decimal? Margen,
    decimal? MargenPorcentaje, bool CostoEstimado);

public sealed record ResumenReporteDto(
    PeriodoDto Periodo, PeriodoDto PeriodoAnterior, string Sucursal, IndicadoresVentasDto Actual, IndicadoresVentasDto Anterior,
    IReadOnlyList<MedioCobroDto> Cobros, decimal TotalCobrado, int PagosAnulados, decimal ImporteAnulado,
    IReadOnlyList<SerieDto> PorCanal, IReadOnlyList<SerieDto> PorHora, IReadOnlyList<SerieDto> PorDia,
    IReadOnlyList<ProductoVendidoDto> MasVendidos, int? StockBajo, int? PorVencer, int PedidosEnCurso,
    DateOnly? UltimaVenta = null);

public sealed record ParProductosDto(string ProductoA, string ProductoB, int Pedidos);

public sealed record ProductosReporteDto(
    PeriodoDto Periodo, string Sucursal, IReadOnlyList<ProductoVendidoDto> Productos, IReadOnlyList<string> SinVentas,
    IReadOnlyList<ParProductosDto> SeVendenJuntos, IReadOnlyList<SerieDto> PorFranja,
    DateOnly? UltimaVenta = null);

public sealed record LineaCostoDto(string Insumo, decimal Cantidad, string Unidad, decimal? CostoUnitario, decimal Costo);

/// <summary>Costo actual de la receta de un tamaño contra su precio de venta (sin opciones extra).</summary>
public sealed record RentabilidadDto(
    long ProductoId, long VarianteId, string Producto, string Variante, string Categoria, decimal Precio, decimal? Costo,
    decimal? Margen, decimal? MargenPorcentaje, bool SinReceta, bool CostosIncompletos, IReadOnlyList<LineaCostoDto> Lineas);

public sealed record ItemValorDto(string Nombre, decimal Cantidad, decimal Valor);

public sealed record ComplementariosDto(
    PeriodoDto Periodo, string Sucursal,
    decimal MermasValor, IReadOnlyList<ItemValorDto> Mermas, int ProductosDesechados,
    decimal ComprasValor, IReadOnlyList<ItemValorDto> ComprasPorProveedor,
    int PuntosGanados, int PuntosCanjeados, int PuntosVencidos, IReadOnlyList<ItemValorDto> CanjesPorRecompensa,
    int ClientesNuevos, int ClientesConCompras, int ClientesRecurrentes, decimal TicketPromedioClientes,
    int TurnosCaja, decimal Sobrantes, decimal Faltantes, decimal Ingresos, decimal Egresos,
    IReadOnlyList<ItemValorDto>? Promociones = null);
