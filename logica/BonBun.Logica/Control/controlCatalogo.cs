
namespace BonBun.Control;

/*
 * CONTROL CATALOGO
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre catálogo de productos, precios e imágenes,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlCatalogo : controlBase
{
    // Atributos de instancia
    private readonly ServicioCatalogo servicio;

    // Constructores
    public controlCatalogo()
    {
        servicio = fabrica.ServicioCatalogo;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<CategoriaDto>>> listarCategorias()
    {
        if (await exigir(Permisos.CatalogoGestionar, Permisos.PreciosGestionar) is { } error) return error;
        return await intentar(async () => Resultado<IReadOnlyList<CategoriaDto>>.Ok(await servicio.listarCategorias()));
    }

    public async Task<Resultado<CategoriaDto>> crearCategoria(PeticionCategoria peticion)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.crearCategoria(peticion));
    }

    public async Task<Resultado<CategoriaDto>> actualizarCategoria(long id, PeticionCategoria peticion)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarCategoria(id, peticion));
    }

    /// <summary>Todos los productos (activos e inactivos), con precios y disponibilidad de la sucursal indicada.</summary>
    public async Task<Resultado<IReadOnlyList<ProductoDto>>> listarProductos(long? sucursalId)
    {
        if (await exigir(Permisos.CatalogoGestionar, Permisos.PreciosGestionar) is { } error) return error;
        return await intentar(() => servicio.listarProductos(sucursalId));
    }

    public async Task<Resultado<ProductoDto>> crearProducto(PeticionProducto peticion)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.crearProducto(peticion));
    }

    public async Task<Resultado<ProductoDto>> actualizarProducto(long id, PeticionProducto peticion)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarProducto(id, peticion));
    }

    /// <summary>Sube la foto del producto (PNG, JPG o WebP, hasta 1,5 MB). Reemplaza la anterior.</summary>
    public async Task<Resultado<ImagenSubida>> subirImagen(long id, byte[]? archivo)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        if (archivo is null || archivo.Length == 0)
            return Error.Validacion(new ErroresValidacion().Agregar("archivo", "Elegí una imagen."));
        if (archivo.Length > ValidadorImagen.TamanoMaximoBytes)
            return Error.Validacion(new ErroresValidacion().Agregar("archivo", "La imagen pesa más de 1,5 MB."));
        return await intentar(() => servicio.subirImagen(id, archivo));
    }

    public async Task<Resultado> quitarImagen(long id)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.quitarImagen(id));
    }

    /// <summary>Imagen de un producto (bytes y tipo).</summary>
    public async Task<Resultado<Imagen>> obtenerImagen(string codigo)
    {
        if (await exigir(Permisos.CatalogoVer) is { } error) return error;
        return await intentar(() => servicio.obtenerImagen(codigo));
    }

    public async Task<Resultado<IReadOnlyList<GrupoComplementoDto>>> listarGrupos(long? sucursalId)
    {
        if (await exigir(Permisos.CatalogoGestionar, Permisos.PreciosGestionar) is { } error) return error;
        return await intentar(() => servicio.listarGrupos(sucursalId));
    }

    public async Task<Resultado<GrupoComplementoDto>> crearGrupo(PeticionGrupoComplemento peticion)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.crearGrupo(peticion));
    }

    public async Task<Resultado<GrupoComplementoDto>> actualizarGrupo(long id, PeticionGrupoComplemento peticion)
    {
        if (await exigir(Permisos.CatalogoGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarGrupo(id, peticion));
    }

    /// <summary>Precios propios de la sucursal. Precio null = vuelve al precio de lista.</summary>
    public async Task<Resultado> fijarPrecios(long sucursalId, PeticionPreciosSucursal peticion)
    {
        if (await exigir(Permisos.PreciosGestionar) is { } error) return error;
        return await intentar(() => servicio.fijarPreciosSucursal(sucursalId, peticion));
    }

    /// <summary>Marca un producto como agotado (o disponible otra vez) en la sucursal.</summary>
    public async Task<Resultado> cambiarDisponibilidad(long sucursalId, long productoId, PeticionDisponibilidad peticion)
    {
        if (await exigir(Permisos.CatalogoDisponibilidad) is { } error) return error;
        return await intentar(() => servicio.cambiarDisponibilidad(sucursalId, productoId, peticion));
    }
}
