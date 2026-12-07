namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 9: promociones. Copias en cliente-godot/scripts/Modelos/ContratosPromociones.cs.
// Estado: ACTIVA, PAUSADA, PROGRAMADA (todavía no empezó) o VENCIDA.
// ---------------------------------------------------------------------

public sealed record GrupoPromocionDto(string Nombre, int Cantidad, IReadOnlyList<long> ProductoIds, IReadOnlyList<long> CategoriaIds, string Contenido);

public sealed record PromocionDto(
    long Id, string Nombre, string? Descripcion, string Beneficio, decimal Valor, decimal? Tope, string Aplicacion, string? Codigo,
    string Segmento, string Canales, decimal? MontoMinimo, DateOnly? VigenteDesde, DateOnly? VigenteHasta, int DiasSemana,
    TimeOnly? HoraDesde, TimeOnly? HoraHasta, int? LimiteUsos, int? LimitePorCliente, bool LimiteClienteAnual, int Prioridad,
    bool Combinable, bool CombinaConCupones, bool Activa, string Estado, IReadOnlyList<long> SucursalIds,
    IReadOnlyList<GrupoPromocionDto> Grupos, int Usos, decimal TotalDescontado, string Resumen);

public sealed record PeticionGrupoPromocion(string? Nombre, int? Cantidad, IReadOnlyList<long>? ProductoIds, IReadOnlyList<long>? CategoriaIds);

public sealed record PeticionPromocion(
    string? Nombre, string? Descripcion, string? Beneficio, decimal? Valor, decimal? Tope, string? Aplicacion, string? Codigo,
    string? Segmento, string? Canales, decimal? MontoMinimo, DateOnly? VigenteDesde, DateOnly? VigenteHasta, int? DiasSemana,
    TimeOnly? HoraDesde, TimeOnly? HoraHasta, int? LimiteUsos, int? LimitePorCliente, bool LimiteClienteAnual, int? Prioridad,
    bool Combinable, bool CombinaConCupones, IReadOnlyList<long>? SucursalIds, IReadOnlyList<PeticionGrupoPromocion>? Grupos);

/// <summary>Una promoción en un pedido. Descuento 0: se cargó pero no aplica (el detalle dice por qué).</summary>
public sealed record PromocionAplicadaDto(long PromocionId, string Nombre, string Origen, decimal Descuento, string? Detalle, string? Motivo, string? AplicadaPor);

/// <summary>Promociones con código o manuales que la caja puede cargar en un pedido.</summary>
public sealed record PromocionDisponibleDto(long Id, string Nombre, string? Descripcion, string Aplicacion, string Resumen);

/// <summary>Cargar una promoción en un pedido: por código o, si es manual, por id y con motivo.</summary>
public sealed record PeticionAplicarPromocion(string? Codigo, long? PromocionId, string? Motivo);
