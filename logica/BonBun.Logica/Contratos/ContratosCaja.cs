namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 6: comandas, caja, cobros y ticket.
// La app de Godot tiene copias en cliente-godot/scripts/Modelos/ContratosCaja.cs.
// ---------------------------------------------------------------------

// ---------- Comandas ----------

public sealed record ComandaItemDto(
    long Id, int Ronda, string Producto, string Variante, IReadOnlyList<string> Complementos, int Cantidad, string? Notas,
    string Estado, DateTime CreadoEn, DateTime? IniciadoEn, DateTime? ListoEn);

/// <summary>Un pedido en la pantalla de barra o cocina, con sus productos de ese sector.</summary>
public sealed record ComandaDto(
    long PedidoId, int Numero, string Canal, int? MesaNumero, string? Nombre, string EstadoPedido, DateTime CreadoEn,
    IReadOnlyList<ComandaItemDto> Items);

public sealed record PeticionEstadoItem(string? Estado);

// ---------- Cajas y turnos ----------

public sealed record CajaDto(long Id, long SucursalId, string Nombre, bool Activa, long? TurnoAbiertoId, string? AbiertoPor, DateTime? AbiertoEn);

public sealed record PeticionCaja(long? SucursalId, string? Nombre);

public sealed record PeticionAbrirTurno(long? CajaId, decimal? FondoInicial);

public sealed record PeticionCerrarTurno(decimal? EfectivoContado, string? Observaciones);

public sealed record PeticionMovimientoCaja(string? Tipo, decimal? Monto, string? Motivo);

public sealed record TotalMedioDto(string Medio, int Cantidad, decimal Total);

public sealed record MovimientoCajaDto(long Id, string Tipo, decimal Monto, string Motivo, string? Usuario, DateTime CreadoEn);

public sealed record PagoDto(
    long Id, long PedidoId, int PedidoNumero, string Medio, decimal Monto, decimal? Recibido, decimal Vuelto, string? Referencia,
    string Estado, string? Usuario, DateTime CreadoEn, string? MotivoAnulacion);

/// <summary>
/// Turno de caja con su resumen. Mientras está abierto, el efectivo esperado se calcula en el momento;
/// al cerrarlo queda guardado junto con lo contado y la diferencia (positiva: sobra; negativa: falta).
/// </summary>
public sealed record TurnoDto(
    long Id, long CajaId, string Caja, long SucursalId, string Estado,
    decimal FondoInicial, string? AbiertoPor, DateTime AbiertoEn, string? CerradoPor, DateTime? CerradoEn,
    IReadOnlyList<TotalMedioDto> Totales, decimal TotalCobrado, decimal Ingresos, decimal Egresos,
    decimal? EfectivoEsperado, decimal? EfectivoContado, decimal? Diferencia, string? Observaciones,
    IReadOnlyList<PagoDto> Pagos, IReadOnlyList<MovimientoCajaDto> Movimientos, int PedidosPorCobrar);

public sealed record TurnoResumenDto(
    long Id, string Caja, string Estado, string? AbiertoPor, DateTime AbiertoEn, DateTime? CerradoEn, decimal TotalCobrado, decimal? Diferencia);

// ---------- Cobros ----------

/// <summary>Un medio dentro de un cobro. En efectivo, "recibido" es lo que entregó el cliente (para el vuelto).</summary>
public sealed record PeticionPago(string? Medio, decimal? Monto, decimal? Recibido, string? Referencia);

/// <summary>Cobra un pedido (todo o una parte) con uno o varios medios, en un turno abierto.</summary>
public sealed record PeticionCobro(long? PedidoId, long? TurnoId, IReadOnlyList<PeticionPago>? Pagos, Guid? ClaveIdempotencia);

public sealed record PeticionAnularPago(string? Motivo);

public sealed record PorCobrarDto(
    long PedidoId, int Numero, string Canal, string Estado, string? Nombre, int? MesaNumero, decimal Total, decimal Pagado, decimal Saldo,
    DateTime CreadoEn);

// ---------- Ticket ----------

public sealed record TicketLineaDto(int Cantidad, string Descripcion, IReadOnlyList<string> Detalle, decimal Importe);

public sealed record TicketPagoDto(string Medio, decimal Monto);

/// <summary>Ticket no fiscal (no reemplaza a la factura).</summary>
public sealed record TicketDto(
    string Sucursal, string? Direccion, string? Ciudad, string? Telefono, int Numero, DateTime Fecha, string Canal, int? MesaNumero,
    string? Cliente, IReadOnlyList<TicketLineaDto> Lineas, decimal Subtotal, decimal CostoEnvio, decimal Total,
    IReadOnlyList<TicketPagoDto> Pagos, decimal Pagado, decimal Saldo, decimal Vuelto, string Leyenda,
    IReadOnlyList<TicketDescuentoDto>? Descuentos = null, int? PuntosGanados = null);

/// <summary>Un cupón aplicado en el ticket.</summary>
public sealed record TicketDescuentoDto(string Nombre, decimal Monto);
