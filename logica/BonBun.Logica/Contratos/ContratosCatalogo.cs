namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Etapa 4: catálogo, carta, sucursales y cuenta del cliente.
// La app de Godot tiene copias en cliente-godot/scripts/Modelos/.
// ---------------------------------------------------------------------

// ---------- Gestión del catálogo ----------

public sealed record CategoriaDto(long Id, string Nombre, string? Descripcion, bool UsaTamanos, int Orden, bool Activa, int CantidadProductos);

/// <summary>UsaTamanos: sus productos se venden en tamaños (bebidas).</summary>
public sealed record PeticionCategoria(string? Nombre, string? Descripcion, bool? UsaTamanos, int? Orden, bool? Activa);

/// <summary>PrecioSucursal: precio propio de la sucursal consultada (null = usa el de lista).</summary>
public sealed record VarianteDto(long Id, string Nombre, decimal PrecioLista, decimal? PrecioSucursal, int Orden, bool Activa)
{
    public decimal PrecioVigente => PrecioSucursal ?? PrecioLista;
}

public sealed record ProductoDto(
    long Id,
    long CategoriaId,
    string Categoria,
    string Nombre,
    string? Descripcion,
    string Sector,
    string? ImagenCodigo,
    int Orden,
    bool Activo,
    IReadOnlyList<VarianteDto> Variantes,
    IReadOnlyList<long> GrupoIds,
    bool Disponible,
    string? MotivoNoDisponible);

/// <summary>Id null = variante nueva. Las variantes que no vienen se desactivan (no se borran).</summary>
public sealed record PeticionVariante(long? Id, string? Nombre, decimal? PrecioLista, bool? Activa);

public sealed record PeticionProducto(
    long? CategoriaId,
    string? Nombre,
    string? Descripcion,
    string? Sector,
    int? Orden,
    bool? Activo,
    IReadOnlyList<PeticionVariante>? Variantes,
    IReadOnlyList<long>? GrupoIds);

public sealed record ComplementoDto(long Id, string Nombre, decimal PrecioLista, decimal? PrecioSucursal, int Orden, bool Activo);

public sealed record GrupoComplementoDto(
    long Id,
    string Nombre,
    string? Descripcion,
    int Minimo,
    int Maximo,
    int Orden,
    bool Activo,
    int CantidadProductos,
    IReadOnlyList<ComplementoDto> Complementos);

public sealed record PeticionComplemento(long? Id, string? Nombre, decimal? PrecioLista, bool? Activo);

public sealed record PeticionGrupoComplemento(
    string? Nombre,
    string? Descripcion,
    int? Minimo,
    int? Maximo,
    int? Orden,
    bool? Activo,
    IReadOnlyList<PeticionComplemento>? Complementos);

/// <summary>Precio null = la sucursal vuelve a usar el precio de lista.</summary>
public sealed record PrecioVarianteSucursal(long VarianteId, decimal? Precio);

public sealed record PrecioComplementoSucursal(long ComplementoId, decimal? Precio);

public sealed record PeticionPreciosSucursal(
    IReadOnlyList<PrecioVarianteSucursal>? Variantes,
    IReadOnlyList<PrecioComplementoSucursal>? Complementos);

public sealed record PeticionDisponibilidad(bool Disponible, string? Motivo);

public sealed record ImagenSubida(string Codigo, string TipoMime, int Ancho, int Alto, int TamanoBytes);

// ---------- Carta (lo que ve el cliente) ----------

/// <summary>Incluye cómo se puede pedir en la sucursal (retiro, delivery y su costo).</summary>
public sealed record SucursalCartaDto(
    long Id,
    string Nombre,
    string? Direccion,
    string? Ciudad,
    bool RetiroActivo,
    bool DeliveryActivo,
    decimal DeliveryRadioKm,
    decimal DeliveryCosto,
    decimal? DeliveryGratisDesde);

public sealed record OpcionCartaDto(long Id, string Nombre, decimal Precio);

/// <summary>PreferidaId: la opción que el cliente marcó como preferida en este grupo (si tiene).</summary>
public sealed record GrupoCartaDto(long Id, string Nombre, string? Descripcion, int Minimo, int Maximo, long? PreferidaId,
    IReadOnlyList<OpcionCartaDto> Opciones);

public sealed record VarianteCartaDto(long Id, string Nombre, decimal Precio);

public sealed record ProductoCartaDto(
    long Id,
    string Nombre,
    string? Descripcion,
    string? ImagenCodigo,
    bool Disponible,
    string? MotivoNoDisponible,
    decimal PrecioDesde,
    bool EsFavorito,
    IReadOnlyList<VarianteCartaDto> Variantes,
    IReadOnlyList<GrupoCartaDto> Grupos);

public sealed record CategoriaCartaDto(long Id, string Nombre, string? Descripcion, IReadOnlyList<ProductoCartaDto> Productos);

public sealed record CartaDto(SucursalCartaDto Sucursal, IReadOnlyList<CategoriaCartaDto> Categorias);

public sealed record PeticionCotizacion(long? SucursalId, long? ProductoId, long? VarianteId, IReadOnlyList<long>? ComplementoIds, int? Cantidad);

public sealed record LineaCotizacionDto(string Concepto, decimal Importe);

public sealed record CotizacionDto(decimal PrecioUnitario, int Cantidad, decimal Total, bool Disponible, IReadOnlyList<LineaCotizacionDto> Lineas);

// ---------- Sucursales ----------

public sealed record SucursalDetalleDto(
    long Id,
    string Codigo,
    string Nombre,
    string? Direccion,
    string? Ciudad,
    string? Telefono,
    string? Email,
    string ZonaHoraria,
    bool Activa,
    int CantidadEmpleados,
    int CantidadPreciosPropios,
    decimal? Latitud,
    decimal? Longitud,
    bool RetiroActivo,
    bool DeliveryActivo,
    decimal DeliveryRadioKm,
    decimal DeliveryCosto,
    decimal? DeliveryGratisDesde,
    int CantidadMesas);

public sealed record PeticionSucursal(
    string? Codigo,
    string? Nombre,
    string? Direccion,
    string? Ciudad,
    string? Telefono,
    string? Email,
    string? ZonaHoraria,
    bool? Activa);

// ---------- Mi cuenta ----------

public sealed record PeticionActualizarPerfil(
    string? Nombre,
    string? Apellido,
    string? Telefono,
    DateOnly? FechaNacimiento,
    bool? AceptaComunicaciones,
    long? SucursalPreferidaId,
    string? Apodo = null);

public sealed record FavoritoDto(long ProductoId, string Nombre, string Categoria, string? ImagenCodigo, bool Activo, DateTime AgregadoEn);

public sealed record OpcionSimpleDto(long Id, string Nombre);

public sealed record PreferenciaGrupoDto(long GrupoId, string Grupo, long? ComplementoId, IReadOnlyList<OpcionSimpleDto> Opciones);

public sealed record PreferenciasDto(string? Notas, IReadOnlyList<PreferenciaGrupoDto> Grupos);

public sealed record EleccionPreferencia(long GrupoId, long? ComplementoId);

public sealed record PeticionPreferencias(string? Notas, IReadOnlyList<EleccionPreferencia>? Elecciones);

public sealed record PeticionEliminarCuenta(string? Password, string? Confirmacion);

public sealed record SesionResumenDto(DateTime CreadaEn, DateTime? UltimoUsoEn, DateTime ExpiraEn, bool Vigente, string? Dispositivo, string? Ip);

public sealed record ActividadDto(DateTime OcurridoEn, string Accion, string Resultado, string? Ip);

/// <summary>Todo lo que Bon&amp;Bun guarda de la persona (derecho de acceso, Ley 25.326).</summary>
public sealed record DatosPersonalesDto(
    DateTime GeneradoEn,
    PerfilUsuario Perfil,
    DateTime CuentaCreadaEn,
    string? SucursalPreferida,
    string? NotasPreferencias,
    DateTime? ConsentimientoComunicacionesEn,
    DateTime? TerminosAceptadosEn,
    IReadOnlyList<FavoritoDto> Favoritos,
    IReadOnlyList<PreferenciaGrupoDto> Preferencias,
    IReadOnlyList<SesionResumenDto> Sesiones,
    IReadOnlyList<ActividadDto> Actividad,
    IReadOnlyList<DireccionDto> Direcciones,
    IReadOnlyList<PedidoResumenDto> Pedidos);
