namespace BonBun.Entidades;

// Entidades de la migración V006 (mesas, pedidos y direcciones).

public sealed class Mesa
{
    public long Id { get; set; }
    public long SucursalId { get; set; }
    public int Numero { get; set; }
    public int Capacidad { get; set; }
    public bool Activa { get; set; }
}

public sealed class ClienteDireccion
{
    public long Id { get; set; }
    public long ClienteId { get; set; }
    public string Alias { get; set; } = "";
    public string CalleNumero { get; set; } = "";
    public string? PisoDepto { get; set; }
    public string Ciudad { get; set; } = "";
    public string? Referencias { get; set; }
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
    public bool Activa { get; set; }

    public string TextoCompleto =>
        CalleNumero + (string.IsNullOrWhiteSpace(PisoDepto) ? "" : $" ({PisoDepto})") + $", {Ciudad}"
        + (string.IsNullOrWhiteSpace(Referencias) ? "" : $". {Referencias}");
}

public sealed class Pedido
{
    public long Id { get; set; }
    public long SucursalId { get; set; }
    public DateTime FechaLocal { get; set; }
    public int Numero { get; set; }
    public string Canal { get; set; } = "";
    public string Origen { get; set; } = "";
    public string Estado { get; set; } = "";
    public long? ClienteUsuarioId { get; set; }
    public long? MesaId { get; set; }
    public int? Comensales { get; set; }
    public string? NombreCliente { get; set; }
    public string? TelefonoContacto { get; set; }
    public string? DireccionTexto { get; set; }
    public decimal? DireccionLatitud { get; set; }
    public decimal? DireccionLongitud { get; set; }
    public decimal? DistanciaKm { get; set; }
    public string? Notas { get; set; }
    public decimal Subtotal { get; set; }
    public decimal CostoEnvio { get; set; }
    /// <summary>Lo que descuentan los cupones aplicados. Total = Subtotal + CostoEnvio - Descuento.</summary>
    public decimal Descuento { get; set; }
    public decimal Total { get; set; }
    public decimal Pagado { get; set; }
    /// <summary>Puntos que sumó el cliente (null: todavía no se acreditaron).</summary>
    public int? PuntosGanados { get; set; }
    public Guid? ClaveIdempotencia { get; set; }
    public long? CreadoPorId { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
    public DateTime? CerradoEn { get; set; }
    public string? MotivoCancelacion { get; set; }
}

public sealed class PedidoItem
{
    public long Id { get; set; }
    public long PedidoId { get; set; }
    public int Ronda { get; set; }
    public long ProductoId { get; set; }
    public long VarianteId { get; set; }
    public string NombreProducto { get; set; } = "";
    public string NombreVariante { get; set; } = "";
    public string Sector { get; set; } = "";
    public decimal PrecioUnitario { get; set; }
    public int Cantidad { get; set; }
    public decimal Subtotal { get; set; }
    public string? Notas { get; set; }
    public string Estado { get; set; } = "PENDIENTE";
    public DateTime? IniciadoEn { get; set; }
    public DateTime? ListoEn { get; set; }
    public DateTime? EntregadoEn { get; set; }
    public bool StockDescontado { get; set; }
    public int Desechos { get; set; }
    public bool Anulado { get; set; }
    public string? MotivoAnulacion { get; set; }
    public DateTime CreadoEn { get; set; }
    public long? CreadoPorId { get; set; }
    public List<PedidoItemComplemento> Complementos { get; set; } = [];
}

public sealed class PedidoItemComplemento
{
    public long Id { get; set; }
    public long ItemId { get; set; }
    public long ComplementoId { get; set; }
    public string Nombre { get; set; } = "";
    public decimal Precio { get; set; }
}

public sealed class PedidoHistorial
{
    public long Id { get; set; }
    public long PedidoId { get; set; }
    public string? EstadoAnterior { get; set; }
    public string EstadoNuevo { get; set; } = "";
    public long? UsuarioId { get; set; }
    public string? UsuarioNombre { get; set; }
    public string? Motivo { get; set; }
    public DateTime OcurridoEn { get; set; }
}

// Entidades de la migración V008 (caja).

public sealed class Caja
{
    public long Id { get; set; }
    public long SucursalId { get; set; }
    public string Nombre { get; set; } = "";
    public bool Activa { get; set; }
}

public sealed class TurnoCaja
{
    public long Id { get; set; }
    public long CajaId { get; set; }
    public long SucursalId { get; set; }
    public string Estado { get; set; } = "";
    public decimal FondoInicial { get; set; }
    public long AbiertoPorId { get; set; }
    public DateTime AbiertoEn { get; set; }
    public long? CerradoPorId { get; set; }
    public DateTime? CerradoEn { get; set; }
    public decimal? EfectivoEsperado { get; set; }
    public decimal? EfectivoContado { get; set; }
    public decimal? Diferencia { get; set; }
    public string? Observaciones { get; set; }
}

public sealed class Pago
{
    public long Id { get; set; }
    public long PedidoId { get; set; }
    public long TurnoId { get; set; }
    public string Medio { get; set; } = "";
    public decimal Monto { get; set; }
    public decimal? Recibido { get; set; }
    public decimal Vuelto { get; set; }
    public string? Referencia { get; set; }
    public string? Proveedor { get; set; }
    public string Estado { get; set; } = "";
    public Guid? ClaveIdempotencia { get; set; }
    public long CreadoPorId { get; set; }
    public DateTime CreadoEn { get; set; }
    public long? AnuladoPorId { get; set; }
    public DateTime? AnuladoEn { get; set; }
    public string? MotivoAnulacion { get; set; }
}

public sealed class MovimientoCaja
{
    public long Id { get; set; }
    public long TurnoId { get; set; }
    public string Tipo { get; set; } = "";
    public decimal Monto { get; set; }
    public string Motivo { get; set; } = "";
    public long CreadoPorId { get; set; }
    public DateTime CreadoEn { get; set; }
}

// Entidades de la migración V009 (inventario y compras).

public sealed class Insumo
{
    public long Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Categoria { get; set; } = "";
    public string Unidad { get; set; } = "";
    public decimal? CostoUnitario { get; set; }
    public bool Activo { get; set; }
}

public sealed class Proveedor
{
    public long Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Cuit { get; set; }
    public string? Contacto { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Notas { get; set; }
    public bool Activo { get; set; }
}

public sealed class OrdenCompra
{
    public long Id { get; set; }
    public long SucursalId { get; set; }
    public long ProveedorId { get; set; }
    public string Estado { get; set; } = "";
    public string? Notas { get; set; }
    public decimal TotalEstimado { get; set; }
    public long CreadoPorId { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? EnviadaEn { get; set; }
    public long? AprobadoPorId { get; set; }
    public DateTime? AprobadoEn { get; set; }
    public string? MotivoRechazo { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

public sealed class OrdenCompraLinea
{
    public long Id { get; set; }
    public long OrdenId { get; set; }
    public long InsumoId { get; set; }
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Recibido { get; set; }
}
