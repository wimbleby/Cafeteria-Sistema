namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 8: fidelización.
// La app de Godot tiene copias en cliente-godot/scripts/Modelos/ContratosFidelizacion.cs.
// ---------------------------------------------------------------------

public sealed record ProgramaFidelizacionDto(
    decimal PesosPorPunto, int MesesVigencia, int PremiumCompras, int PremiumDias, int PremiumMeses,
    int CumpleanosPuntos, int CumpleanosDias, int CuponDias, bool Activo);

public sealed record PeticionProgramaFidelizacion(
    decimal? PesosPorPunto, int? MesesVigencia, int? PremiumCompras, int? PremiumDias, int? PremiumMeses,
    int? CumpleanosPuntos, int? CumpleanosDias, int? CuponDias, bool? Activo);

/// <summary>
/// Una recompensa. Para el cliente, PuedeCanjear dice si le alcanza (y si es premium cuando hace falta);
/// si no, MotivoNoCanjeable explica por qué.
/// </summary>
public sealed record RecompensaDto(
    long Id, string Nombre, string? Descripcion, string Tipo, int Puntos, long? VarianteId, string? Producto,
    decimal? Porcentaje, decimal? Tope, int? Stock, bool SoloPremium, bool RegaloCumpleanos, bool Activa, int Orden,
    bool PuedeCanjear = false, string? MotivoNoCanjeable = null);

public sealed record PeticionRecompensa(
    string? Nombre, string? Descripcion, string? Tipo, int? Puntos, long? VarianteId, decimal? Porcentaje, decimal? Tope,
    int? Stock, bool? SoloPremium, bool? RegaloCumpleanos, bool? Activa, int? Orden);

/// <summary>Estado: DISPONIBLE, USADO, ANULADO o VENCIDO. Origen: PUNTOS o CUMPLEANOS.</summary>
public sealed record CuponDto(
    long Id, string Codigo, string Nombre, string Tipo, string Detalle, string Origen, string Estado, int Puntos, DateOnly VenceEn,
    long? PedidoId, int? PedidoNumero, decimal? Descuento, DateTime? UsadoEn, DateTime CreadoEn);

public sealed record MovimientoPuntosDto(
    long Id, string Tipo, int Puntos, int SaldoDespues, int? PedidoNumero, string? Cupon, string? Motivo, DateTime CreadoEn);

public sealed record VencimientoPuntosDto(int Puntos, DateOnly VenceEn);

/// <summary>
/// Regalo de cumpleaños. Estado: SIN_FECHA (no cargó su fecha de nacimiento), FUERA_DE_FECHA, DISPONIBLE o YA_ELEGIDO.
/// Opciones: las recompensas marcadas como regalo; además se puede elegir <see cref="Puntos"/> puntos.
/// </summary>
public sealed record CumpleanosDto(string Estado, DateOnly? Cumpleanos, DateOnly? Desde, DateOnly? Hasta, int Puntos, IReadOnlyList<RecompensaDto> Opciones);

/// <summary>La tarjeta del cliente con todo lo que necesita ver. Nivel: PUNTOS o PREMIUM.</summary>
public sealed record MiFidelizacionDto(
    string Codigo, string Nombre, string? Apodo, string Nivel, DateOnly? PremiumHasta, int Saldo, VencimientoPuntosDto? ProximoVencimiento,
    int ComprasEnPeriodo, ProgramaFidelizacionDto Programa, CumpleanosDto Cumpleanos,
    IReadOnlyList<RecompensaDto> Recompensas, IReadOnlyList<CuponDto> Cupones, IReadOnlyList<MovimientoPuntosDto> Movimientos);

/// <summary>Un cliente del programa, como lo ve el personal.</summary>
public sealed record ClienteProgramaDto(
    long UsuarioId, string Nombre, string? Apodo, string Email, string Codigo, string Nivel, DateOnly? PremiumHasta, string? PremiumOrigen,
    int Saldo, IReadOnlyList<CuponDto> CuponesDisponibles);

public sealed record ClienteProgramaDetalleDto(
    ClienteProgramaDto Cliente, int ComprasEnPeriodo, bool TieneCumpleanos, VencimientoPuntosDto? ProximoVencimiento,
    IReadOnlyList<CuponDto> Cupones, IReadOnlyList<MovimientoPuntosDto> Movimientos);

public sealed record PeticionCanje(long? RecompensaId);

/// <summary>Regalo de cumpleaños: una recompensa marcada para cumpleaños, o los puntos de regalo (Puntos = true).</summary>
public sealed record PeticionCumpleanos(long? RecompensaId, bool? Puntos);

public sealed record PeticionPremium(bool? Premium, DateOnly? Hasta, string? Motivo);

public sealed record PeticionAjustePuntos(int? Puntos, string? Motivo);

/// <summary>El código de la tarjeta del cliente o de un cupón (escaneado o escrito).</summary>
public sealed record PeticionCodigo(string? Codigo, long? SucursalId = null);

// ---------- En el pedido ----------

public sealed record CuponAplicadoDto(long Id, string Codigo, string Nombre, string Tipo, decimal Descuento);

/// <summary>El cliente del programa identificado en el pedido.</summary>
public sealed record ClientePedidoDto(long UsuarioId, string Nombre, string Codigo, string Nivel, int Saldo, IReadOnlyList<CuponDto> CuponesDisponibles);
