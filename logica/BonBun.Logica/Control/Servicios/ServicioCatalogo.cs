using System.Security.Cryptography;

namespace BonBun.Control.Servicios;

/// <summary>
/// Gestión del catálogo: categorías, productos con variantes, grupos de
/// complementos, precios por sucursal, disponibilidad e imágenes.
///
/// Reglas:
///  * Los precios de lista rigen en todas las sucursales que no tengan uno
///    propio: cambiarlos (o crear algo con precio) exige "precios.gestionar"
///    y "sucursales.todas".
///  * Los precios propios y la disponibilidad de una sucursal solo los toca
///    quien la tiene asignada (o tiene "sucursales.todas").
///  * Nada se borra: se desactiva.
/// </summary>
public sealed class ServicioCatalogo
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloCatalogo catalogo;
    private readonly modeloSucursales sucursales;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioCatalogo(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloCatalogo catalogo,
        modeloSucursales sucursales,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.catalogo = catalogo;
        this.sucursales = sucursales;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoVariantes = 10;
    public const int MaximoGruposPorProducto = 10;
    public const int MaximoComplementosPorGrupo = 30;
    public const int MaximoPreciosPorPeticion = 1000;

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private bool PuedeFijarPreciosDeLista => actor.Tiene(Permisos.PreciosGestionar) && actor.Tiene(Permisos.SucursalesTodas);

    private const string MensajePreciosDeLista =
        "Los precios de lista valen para todas las sucursales: para fijarlos necesitás los permisos " +
        "\"Gestionar precios\" y \"Acceso a todas las sucursales\". Podés cambiar el precio de tu sucursal desde \"Precios de la sucursal\".";

    // =================================================================
    // Sucursal de trabajo
    // =================================================================

    public bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    /// <summary>La sucursal pedida (si el actor la puede ver) o, si no se indica, su sucursal principal.</summary>
    public async Task<Resultado<Sucursal>> resolverSucursal(long? sucursalId)
    {
        if (sucursalId is { } id)
        {
            var sucursal = await sucursales.obtenerPorId(id);
            if (sucursal is null || !VeSucursal(id))
                return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
            return sucursal;
        }
        var visibles = await sucursales.listar(actor.Tiene(Permisos.SucursalesTodas) ? null : actor.SucursalIds);
        var elegida = actor.SucursalIds.Select(i => visibles.FirstOrDefault(v => v.Id == i)).FirstOrDefault(v => v is { Activa: true })
                      ?? visibles.FirstOrDefault(v => v.Activa) ?? visibles.FirstOrDefault();
        return elegida is null ? Error.NoEncontrado("No tenés ninguna sucursal asignada.") : elegida;
    }

    // =================================================================
    // Categorías
    // =================================================================

    public async Task<IReadOnlyList<CategoriaDto>> listarCategorias()
    {
        var productos = await catalogo.listarProductos();
        var conteo = productos.Where(p => p.Activo).GroupBy(p => p.CategoriaId).ToDictionary(g => g.Key, g => g.Count());
        return (await catalogo.listarCategorias())
            .OrderBy(c => c.Orden).ThenBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new CategoriaDto(c.Id, c.Nombre, c.Descripcion, c.UsaTamanos, c.Orden, c.Activa, conteo.GetValueOrDefault(c.Id)))
            .ToList();
    }

    public async Task<Resultado<CategoriaDto>> crearCategoria(PeticionCategoria peticion)
    {
        var errores = ValidarCategoria(peticion);
        if (errores.HayErrores) return Error.Validacion(errores);

        var categoria = new Categoria
        {
            Nombre = Limpiar(peticion.Nombre)!,
            Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion),
            UsaTamanos = peticion.UsaTamanos ?? false,
            Orden = peticion.Orden ?? await siguienteOrdenCategoria(),
            Activa = peticion.Activa ?? true,
        };
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            categoria.Id = await catalogo.insertarCategoria(categoria, Ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe una categoría con ese nombre.");
        }
        await auditor.registrar(AccionesAuditoria.CategoriaCreada, ResultadosAuditoria.Exito, "categoria", categoria.Id,
            detalle: new { categoria.Nombre });
        await tx.confirmar();
        return (await listarCategorias()).First(c => c.Id == categoria.Id);
    }

    public async Task<Resultado<CategoriaDto>> actualizarCategoria(long id, PeticionCategoria peticion)
    {
        var errores = ValidarCategoria(peticion);
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var categoria = await catalogo.obtenerCategoria(id, bloquearFila: true);
        if (categoria is null) return Error.NoEncontrado("No existe la categoría.");
        var antes = new { categoria.Nombre, categoria.Activa, categoria.UsaTamanos };
        var usaTamanos = peticion.UsaTamanos ?? categoria.UsaTamanos;
        if (categoria.UsaTamanos && !usaTamanos)
        {
            // No se puede pasar a "un solo precio" si hay productos con varios tamaños activos.
            var conVarios = await productosConVariosTamanos(id);
            if (conVarios.Count > 0)
                return Error.Conflicto("Estos productos tienen varios tamaños: " + string.Join(", ", conVarios.Take(5)) +
                                       (conVarios.Count > 5 ? "…" : "") + ". Dejales un solo tamaño o pasalos a otra categoría antes.");
        }
        categoria.UsaTamanos = usaTamanos;
        categoria.Nombre = Limpiar(peticion.Nombre)!;
        categoria.Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion);
        categoria.Orden = peticion.Orden ?? categoria.Orden;
        categoria.Activa = peticion.Activa ?? categoria.Activa;
        try
        {
            await catalogo.actualizarCategoria(categoria, Ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe una categoría con ese nombre.");
        }
        await auditor.registrar(AccionesAuditoria.CategoriaActualizada, ResultadosAuditoria.Exito, "categoria", categoria.Id,
            detalle: new { antes, despues = new { categoria.Nombre, categoria.Activa, categoria.UsaTamanos } });
        await tx.confirmar();
        return (await listarCategorias()).First(c => c.Id == categoria.Id);
    }

    private static ErroresValidacion ValidarCategoria(PeticionCategoria p) => new ErroresValidacion()
        .AgregarSi(!ReglasCatalogo.TextoValido(p.Nombre, 60), "nombre", "Ingresá un nombre (hasta 60 caracteres).")
        .AgregarSi(!ReglasCatalogo.OpcionalValido(p.Descripcion, 255), "descripcion", "La descripción no puede superar los 255 caracteres.")
        .AgregarSi(p.Orden is { } o && !ReglasCatalogo.OrdenValido(o), "orden", "El orden debe ser un número entre 0 y 100000.");

    private async Task<List<string>> productosConVariosTamanos(long categoriaId)
    {
        var activos = (await catalogo.listarVariantes()).Where(v => v.Activa).GroupBy(v => v.ProductoId)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return (await catalogo.listarProductos()).Where(p => p.CategoriaId == categoriaId && activos.Contains(p.Id))
            .Select(p => p.Nombre).OrderBy(n => n).ToList();
    }

    private async Task<int> siguienteOrdenCategoria()
    {
        var categorias = await catalogo.listarCategorias();
        return categorias.Count == 0 ? 10 : categorias.Max(c => c.Orden) + 10;
    }

    // =================================================================
    // Productos
    // =================================================================

    public async Task<Resultado<IReadOnlyList<ProductoDto>>> listarProductos(long? sucursalId)
    {
        var sucursal = await resolverSucursal(sucursalId);
        if (!sucursal.Exito) return sucursal.Error!;
        return Resultado<IReadOnlyList<ProductoDto>>.Ok(await armarProductos(sucursal.Valor!.Id));
    }

    public async Task<Resultado<ProductoDto>> crearProducto(PeticionProducto peticion)
    {
        var (errores, variantes, grupoIds) = await validarProducto(peticion, null, []);
        if (errores.HayErrores) return Error.Validacion(errores);
        if (!PuedeFijarPreciosDeLista) return Error.Prohibido(MensajePreciosDeLista);

        var ahora = Ahora;
        var producto = new Producto
        {
            CategoriaId = peticion.CategoriaId!.Value,
            Nombre = Limpiar(peticion.Nombre)!,
            Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion),
            Sector = peticion.Sector!.Trim().ToUpperInvariant(),
            Orden = peticion.Orden ?? await siguienteOrdenProducto(peticion.CategoriaId.Value),
            Activo = peticion.Activo ?? true,
        };

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            producto.Id = await catalogo.insertarProducto(producto, ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe un producto con ese nombre.");
        }
        foreach (var v in variantes)
        {
            v.ProductoId = producto.Id;
            await catalogo.insertarVariante(v, ahora);
        }
        await catalogo.reemplazarGruposProducto(producto.Id, grupoIds);
        await auditor.registrar(AccionesAuditoria.ProductoCreado, ResultadosAuditoria.Exito, "producto", producto.Id,
            detalle: new { producto.Nombre, variantes = variantes.Select(v => new { v.Nombre, v.PrecioLista }) });
        await tx.confirmar();
        return await obtenerDto(producto.Id);
    }

    public async Task<Resultado<ProductoDto>> actualizarProducto(long id, PeticionProducto peticion)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var producto = await catalogo.obtenerProducto(id, bloquearFila: true);
        if (producto is null) return Error.NoEncontrado("No existe el producto.");
        var actuales = await catalogo.listarVariantes(id);

        var (errores, variantes, grupoIds) = await validarProducto(peticion, id, actuales);
        if (errores.HayErrores) return Error.Validacion(errores);

        // ¿Cambia algún precio de lista? (variantes nuevas o con otro precio)
        var cambiosPrecio = variantes
            .Where(v => v.Id == 0 || actuales.First(a => a.Id == v.Id).PrecioLista != v.PrecioLista)
            .Select(v => new { v.Nombre, antes = actuales.FirstOrDefault(a => a.Id == v.Id)?.PrecioLista, despues = v.PrecioLista })
            .ToList();
        if (cambiosPrecio.Count > 0 && !PuedeFijarPreciosDeLista)
            return Error.Prohibido(MensajePreciosDeLista);

        var ahora = Ahora;
        var antes = new { producto.Nombre, producto.CategoriaId, producto.Activo, producto.Sector };
        producto.CategoriaId = peticion.CategoriaId!.Value;
        producto.Nombre = Limpiar(peticion.Nombre)!;
        producto.Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion);
        producto.Sector = peticion.Sector!.Trim().ToUpperInvariant();
        producto.Orden = peticion.Orden ?? producto.Orden;
        producto.Activo = peticion.Activo ?? producto.Activo;
        try
        {
            await catalogo.actualizarProducto(producto, ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe un producto con ese nombre.");
        }

        var usadas = new HashSet<long>();
        try
        {
            foreach (var v in variantes)
            {
                v.ProductoId = id;
                if (v.Id == 0) v.Id = await catalogo.insertarVariante(v, ahora);
                else await catalogo.actualizarVariante(v, ahora);
                usadas.Add(v.Id);
            }
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Dos tamaños quedarían con el mismo nombre (uno puede estar desactivado). Usá otro nombre.");
        }
        // Las que no vinieron se desactivan (tienen historia: pedidos futuros las referencian).
        foreach (var vieja in actuales.Where(a => !usadas.Contains(a.Id) && a.Activa))
        {
            vieja.Activa = false;
            await catalogo.actualizarVariante(vieja, ahora);
        }
        await catalogo.reemplazarGruposProducto(id, grupoIds);

        await auditor.registrar(AccionesAuditoria.ProductoActualizado, ResultadosAuditoria.Exito, "producto", id,
            detalle: new { antes, despues = new { producto.Nombre, producto.CategoriaId, producto.Activo, producto.Sector }, precios = cambiosPrecio });
        await tx.confirmar();
        return await obtenerDto(id);
    }

    /// <summary>
    /// Valida la petición y devuelve las variantes a guardar (Id 0 = nueva) y los grupos.
    /// Una variante nueva con el nombre de una vieja desactivada la reactiva (no se duplica).
    /// </summary>
    private async Task<(ErroresValidacion Errores, List<VarianteProducto> Variantes, List<long> GrupoIds)> validarProducto(
        PeticionProducto p, long? productoId, IReadOnlyList<VarianteProducto> actuales)
    {
        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasCatalogo.TextoValido(p.Nombre, 80), "nombre", "Ingresá un nombre (hasta 80 caracteres).")
            .AgregarSi(!ReglasCatalogo.OpcionalValido(p.Descripcion, 500), "descripcion", "La descripción no puede superar los 500 caracteres.")
            .AgregarSi(!Sectores.EsValido(p.Sector?.Trim().ToUpperInvariant()), "sector", "Elegí dónde se prepara: barra, cocina o mostrador.")
            .AgregarSi(p.Orden is { } o && !ReglasCatalogo.OrdenValido(o), "orden", "El orden debe ser un número entre 0 y 100000.");

        var categoria = p.CategoriaId is { } categoriaId ? await catalogo.obtenerCategoria(categoriaId) : null;
        if (categoria is null)
            errores.Agregar("categoriaId", "Elegí una categoría.");

        var variantes = new List<VarianteProducto>();
        var pedidas = p.Variantes ?? [];
        if (pedidas.Count == 0)
            errores.Agregar("variantes", "El producto necesita al menos un tamaño o presentación con precio (por ejemplo \"Único\").");
        else if (pedidas.Count > MaximoVariantes)
            errores.Agregar("variantes", $"Puede tener hasta {MaximoVariantes} tamaños o presentaciones.");
        else
        {
            var nombres = new HashSet<string>(StringComparer.Ordinal);
            var orden = 0;
            foreach (var v in pedidas)
            {
                orden += 10;
                if (!ReglasCatalogo.TextoValido(v.Nombre, 40))
                {
                    errores.Agregar("variantes", "Cada tamaño necesita un nombre (hasta 40 caracteres).");
                    continue;
                }
                var nombre = Limpiar(v.Nombre)!;
                if (!nombres.Add(ReglasCatalogo.ClaveNombre(nombre)))
                    errores.Agregar("variantes", $"El tamaño \"{nombre}\" está repetido.");
                if (!ReglasPrecio.Valido(v.PrecioLista, permiteCero: false))
                    errores.Agregar("variantes", $"El precio de \"{nombre}\" debe ser mayor a 0, con hasta dos decimales.");

                long idVariante = 0;
                if (v.Id is { } idPedido)
                {
                    if (actuales.All(a => a.Id != idPedido))
                    {
                        errores.Agregar("variantes", $"El tamaño \"{nombre}\" no pertenece a este producto.");
                        continue;
                    }
                    idVariante = idPedido;
                }
                else
                {
                    // ¿Ya existía con ese nombre (desactivada)? Se reutiliza para no chocar con el índice único.
                    var previa = actuales.FirstOrDefault(a => ReglasCatalogo.ClaveNombre(a.Nombre) == ReglasCatalogo.ClaveNombre(nombre)
                                                              && pedidas.All(x => x.Id != a.Id));
                    if (previa is not null) idVariante = previa.Id;
                }
                variantes.Add(new VarianteProducto
                {
                    Id = idVariante,
                    Nombre = nombre,
                    PrecioLista = v.PrecioLista ?? 0,
                    Orden = orden,
                    Activa = v.Activa ?? true,
                });
            }
            if (variantes.Count > 0 && variantes.All(v => !v.Activa))
                errores.Agregar("variantes", "Al menos un tamaño tiene que estar activo.");
            else if (categoria is { UsaTamanos: false } && variantes.Count(v => v.Activa) > 1)
                errores.Agregar("variantes", $"Los productos de \"{categoria.Nombre}\" tienen un solo precio: esa categoría no usa tamaños.");
        }

        var grupoIds = (p.GrupoIds ?? []).Distinct().ToList();
        if (grupoIds.Count > MaximoGruposPorProducto)
            errores.Agregar("grupoIds", $"Puede tener hasta {MaximoGruposPorProducto} grupos de complementos.");
        else if (grupoIds.Count > 0)
        {
            var existentes = (await catalogo.listarGrupos()).Select(g => g.Id).ToHashSet();
            if (grupoIds.Any(g => !existentes.Contains(g)))
                errores.Agregar("grupoIds", "Alguno de los grupos de complementos no existe.");
        }
        return (errores, variantes, grupoIds);
    }

    private async Task<int> siguienteOrdenProducto(long categoriaId)
    {
        var productos = (await catalogo.listarProductos()).Where(p => p.CategoriaId == categoriaId).ToList();
        return productos.Count == 0 ? 10 : productos.Max(p => p.Orden) + 10;
    }

    private async Task<ProductoDto> obtenerDto(long productoId)
    {
        var sucursal = await resolverSucursal(null);
        var lista = await armarProductos(sucursal.Valor?.Id ?? 0);
        return lista.First(p => p.Id == productoId);
    }

    private async Task<IReadOnlyList<ProductoDto>> armarProductos(long sucursalId)
    {
        var categorias = (await catalogo.listarCategorias()).ToDictionary(c => c.Id);
        var productos = await catalogo.listarProductos();
        var variantes = (await catalogo.listarVariantes()).ToLookup(v => v.ProductoId);
        var grupos = (await catalogo.listarProductoGrupos()).ToLookup(g => g.ProductoId);
        var precios = sucursalId > 0 ? await catalogo.preciosVariantes(sucursalId) : new Dictionary<long, decimal>();
        var disponibilidad = sucursalId > 0 ? await catalogo.disponibilidad(sucursalId) : new Dictionary<long, EstadoDisponibilidad>();
        var imagenes = await catalogo.codigosImagen();

        return productos
            .OrderBy(p => categorias[p.CategoriaId].Orden).ThenBy(p => p.CategoriaId)
            .ThenBy(p => p.Orden).ThenBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(p =>
            {
                var estado = disponibilidad.GetValueOrDefault(p.Id);
                return new ProductoDto(
                    p.Id, p.CategoriaId, categorias[p.CategoriaId].Nombre, p.Nombre, p.Descripcion, p.Sector,
                    p.ImagenId is { } img ? imagenes.GetValueOrDefault(img) : null,
                    p.Orden, p.Activo,
                    variantes[p.Id].OrderBy(v => v.Orden).ThenBy(v => v.Id)
                        .Select(v => new VarianteDto(v.Id, v.Nombre, v.PrecioLista,
                            precios.TryGetValue(v.Id, out var propio) ? propio : null, v.Orden, v.Activa))
                        .ToList(),
                    grupos[p.Id].OrderBy(g => g.Orden).Select(g => g.GrupoId).ToList(),
                    estado?.Disponible ?? true,
                    estado is { Disponible: false } ? estado.Motivo : null);
            })
            .ToList();
    }

    // =================================================================
    // Grupos de complementos
    // =================================================================

    public async Task<Resultado<IReadOnlyList<GrupoComplementoDto>>> listarGrupos(long? sucursalId)
    {
        var sucursal = await resolverSucursal(sucursalId);
        if (!sucursal.Exito) return sucursal.Error!;
        return Resultado<IReadOnlyList<GrupoComplementoDto>>.Ok(await armarGrupos(sucursal.Valor!.Id));
    }

    public async Task<Resultado<GrupoComplementoDto>> crearGrupo(PeticionGrupoComplemento peticion)
    {
        var (errores, complementos) = ValidarGrupo(peticion, []);
        if (errores.HayErrores) return Error.Validacion(errores);
        if (!PuedeFijarPreciosDeLista) return Error.Prohibido(MensajePreciosDeLista);

        var ahora = Ahora;
        var grupos = await catalogo.listarGrupos();
        var grupo = new GrupoComplemento
        {
            Nombre = Limpiar(peticion.Nombre)!,
            Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion),
            Minimo = peticion.Minimo ?? 0,
            Maximo = peticion.Maximo ?? 1,
            Orden = peticion.Orden ?? (grupos.Count == 0 ? 10 : grupos.Max(g => g.Orden) + 10),
            Activo = peticion.Activo ?? true,
        };
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            grupo.Id = await catalogo.insertarGrupo(grupo, ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe un grupo de complementos con ese nombre.");
        }
        foreach (var c in complementos)
        {
            c.GrupoId = grupo.Id;
            await catalogo.insertarComplemento(c, ahora);
        }
        await auditor.registrar(AccionesAuditoria.GrupoComplementoCreado, ResultadosAuditoria.Exito, "grupo_complemento", grupo.Id,
            detalle: new { grupo.Nombre, complementos = complementos.Select(c => new { c.Nombre, c.PrecioLista }) });
        await tx.confirmar();
        return (await armarGrupos((await resolverSucursal(null)).Valor?.Id ?? 0)).First(g => g.Id == grupo.Id);
    }

    public async Task<Resultado<GrupoComplementoDto>> actualizarGrupo(long id, PeticionGrupoComplemento peticion)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var grupo = await catalogo.obtenerGrupo(id, bloquearFila: true);
        if (grupo is null) return Error.NoEncontrado("No existe el grupo de complementos.");
        var actuales = await catalogo.listarComplementos(id);

        var (errores, complementos) = ValidarGrupo(peticion, actuales);
        if (errores.HayErrores) return Error.Validacion(errores);

        var cambiosPrecio = complementos
            .Where(c => c.Id == 0 || actuales.First(a => a.Id == c.Id).PrecioLista != c.PrecioLista)
            .Select(c => new { c.Nombre, antes = actuales.FirstOrDefault(a => a.Id == c.Id)?.PrecioLista, despues = c.PrecioLista })
            .ToList();
        if (cambiosPrecio.Count > 0 && !PuedeFijarPreciosDeLista)
            return Error.Prohibido(MensajePreciosDeLista);

        var ahora = Ahora;
        var antes = new { grupo.Nombre, grupo.Minimo, grupo.Maximo, grupo.Activo };
        grupo.Nombre = Limpiar(peticion.Nombre)!;
        grupo.Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion);
        grupo.Minimo = peticion.Minimo ?? grupo.Minimo;
        grupo.Maximo = peticion.Maximo ?? grupo.Maximo;
        grupo.Orden = peticion.Orden ?? grupo.Orden;
        grupo.Activo = peticion.Activo ?? grupo.Activo;
        try
        {
            await catalogo.actualizarGrupo(grupo, ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe un grupo de complementos con ese nombre.");
        }

        var usados = new HashSet<long>();
        try
        {
            foreach (var c in complementos)
            {
                c.GrupoId = id;
                if (c.Id == 0) c.Id = await catalogo.insertarComplemento(c, ahora);
                else await catalogo.actualizarComplemento(c, ahora);
                usados.Add(c.Id);
            }
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Dos opciones quedarían con el mismo nombre (una puede estar desactivada). Usá otro nombre.");
        }
        foreach (var viejo in actuales.Where(a => !usados.Contains(a.Id) && a.Activo))
        {
            viejo.Activo = false;
            await catalogo.actualizarComplemento(viejo, ahora);
        }
        await auditor.registrar(AccionesAuditoria.GrupoComplementoActualizado, ResultadosAuditoria.Exito, "grupo_complemento", id,
            detalle: new { antes, despues = new { grupo.Nombre, grupo.Minimo, grupo.Maximo, grupo.Activo }, precios = cambiosPrecio });
        await tx.confirmar();
        return (await armarGrupos((await resolverSucursal(null)).Valor?.Id ?? 0)).First(g => g.Id == id);
    }

    private static (ErroresValidacion Errores, List<Complemento> Complementos) ValidarGrupo(
        PeticionGrupoComplemento p, IReadOnlyList<Complemento> actuales)
    {
        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasCatalogo.TextoValido(p.Nombre, 60), "nombre", "Ingresá un nombre (hasta 60 caracteres).")
            .AgregarSi(!ReglasCatalogo.OpcionalValido(p.Descripcion, 255), "descripcion", "La descripción no puede superar los 255 caracteres.")
            .AgregarSi(p.Orden is { } o && !ReglasCatalogo.OrdenValido(o), "orden", "El orden debe ser un número entre 0 y 100000.");
        var minimo = p.Minimo ?? 0;
        var maximo = p.Maximo ?? 1;
        errores.AgregarSi(minimo is < 0 or > 20, "minimo", "El mínimo debe estar entre 0 y 20.")
            .AgregarSi(maximo is < 1 or > 20, "maximo", "El máximo debe estar entre 1 y 20.")
            .AgregarSi(maximo < minimo, "maximo", "El máximo no puede ser menor que el mínimo.");

        var complementos = new List<Complemento>();
        var pedidos = p.Complementos ?? [];
        if (pedidos.Count == 0)
            errores.Agregar("complementos", "Agregá al menos una opción.");
        else if (pedidos.Count > MaximoComplementosPorGrupo)
            errores.Agregar("complementos", $"Un grupo puede tener hasta {MaximoComplementosPorGrupo} opciones.");
        else
        {
            var nombres = new HashSet<string>(StringComparer.Ordinal);
            var orden = 0;
            foreach (var c in pedidos)
            {
                orden += 10;
                if (!ReglasCatalogo.TextoValido(c.Nombre, 60))
                {
                    errores.Agregar("complementos", "Cada opción necesita un nombre (hasta 60 caracteres).");
                    continue;
                }
                var nombre = Limpiar(c.Nombre)!;
                if (!nombres.Add(ReglasCatalogo.ClaveNombre(nombre)))
                    errores.Agregar("complementos", $"La opción \"{nombre}\" está repetida.");
                if (!ReglasPrecio.Valido(c.PrecioLista, permiteCero: true))
                    errores.Agregar("complementos", $"El precio de \"{nombre}\" debe ser 0 o más, con hasta dos decimales.");

                long idComplemento = 0;
                if (c.Id is { } idPedido)
                {
                    if (actuales.All(a => a.Id != idPedido))
                    {
                        errores.Agregar("complementos", $"La opción \"{nombre}\" no pertenece a este grupo.");
                        continue;
                    }
                    idComplemento = idPedido;
                }
                else
                {
                    var previo = actuales.FirstOrDefault(a => ReglasCatalogo.ClaveNombre(a.Nombre) == ReglasCatalogo.ClaveNombre(nombre)
                                                              && pedidos.All(x => x.Id != a.Id));
                    if (previo is not null) idComplemento = previo.Id;
                }
                complementos.Add(new Complemento
                {
                    Id = idComplemento,
                    Nombre = nombre,
                    PrecioLista = c.PrecioLista ?? 0,
                    Orden = orden,
                    Activo = c.Activo ?? true,
                });
            }
            var activos = complementos.Count(c => c.Activo);
            errores.AgregarSi(complementos.Count > 0 && activos < Math.Max(1, minimo), "complementos",
                minimo > 1 ? $"Con un mínimo de {minimo}, el grupo necesita al menos {minimo} opciones activas." : "Al menos una opción tiene que estar activa.");
        }
        return (errores, complementos);
    }

    private async Task<IReadOnlyList<GrupoComplementoDto>> armarGrupos(long sucursalId)
    {
        var grupos = await catalogo.listarGrupos();
        var complementos = (await catalogo.listarComplementos()).ToLookup(c => c.GrupoId);
        var usos = (await catalogo.listarProductoGrupos()).GroupBy(g => g.GrupoId).ToDictionary(g => g.Key, g => g.Count());
        var precios = sucursalId > 0 ? await catalogo.preciosComplementos(sucursalId) : new Dictionary<long, decimal>();
        return grupos.OrderBy(g => g.Orden).ThenBy(g => g.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new GrupoComplementoDto(g.Id, g.Nombre, g.Descripcion, g.Minimo, g.Maximo, g.Orden, g.Activo,
                usos.GetValueOrDefault(g.Id),
                complementos[g.Id].OrderBy(c => c.Orden).ThenBy(c => c.Id)
                    .Select(c => new ComplementoDto(c.Id, c.Nombre, c.PrecioLista,
                        precios.TryGetValue(c.Id, out var propio) ? propio : null, c.Orden, c.Activo))
                    .ToList()))
            .ToList();
    }

    // =================================================================
    // Precios propios de una sucursal
    // =================================================================

    public async Task<Resultado> fijarPreciosSucursal(long sucursalId, PeticionPreciosSucursal peticion)
    {
        var sucursal = await sucursales.obtenerPorId(sucursalId);
        if (sucursal is null || !VeSucursal(sucursalId))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");

        var variantes = (peticion.Variantes ?? []).ToList();
        var complementos = (peticion.Complementos ?? []).ToList();
        if (variantes.Count + complementos.Count == 0)
            return Error.Validacion("No hay precios para guardar.");
        if (variantes.Count + complementos.Count > MaximoPreciosPorPeticion)
            return Error.Validacion($"Se pueden guardar hasta {MaximoPreciosPorPeticion} precios por vez.");

        var errores = new ErroresValidacion();
        var todasVariantes = (await catalogo.listarVariantes()).ToDictionary(v => v.Id);
        var todosComplementos = (await catalogo.listarComplementos()).ToDictionary(c => c.Id);
        if (variantes.GroupBy(v => v.VarianteId).Any(g => g.Count() > 1) || complementos.GroupBy(c => c.ComplementoId).Any(g => g.Count() > 1))
            errores.Agregar("precios", "Hay precios repetidos en la petición.");
        foreach (var v in variantes)
        {
            if (!todasVariantes.TryGetValue(v.VarianteId, out var variante))
                errores.Agregar("variantes", $"No existe el tamaño {v.VarianteId}.");
            else if (v.Precio is not null && !ReglasPrecio.Valido(v.Precio, permiteCero: false))
                errores.Agregar("variantes", $"El precio de \"{variante.Nombre}\" debe ser mayor a 0, con hasta dos decimales.");
        }
        foreach (var c in complementos)
        {
            if (!todosComplementos.TryGetValue(c.ComplementoId, out var complemento))
                errores.Agregar("complementos", $"No existe la opción {c.ComplementoId}.");
            else if (c.Precio is not null && !ReglasPrecio.Valido(c.Precio, permiteCero: true))
                errores.Agregar("complementos", $"El precio de \"{complemento.Nombre}\" debe ser 0 o más, con hasta dos decimales.");
        }
        if (errores.HayErrores) return Error.Validacion(errores);

        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var preciosVariantes = await catalogo.preciosVariantes(sucursalId);
        var preciosComplementos = await catalogo.preciosComplementos(sucursalId);
        var cambios = new List<object>();
        foreach (var v in variantes)
        {
            var anterior = preciosVariantes.TryGetValue(v.VarianteId, out var p) ? p : (decimal?)null;
            if (anterior == v.Precio) continue;
            await catalogo.fijarPrecioVariante(sucursalId, v.VarianteId, v.Precio, actor.UsuarioId, ahora);
            cambios.Add(new { varianteId = v.VarianteId, antes = anterior, despues = v.Precio });
        }
        foreach (var c in complementos)
        {
            var anterior = preciosComplementos.TryGetValue(c.ComplementoId, out var p) ? p : (decimal?)null;
            if (anterior == c.Precio) continue;
            await catalogo.fijarPrecioComplemento(sucursalId, c.ComplementoId, c.Precio, actor.UsuarioId, ahora);
            cambios.Add(new { complementoId = c.ComplementoId, antes = anterior, despues = c.Precio });
        }
        if (cambios.Count > 0)
            await auditor.registrar(AccionesAuditoria.PreciosSucursal, ResultadosAuditoria.Exito, "sucursal", sucursalId,
                detalle: new { cambios }, sucursalId: sucursalId);
        await tx.confirmar();
        return Resultado.Ok();
    }

    // =================================================================
    // Disponibilidad ("agotado hoy")
    // =================================================================

    public async Task<Resultado> cambiarDisponibilidad(long sucursalId, long productoId, PeticionDisponibilidad peticion)
    {
        var sucursal = await sucursales.obtenerPorId(sucursalId);
        if (sucursal is null || !VeSucursal(sucursalId))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        if (!ReglasCatalogo.OpcionalValido(peticion.Motivo, 120))
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "El motivo no puede superar los 120 caracteres."));
        var producto = await catalogo.obtenerProducto(productoId);
        if (producto is null) return Error.NoEncontrado("No existe el producto.");

        var motivo = peticion.Disponible ? null : ReglasDatos.LimpiarOpcional(peticion.Motivo);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await catalogo.fijarDisponibilidad(sucursalId, productoId, peticion.Disponible, motivo, actor.UsuarioId, Ahora);
        await auditor.registrar(AccionesAuditoria.Disponibilidad, ResultadosAuditoria.Exito, "producto", productoId,
            motivo, new { producto.Nombre, peticion.Disponible }, sucursalId: sucursalId);
        await tx.confirmar();
        return Resultado.Ok();
    }

    // =================================================================
    // Imágenes
    // =================================================================

    public async Task<Resultado<ImagenSubida>> subirImagen(long productoId, byte[] datos)
    {
        var (info, error) = ValidadorImagen.Validar(datos);
        if (info is null)
            return Error.Validacion(new ErroresValidacion().Agregar("archivo", error!));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var producto = await catalogo.obtenerProducto(productoId, bloquearFila: true);
        if (producto is null) return Error.NoEncontrado("No existe el producto.");

        var imagen = new Imagen
        {
            Codigo = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
            TipoMime = info.TipoMime,
            Ancho = info.Ancho,
            Alto = info.Alto,
            TamanoBytes = datos.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(datos)).ToLowerInvariant(),
            Contenido = datos,
            CreadoEn = Ahora,
            CreadoPorId = actor.UsuarioId,
        };
        imagen.Id = await catalogo.insertarImagen(imagen);
        await catalogo.actualizarImagenProducto(productoId, imagen.Id, Ahora);
        if (producto.ImagenId is { } anterior)
            await catalogo.borrarImagen(anterior);
        await auditor.registrar(AccionesAuditoria.ProductoImagen, ResultadosAuditoria.Exito, "producto", productoId,
            detalle: new { accion = "subir", imagen.TipoMime, imagen.Ancho, imagen.Alto, imagen.TamanoBytes, imagen.Sha256 });
        await tx.confirmar();
        return new ImagenSubida(imagen.Codigo, imagen.TipoMime, imagen.Ancho, imagen.Alto, imagen.TamanoBytes);
    }

    public async Task<Resultado> quitarImagen(long productoId)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var producto = await catalogo.obtenerProducto(productoId, bloquearFila: true);
        if (producto is null) return Error.NoEncontrado("No existe el producto.");
        if (producto.ImagenId is not { } anterior) return Resultado.Ok();
        await catalogo.actualizarImagenProducto(productoId, null, Ahora);
        await catalogo.borrarImagen(anterior);
        await auditor.registrar(AccionesAuditoria.ProductoImagen, ResultadosAuditoria.Exito, "producto", productoId,
            detalle: new { accion = "quitar" });
        await tx.confirmar();
        return Resultado.Ok();
    }

    public async Task<Resultado<Imagen>> obtenerImagen(string codigo)
    {
        if (codigo.Length != 32 || !codigo.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            return Error.NoEncontrado("No existe la imagen.");
        var imagen = await catalogo.obtenerImagen(codigo);
        return imagen is null ? Error.NoEncontrado("No existe la imagen.") : imagen;
    }

    private static string? Limpiar(string? texto) =>
        texto is null ? null : string.Join(' ', texto.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
