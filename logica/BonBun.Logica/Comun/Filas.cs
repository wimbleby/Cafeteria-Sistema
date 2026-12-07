namespace BonBun.Comun;

// Tipos auxiliares que devuelven algunas consultas de las clases modelo.

// ---- Catalogo
public sealed record ProductoGrupo(long ProductoId, long GrupoId, int Orden);

public sealed record EstadoDisponibilidad(bool Disponible, string? Motivo);

// ---- Fidelizacion
/// <summary>Los datos de un cliente que usa el programa.</summary>
public sealed record DatosClientePrograma(long UsuarioId, string Nombre, string? Apodo, string Email, DateTime? FechaNacimiento);

/// <summary>Un cupón con lo que hace falta para mostrarlo (número del pedido y producto que cubre).</summary>
public sealed record CuponConDatos(Cupon Cupon, int? PedidoNumero, string? Producto);

// ---- Inventario
/// <summary>Un movimiento a registrar: la existencia, los lotes y el historial se actualizan juntos.</summary>
public sealed record NuevoMovimiento(
    long SucursalId, long InsumoId, string Tipo, decimal Cantidad, long? UsuarioId, DateTime Ahora,
    string? Motivo = null, long? PedidoId = null, long? ItemId = null, long? OrdenId = null, decimal? CostoUnitario = null,
    DateTime? VenceEn = null);

// ---- Pedidos
/// <summary>Pedido abierto en una mesa (para el plano del salón).</summary>
public sealed record PedidoEnMesa(long PedidoId, long MesaId, int Numero, string Estado, int? Comensales, decimal Total, DateTime CreadoEn,
    decimal Pagado, long ItemsListos);

/// <summary>Un producto en la pantalla de barra o cocina, con los datos de su pedido.</summary>
public sealed class ItemEnComanda
{
    public long ItemId { get; set; }
    public long PedidoId { get; set; }
    public int Numero { get; set; }
    public string Canal { get; set; } = "";
    public int? MesaNumero { get; set; }
    public string? Nombre { get; set; }
    public string EstadoPedido { get; set; } = "";
    public DateTime PedidoCreadoEn { get; set; }
    public int Ronda { get; set; }
    public string Producto { get; set; } = "";
    public string Variante { get; set; } = "";
    public int Cantidad { get; set; }
    public string? Notas { get; set; }
    public string Estado { get; set; } = "";
    public DateTime CreadoEn { get; set; }
    public DateTime? IniciadoEn { get; set; }
    public DateTime? ListoEn { get; set; }
    public List<string> Complementos { get; set; } = [];
}

// ---- Promociones
public sealed record UsoPromocion(long PromocionId, int Usos, decimal Total);

// ---- Reportes
// Filas crudas que el servicio de reportes agrupa (los volúmenes de una cafetería
// permiten agrupar en memoria y así convertir horas a la zona de cada sucursal).

public sealed class PedidoReporte
{
    public long Id { get; set; }
    public long SucursalId { get; set; }
    public DateTime FechaLocal { get; set; }
    public DateTime CreadoEn { get; set; }
    public string Canal { get; set; } = "";
    public string Origen { get; set; } = "";
    public string Estado { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal CostoEnvio { get; set; }
    public decimal Descuento { get; set; }
    public decimal Total { get; set; }
    public long? ClienteUsuarioId { get; set; }
}

public sealed class ItemReporte
{
    public long PedidoId { get; set; }
    public long ProductoId { get; set; }
    public long VarianteId { get; set; }
    public string Producto { get; set; } = "";
    public string Categoria { get; set; } = "";
    public int Cantidad { get; set; }
    public decimal Subtotal { get; set; }
    public decimal? CostoUnitario { get; set; }
}

public sealed class PagoReporte
{
    public string Medio { get; set; } = "";
    public decimal Monto { get; set; }
    public string Estado { get; set; } = "";
}

public sealed class VarianteReporte
{
    public long ProductoId { get; set; }
    public long VarianteId { get; set; }
    public string Producto { get; set; } = "";
    public string Variante { get; set; } = "";
    public string Categoria { get; set; } = "";
    public decimal PrecioLista { get; set; }
    public long Activo { get; set; }
}

public sealed class LineaRecetaReporte
{
    public long VarianteId { get; set; }
    public long InsumoId { get; set; }
    public string Insumo { get; set; } = "";
    public string Unidad { get; set; } = "";
    public decimal Cantidad { get; set; }
    public decimal? CostoUnitario { get; set; }
}

public sealed class CajaReporte
{
    public long Turnos { get; set; }
    public decimal Sobrantes { get; set; }
    public decimal Faltantes { get; set; }
    public decimal Ingresos { get; set; }
    public decimal Egresos { get; set; }
}
