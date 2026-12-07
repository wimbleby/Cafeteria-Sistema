namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 5: mesas, pedidos, direcciones y delivery.
// La app de Godot tiene copias en cliente-godot/scripts/Modelos/.
// ---------------------------------------------------------------------

// ---------- Mesas ----------

/// <summary>Estado: LIBRE, OCUPADA o CUENTA_PEDIDA (según el pedido abierto, si hay).</summary>
public sealed record MesaDto(
    long Id,
    long SucursalId,
    int Numero,
    int Capacidad,
    bool Activa,
    string Estado,
    long? PedidoId,
    int? PedidoNumero,
    int? Comensales,
    decimal? Total,
    DateTime? AbiertaDesde,
    decimal? Pagado = null,
    int ItemsListos = 0);

public sealed record PeticionMesa(long? SucursalId, int? Numero, int? Capacidad, bool? Activa);

public sealed record PeticionMesasLote(long? SucursalId, int? Desde, int? Hasta, int? Capacidad);

// ---------- Pedidos ----------

public sealed record PeticionItemPedido(long? ProductoId, long? VarianteId, IReadOnlyList<long>? ComplementoIds, int? Cantidad, string? Notas);

/// <summary>Pedido cargado en el local (mozo o caja). Canal SALON (con mesa) o MOSTRADOR.</summary>
public sealed record PeticionPedidoLocal(
    long? SucursalId,
    string? Canal,
    long? MesaId,
    int? Comensales,
    string? NombreCliente,
    string? Notas,
    IReadOnlyList<PeticionItemPedido>? Items,
    Guid? ClaveIdempotencia);

public sealed record PeticionAgregarItems(IReadOnlyList<PeticionItemPedido>? Items);

public sealed record PeticionCambioEstadoPedido(string? Estado, string? Motivo);

public sealed record PeticionAnularItem(string? Motivo);

/// <summary>Pedido del cliente desde la app: RETIRO o DELIVERY (con una dirección guardada).</summary>
public sealed record PeticionPedidoCliente(
    long? SucursalId,
    string? Tipo,
    long? DireccionId,
    string? Notas,
    IReadOnlyList<PeticionItemPedido>? Items,
    Guid? ClaveIdempotencia,
    IReadOnlyList<string>? Cupones = null,
    IReadOnlyList<string>? CodigosPromocion = null);

public sealed record ItemPedidoDto(
    long Id,
    int Ronda,
    long ProductoId,
    string Producto,
    string Variante,
    IReadOnlyList<string> Complementos,
    decimal PrecioUnitario,
    int Cantidad,
    decimal Subtotal,
    string? Notas,
    string Sector,
    bool Anulado,
    string? MotivoAnulacion,
    string Estado);

public sealed record HistorialPedidoDto(string? EstadoAnterior, string EstadoNuevo, string? Usuario, string? Motivo, DateTime OcurridoEn);

/// <summary>
/// AccionesPosibles: estados a los que el usuario actual puede pasar el pedido, más AGREGAR_ITEMS, ANULAR_ITEM,
/// COBRAR (tiene saldo y el usuario opera la caja) y ENTREGAR_LISTOS (mesa con productos listos para llevar).
/// </summary>
public sealed record PedidoDto(
    long Id,
    int Numero,
    long SucursalId,
    string Sucursal,
    string Canal,
    string Origen,
    string Estado,
    string? Cliente,
    int? MesaNumero,
    int? Comensales,
    string? NombreCliente,
    string? TelefonoContacto,
    string? DireccionTexto,
    decimal? DistanciaKm,
    string? Notas,
    decimal Subtotal,
    decimal CostoEnvio,
    decimal Total,
    DateTime CreadoEn,
    DateTime ActualizadoEn,
    string? MotivoCancelacion,
    IReadOnlyList<ItemPedidoDto> Items,
    IReadOnlyList<HistorialPedidoDto> Historial,
    IReadOnlyList<string> AccionesPosibles,
    decimal Pagado,
    decimal Saldo,
    IReadOnlyList<PagoDto> Pagos,
    decimal Descuento = 0,
    IReadOnlyList<CuponAplicadoDto>? Cupones = null,
    ClientePedidoDto? ClientePrograma = null,
    int? PuntosGanados = null,
    IReadOnlyList<PromocionAplicadaDto>? Promociones = null);

public sealed record PedidoResumenDto(
    long Id,
    int Numero,
    long SucursalId,
    string Canal,
    string Origen,
    string Estado,
    string? Nombre,
    int? MesaNumero,
    decimal Total,
    int CantidadItems,
    DateTime CreadoEn,
    DateTime ActualizadoEn,
    decimal Pagado = 0)
{
    public decimal Saldo => Total > Pagado ? Total - Pagado : 0;
}

public sealed record FiltroPedidos(long? SucursalId, bool? Activos, string? Canal, string? Estado, int? Pagina, int? Tamano);

public sealed record ItemCotizadoDto(string Producto, string Variante, IReadOnlyList<string> Complementos, int Cantidad, decimal PrecioUnitario, decimal Subtotal);

/// <summary>Lo que va a costar el pedido (calculado en el servidor) y si se puede hacer.</summary>
public sealed record CotizacionPedidoDto(
    decimal Subtotal,
    decimal CostoEnvio,
    decimal Total,
    decimal? EnvioGratisDesde,
    decimal? DistanciaKm,
    IReadOnlyList<ItemCotizadoDto> Items,
    decimal Descuento = 0,
    IReadOnlyList<CuponAplicadoDto>? Cupones = null,
    IReadOnlyList<PromocionAplicadaDto>? Promociones = null);

// ---------- Direcciones ----------

public sealed record DireccionDto(long Id, string Alias, string CalleNumero, string? PisoDepto, string Ciudad, string? Referencias, bool Ubicada);

public sealed record PeticionDireccion(string? Alias, string? CalleNumero, string? PisoDepto, string? Ciudad, string? Referencias);

// ---------- Delivery por sucursal ----------

/// <summary>Si no se mandan latitud y longitud, se ubica la sucursal por su dirección y ciudad.</summary>
public sealed record PeticionDeliverySucursal(
    bool? RetiroActivo,
    bool? DeliveryActivo,
    decimal? RadioKm,
    decimal? CostoEnvio,
    decimal? GratisDesde,
    decimal? Latitud,
    decimal? Longitud);
