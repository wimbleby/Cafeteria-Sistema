
namespace BonBun.Control.Servicios;

/// <summary>
/// La carta tal como la ve un cliente (o un mozo) en una sucursal: solo lo
/// activo, con el precio de esa sucursal. El precio de un pedido lo calcula
/// siempre el servidor (cotizar); la app nunca suma por su cuenta.
/// </summary>
public sealed class ServicioCarta
{
    // Atributos de instancia
    private readonly modeloCatalogo catalogo;
    private readonly modeloSucursales sucursales;
    private readonly modeloPerfiles perfiles;
    private readonly modeloCuentas cuenta;
    private readonly ContextoUsuario actor;

    // Constructores
    public ServicioCarta(
        modeloCatalogo catalogo,
        modeloSucursales sucursales,
        modeloPerfiles perfiles,
        modeloCuentas cuenta,
        ContextoUsuario actor)
    {
        this.catalogo = catalogo;
        this.sucursales = sucursales;
        this.perfiles = perfiles;
        this.cuenta = cuenta;
        this.actor = actor;
    }

    public async Task<IReadOnlyList<SucursalCartaDto>> listarSucursales() =>
        (await sucursales.listar(null)).Where(s => s.Activa)
            .Select(ADto).ToList();

    public async Task<Resultado<CartaDto>> obtener(long? sucursalId)
    {
        var cliente = actor.UsuarioId is { } uid ? await perfiles.obtenerCliente(uid) : null;
        var sucursal = await resolverSucursal(sucursalId, cliente);
        if (!sucursal.Exito) return sucursal.Error!;
        var s = sucursal.Valor!;

        var favoritos = cliente is null ? new HashSet<long>() : await cuenta.idsFavoritos(cliente.Id);
        var preferencias = cliente is null ? new Dictionary<long, long>() : await cuenta.listarPreferencias(cliente.Id);
        var datos = await cargar(s.Id);

        var categorias = new List<CategoriaCartaDto>();
        foreach (var categoria in datos.Categorias.Where(c => c.Activa).OrderBy(c => c.Orden).ThenBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase))
        {
            var productos = datos.Productos
                .Where(p => p.Activo && p.CategoriaId == categoria.Id)
                .OrderBy(p => p.Orden).ThenBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => ArmarProducto(p, datos, favoritos, preferencias))
                .Where(p => p is not null)
                .Select(p => p!)
                .ToList();
            if (productos.Count > 0)
                categorias.Add(new CategoriaCartaDto(categoria.Id, categoria.Nombre, categoria.Descripcion, productos));
        }
        return new CartaDto(ADto(s), categorias);
    }

    public async Task<Resultado<CotizacionDto>> cotizar(PeticionCotizacion peticion)
    {
        if (peticion.SucursalId is not { } sucursalId || peticion.ProductoId is not { } productoId || peticion.VarianteId is not { } varianteId)
            return Error.Validacion("Indicá la sucursal, el producto y el tamaño.");
        var sucursal = await sucursales.obtenerPorId(sucursalId);
        if (sucursal is not { Activa: true })
            return Error.NoEncontrado("No existe la sucursal.");

        var datos = await cargar(sucursalId);
        var producto = datos.Productos.FirstOrDefault(p => p.Id == productoId);
        if (producto is not { Activo: true } || datos.Categorias.FirstOrDefault(c => c.Id == producto.CategoriaId) is not { Activa: true })
            return Error.NoEncontrado("El producto no está en la carta.");
        var variante = datos.Variantes.FirstOrDefault(v => v.Id == varianteId && v.ProductoId == productoId && v.Activa);
        if (variante is null)
            return Error.Validacion(new ErroresValidacion().Agregar("varianteId", "Ese tamaño no existe para este producto."));

        var grupos = GruposActivos(producto.Id, datos)
            .Select(g => new ReglaGrupo(g.Id, g.Nombre, g.Minimo, g.Maximo)).ToList();
        var ids = peticion.ComplementoIds ?? [];
        var elegidas = new List<OpcionElegida>();
        foreach (var id in ids)
        {
            var c = datos.Complementos.FirstOrDefault(x => x.Id == id && x.Activo);
            if (c is null)
                return Error.Validacion(new ErroresValidacion().Agregar("complementoIds", "Alguna de las opciones elegidas ya no está disponible."));
            elegidas.Add(new OpcionElegida(c.Id, c.GrupoId, c.Nombre, Precio(c, datos)));
        }

        var (cotizacion, errores) = CalculadoraPrecios.Cotizar(producto.Nombre, variante.Nombre, Precio(variante, datos),
            grupos, elegidas, peticion.Cantidad ?? 1);
        if (cotizacion is null)
        {
            var e = new ErroresValidacion();
            foreach (var mensaje in errores)
                e.Agregar(mensaje.StartsWith("La cantidad", StringComparison.Ordinal) ? "cantidad" : "complementoIds", mensaje);
            return Error.Validacion(e);
        }
        var disponible = datos.Disponibilidad.GetValueOrDefault(producto.Id)?.Disponible ?? true;
        return new CotizacionDto(cotizacion.PrecioUnitario, cotizacion.Cantidad, cotizacion.Total, disponible,
            cotizacion.Lineas.Select(l => new LineaCotizacionDto(l.Concepto, l.Importe)).ToList());
    }

    // =================================================================

    public static SucursalCartaDto ADto(Sucursal s) => new(s.Id, s.Nombre, s.Direccion, s.Ciudad, s.RetiroActivo,
        s.DeliveryActivo && s.Latitud is not null, s.DeliveryRadioKm, s.DeliveryCosto, s.DeliveryGratisDesde);

    /// <summary>
    /// Sucursal pedida (si está activa); si no se indica: la preferida del
    /// cliente, la principal del empleado o la primera activa.
    /// </summary>
    private async Task<Resultado<Sucursal>> resolverSucursal(long? sucursalId, Cliente? cliente)
    {
        var activas = (await sucursales.listar(null)).Where(s => s.Activa).ToList();
        if (sucursalId is { } id)
        {
            var pedida = activas.FirstOrDefault(s => s.Id == id);
            return pedida is null ? Error.NoEncontrado("No existe la sucursal o está cerrada.") : pedida;
        }
        var elegida = activas.FirstOrDefault(s => s.Id == cliente?.SucursalPreferidaId)
                      ?? actor.SucursalIds.Select(i => activas.FirstOrDefault(s => s.Id == i)).FirstOrDefault(s => s is not null)
                      ?? activas.FirstOrDefault();
        return elegida is null ? Error.NoEncontrado("Todavía no hay sucursales abiertas.") : elegida;
    }

    private sealed record DatosCatalogo(
        IReadOnlyList<Categoria> Categorias,
        IReadOnlyList<Producto> Productos,
        IReadOnlyList<VarianteProducto> Variantes,
        IReadOnlyList<ProductoGrupo> ProductoGrupos,
        IReadOnlyList<GrupoComplemento> Grupos,
        IReadOnlyList<Complemento> Complementos,
        IReadOnlyDictionary<long, decimal> PreciosVariantes,
        IReadOnlyDictionary<long, decimal> PreciosComplementos,
        IReadOnlyDictionary<long, EstadoDisponibilidad> Disponibilidad,
        IReadOnlyDictionary<long, string> Imagenes);

    private async Task<DatosCatalogo> cargar(long sucursalId) => new(
        await catalogo.listarCategorias(),
        await catalogo.listarProductos(),
        await catalogo.listarVariantes(),
        await catalogo.listarProductoGrupos(),
        await catalogo.listarGrupos(),
        await catalogo.listarComplementos(),
        await catalogo.preciosVariantes(sucursalId),
        await catalogo.preciosComplementos(sucursalId),
        await catalogo.disponibilidad(sucursalId),
        await catalogo.codigosImagen());

    private static decimal Precio(VarianteProducto v, DatosCatalogo d) => d.PreciosVariantes.TryGetValue(v.Id, out var p) ? p : v.PrecioLista;

    private static decimal Precio(Complemento c, DatosCatalogo d) => d.PreciosComplementos.TryGetValue(c.Id, out var p) ? p : c.PrecioLista;

    /// <summary>Grupos activos del producto que tienen al menos una opción activa.</summary>
    private static IEnumerable<GrupoComplemento> GruposActivos(long productoId, DatosCatalogo d) =>
        d.ProductoGrupos.Where(pg => pg.ProductoId == productoId).OrderBy(pg => pg.Orden)
            .Select(pg => d.Grupos.FirstOrDefault(g => g.Id == pg.GrupoId))
            .Where(g => g is { Activo: true } && d.Complementos.Any(c => c.GrupoId == g.Id && c.Activo))
            .Select(g => g!);

    private static ProductoCartaDto? ArmarProducto(Producto p, DatosCatalogo d, IReadOnlySet<long> favoritos, IReadOnlyDictionary<long, long> preferencias)
    {
        var variantes = d.Variantes.Where(v => v.ProductoId == p.Id && v.Activa).OrderBy(v => v.Orden).ThenBy(v => v.Id)
            .Select(v => new VarianteCartaDto(v.Id, v.Nombre, Precio(v, d))).ToList();
        if (variantes.Count == 0) return null;

        var grupos = GruposActivos(p.Id, d).Select(g =>
        {
            var opciones = d.Complementos.Where(c => c.GrupoId == g.Id && c.Activo).OrderBy(c => c.Orden).ThenBy(c => c.Id)
                .Select(c => new OpcionCartaDto(c.Id, c.Nombre, Precio(c, d))).ToList();
            long? preferida = preferencias.TryGetValue(g.Id, out var pref) && opciones.Any(o => o.Id == pref) ? pref : null;
            return new GrupoCartaDto(g.Id, g.Nombre, g.Descripcion, g.Minimo, g.Maximo, preferida, opciones);
        }).ToList();

        var estado = d.Disponibilidad.GetValueOrDefault(p.Id);
        return new ProductoCartaDto(p.Id, p.Nombre, p.Descripcion,
            p.ImagenId is { } img ? d.Imagenes.GetValueOrDefault(img) : null,
            estado?.Disponible ?? true, estado is { Disponible: false } ? estado.Motivo : null,
            variantes.Min(v => v.Precio), favoritos.Contains(p.Id), variantes, grupos);
    }
}
