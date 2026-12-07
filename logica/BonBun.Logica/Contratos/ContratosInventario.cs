namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 7: inventario, recetas y compras.
// La app de Godot tiene copias en cliente-godot/scripts/Modelos/ContratosInventario.cs.
// ---------------------------------------------------------------------

// ---------- Insumos y existencias ----------

/// <summary>Un insumo con su existencia en la sucursal. Estado: OK, BAJO, SIN_STOCK o NEGATIVO.</summary>
public sealed record ExistenciaDto(
    long InsumoId, string Nombre, string Categoria, string Unidad, decimal? CostoUnitario, bool Activo,
    decimal Cantidad, decimal Minimo, string Estado, DateOnly? ProximoVencimiento, int UsadoEnRecetas);

public sealed record PeticionInsumo(string? Nombre, string? Categoria, string? Unidad, decimal? CostoUnitario, bool? Activo);

public sealed record PeticionMinimo(long? SucursalId, decimal? Minimo);

public sealed record PeticionMerma(long? SucursalId, long? InsumoId, decimal? Cantidad, string? Motivo);

/// <summary>Conteo físico: la existencia pasa a ser lo contado (la diferencia queda como ajuste).</summary>
public sealed record PeticionAjuste(long? SucursalId, long? InsumoId, decimal? CantidadContada, string? Motivo, DateOnly? VenceEn);

public sealed record MovimientoInventarioDto(
    long Id, long InsumoId, string Insumo, string Unidad, string Tipo, decimal Cantidad, decimal ExistenciaDespues,
    int? PedidoNumero, long? OrdenId, string? Motivo, string? Usuario, DateTime CreadoEn);

public sealed record LoteDto(long Id, long InsumoId, string Insumo, string Unidad, decimal Restante, DateOnly VenceEn, bool Vencido);

public sealed record AlertasInventarioDto(IReadOnlyList<ExistenciaDto> StockBajo, IReadOnlyList<LoteDto> Vencimientos);

// ---------- Recetas ----------

public sealed record LineaRecetaDto(long InsumoId, string Insumo, string Unidad, decimal Cantidad, long? ReemplazaInsumoId = null, string? Reemplaza = null);

public sealed record VarianteRecetaDto(long VarianteId, string Nombre, bool Activa, IReadOnlyList<LineaRecetaDto> Lineas);

public sealed record ProductoRecetaDto(long ProductoId, string Nombre, string Categoria, bool Activo, IReadOnlyList<VarianteRecetaDto> Variantes);

public sealed record ComplementoRecetaDto(long ComplementoId, string Nombre, string Grupo, bool Activo, IReadOnlyList<LineaRecetaDto> Lineas);

/// <summary>Un insumo para armar recetas (sin la existencia de ninguna sucursal).</summary>
public sealed record InsumoRecetaDto(long Id, string Nombre, string Categoria, string Unidad, bool Activo);

/// <summary>Todas las recetas, con los insumos que se pueden usar (así el editor no necesita una sucursal).</summary>
public sealed record RecetasDto(IReadOnlyList<ProductoRecetaDto> Productos, IReadOnlyList<ComplementoRecetaDto> Complementos, IReadOnlyList<InsumoRecetaDto> Insumos);

public sealed record PeticionLineaReceta(long? InsumoId, decimal? Cantidad, long? ReemplazaInsumoId);

public sealed record PeticionReceta(IReadOnlyList<PeticionLineaReceta>? Lineas);

/// <summary>Barra o cocina tiró un producto (salió mal): se descuenta como merma y vuelve a "por preparar".</summary>
public sealed record PeticionDesechar(string? Motivo);

// ---------- Proveedores y compras ----------

public sealed record ProveedorDto(long Id, string Nombre, string? Cuit, string? Contacto, string? Telefono, string? Email, string? Notas, bool Activo);

public sealed record PeticionProveedor(string? Nombre, string? Cuit, string? Contacto, string? Telefono, string? Email, string? Notas, bool? Activo);

public sealed record LineaOrdenDto(long Id, long InsumoId, string Insumo, string Unidad, decimal Cantidad, decimal PrecioUnitario, decimal Recibido, decimal Subtotal);

/// <summary>AccionesPosibles: EDITAR, ENVIAR, APROBAR, RECHAZAR, RECIBIR, CANCELAR (según el estado y quién la mira).</summary>
public sealed record OrdenCompraDto(
    long Id, long SucursalId, string Sucursal, long ProveedorId, string Proveedor, string? ProveedorContacto, string Estado, string? Notas,
    decimal TotalEstimado, string? CreadoPor, DateTime CreadoEn, DateTime? EnviadaEn, string? AprobadoPor, DateTime? AprobadoEn,
    string? MotivoRechazo, IReadOnlyList<LineaOrdenDto> Lineas, IReadOnlyList<string> AccionesPosibles);

public sealed record OrdenCompraResumenDto(
    long Id, long SucursalId, string Proveedor, string Estado, decimal TotalEstimado, int CantidadLineas, string? CreadoPor, DateTime CreadoEn,
    DateTime ActualizadoEn);

public sealed record PeticionLineaOrden(long? InsumoId, decimal? Cantidad, decimal? PrecioUnitario);

public sealed record PeticionOrdenCompra(long? SucursalId, long? ProveedorId, string? Notas, IReadOnlyList<PeticionLineaOrden>? Lineas);

public sealed record PeticionMotivo(string? Motivo);

public sealed record PeticionLineaRecepcion(long? LineaId, decimal? Cantidad, decimal? PrecioUnitario, DateOnly? VenceEn);

/// <summary>Lo que llegó. Con "finalizar", la orden queda recibida aunque falte algo.</summary>
public sealed record PeticionRecepcion(IReadOnlyList<PeticionLineaRecepcion>? Lineas, bool? Finalizar);

public sealed record SugerenciaCompraDto(long InsumoId, string Insumo, string Unidad, decimal Cantidad, decimal Minimo, decimal Sugerido, decimal? CostoUnitario);

public sealed record PrecioProveedorDto(long ProveedorId, string Proveedor, decimal PrecioUnitario, DateTime Fecha);
