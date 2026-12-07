
namespace BonBun.Modelo;

public sealed class modeloCatalogo : modeloBase
{
    private static string Bloqueo(bool bloquear) => bloquear ? " FOR UPDATE" : "";

    // ------------------------------------------------------------- Categorías

    private const string ColumnasCategoria = "id, nombre, descripcion, usa_tamanos, orden, activa";

    public Task<IReadOnlyList<Categoria>> listarCategorias() =>
        consultar<Categoria>($"SELECT {ColumnasCategoria} FROM categoria ORDER BY orden, nombre");

    public Task<Categoria?> obtenerCategoria(long id, bool bloquearFila = false) =>
        consultarUno<Categoria>($"SELECT {ColumnasCategoria} FROM categoria WHERE id = @id{Bloqueo(bloquearFila)}", new { id });

    public Task<long> insertarCategoria(Categoria c, DateTime ahora) => insertar(
        """
        INSERT INTO categoria (nombre, descripcion, usa_tamanos, orden, activa, creado_en, actualizado_en)
        VALUES (@Nombre, @Descripcion, @UsaTamanos, @Orden, @Activa, @ahora, @ahora)
        """, new { c.Nombre, c.Descripcion, c.UsaTamanos, c.Orden, c.Activa, ahora });

    public Task actualizarCategoria(Categoria c, DateTime ahora) => ejecutar(
        """
        UPDATE categoria SET nombre = @Nombre, descripcion = @Descripcion, usa_tamanos = @UsaTamanos, orden = @Orden, activa = @Activa,
            actualizado_en = @ahora
        WHERE id = @Id
        """, new { c.Id, c.Nombre, c.Descripcion, c.UsaTamanos, c.Orden, c.Activa, ahora });

    // ------------------------------------------------------------- Productos

    private const string ColumnasProducto = "id, categoria_id, nombre, descripcion, sector, imagen_id, orden, activo";

    public Task<IReadOnlyList<Producto>> listarProductos() =>
        consultar<Producto>($"SELECT {ColumnasProducto} FROM producto ORDER BY categoria_id, orden, nombre");

    public Task<Producto?> obtenerProducto(long id, bool bloquearFila = false) =>
        consultarUno<Producto>($"SELECT {ColumnasProducto} FROM producto WHERE id = @id{Bloqueo(bloquearFila)}", new { id });

    public Task<long> insertarProducto(Producto p, DateTime ahora) => insertar(
        """
        INSERT INTO producto (categoria_id, nombre, descripcion, sector, imagen_id, orden, activo, creado_en, actualizado_en)
        VALUES (@CategoriaId, @Nombre, @Descripcion, @Sector, @ImagenId, @Orden, @Activo, @ahora, @ahora)
        """, new { p.CategoriaId, p.Nombre, p.Descripcion, p.Sector, p.ImagenId, p.Orden, p.Activo, ahora });

    public Task actualizarProducto(Producto p, DateTime ahora) => ejecutar(
        """
        UPDATE producto SET categoria_id = @CategoriaId, nombre = @Nombre, descripcion = @Descripcion, sector = @Sector,
            orden = @Orden, activo = @Activo, actualizado_en = @ahora
        WHERE id = @Id
        """, new { p.Id, p.CategoriaId, p.Nombre, p.Descripcion, p.Sector, p.Orden, p.Activo, ahora });

    public Task actualizarImagenProducto(long productoId, long? imagenId, DateTime ahora) => ejecutar(
        "UPDATE producto SET imagen_id = @imagenId, actualizado_en = @ahora WHERE id = @productoId",
        new { productoId, imagenId, ahora });

    private const string ColumnasVariante = "id, producto_id, nombre, precio_lista, orden, activa";

    public Task<IReadOnlyList<VarianteProducto>> listarVariantes(long? productoId = null) => productoId is { } id
        ? consultar<VarianteProducto>($"SELECT {ColumnasVariante} FROM producto_variante WHERE producto_id = @id ORDER BY orden, id", new { id })
        : consultar<VarianteProducto>($"SELECT {ColumnasVariante} FROM producto_variante ORDER BY producto_id, orden, id");

    public Task<long> insertarVariante(VarianteProducto v, DateTime ahora) => insertar(
        """
        INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
        VALUES (@ProductoId, @Nombre, @PrecioLista, @Orden, @Activa, @ahora, @ahora)
        """, new { v.ProductoId, v.Nombre, v.PrecioLista, v.Orden, v.Activa, ahora });

    public Task actualizarVariante(VarianteProducto v, DateTime ahora) => ejecutar(
        """
        UPDATE producto_variante SET nombre = @Nombre, precio_lista = @PrecioLista, orden = @Orden, activa = @Activa, actualizado_en = @ahora
        WHERE id = @Id AND producto_id = @ProductoId
        """, new { v.Id, v.ProductoId, v.Nombre, v.PrecioLista, v.Orden, v.Activa, ahora });

    public Task<IReadOnlyList<ProductoGrupo>> listarProductoGrupos() =>
        consultar<ProductoGrupo>("SELECT producto_id AS ProductoId, grupo_id AS GrupoId, orden AS Orden FROM producto_grupo_complemento ORDER BY producto_id, orden");

    public async Task reemplazarGruposProducto(long productoId, IReadOnlyList<long> grupoIds)
    {
        await ejecutar("DELETE FROM producto_grupo_complemento WHERE producto_id = @productoId", new { productoId });
        var orden = 0;
        foreach (var grupoId in grupoIds)
        {
            orden += 10;
            await ejecutar("INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden) VALUES (@productoId, @grupoId, @orden)",
                new { productoId, grupoId, orden });
        }
    }

    // ------------------------------------------------------------- Complementos

    private const string ColumnasGrupo = "id, nombre, descripcion, minimo, maximo, orden, activo";

    public Task<IReadOnlyList<GrupoComplemento>> listarGrupos() =>
        consultar<GrupoComplemento>($"SELECT {ColumnasGrupo} FROM grupo_complemento ORDER BY orden, nombre");

    public Task<GrupoComplemento?> obtenerGrupo(long id, bool bloquearFila = false) =>
        consultarUno<GrupoComplemento>($"SELECT {ColumnasGrupo} FROM grupo_complemento WHERE id = @id{Bloqueo(bloquearFila)}", new { id });

    public Task<long> insertarGrupo(GrupoComplemento g, DateTime ahora) => insertar(
        """
        INSERT INTO grupo_complemento (nombre, descripcion, minimo, maximo, orden, activo, creado_en, actualizado_en)
        VALUES (@Nombre, @Descripcion, @Minimo, @Maximo, @Orden, @Activo, @ahora, @ahora)
        """, new { g.Nombre, g.Descripcion, g.Minimo, g.Maximo, g.Orden, g.Activo, ahora });

    public Task actualizarGrupo(GrupoComplemento g, DateTime ahora) => ejecutar(
        """
        UPDATE grupo_complemento SET nombre = @Nombre, descripcion = @Descripcion, minimo = @Minimo, maximo = @Maximo,
            orden = @Orden, activo = @Activo, actualizado_en = @ahora
        WHERE id = @Id
        """, new { g.Id, g.Nombre, g.Descripcion, g.Minimo, g.Maximo, g.Orden, g.Activo, ahora });

    private const string ColumnasComplemento = "id, grupo_id, nombre, precio_lista, orden, activo";

    public Task<IReadOnlyList<Complemento>> listarComplementos(long? grupoId = null) => grupoId is { } id
        ? consultar<Complemento>($"SELECT {ColumnasComplemento} FROM complemento WHERE grupo_id = @id ORDER BY orden, id", new { id })
        : consultar<Complemento>($"SELECT {ColumnasComplemento} FROM complemento ORDER BY grupo_id, orden, id");

    public Task<long> insertarComplemento(Complemento c, DateTime ahora) => insertar(
        """
        INSERT INTO complemento (grupo_id, nombre, precio_lista, orden, activo, creado_en, actualizado_en)
        VALUES (@GrupoId, @Nombre, @PrecioLista, @Orden, @Activo, @ahora, @ahora)
        """, new { c.GrupoId, c.Nombre, c.PrecioLista, c.Orden, c.Activo, ahora });

    public Task actualizarComplemento(Complemento c, DateTime ahora) => ejecutar(
        """
        UPDATE complemento SET nombre = @Nombre, precio_lista = @PrecioLista, orden = @Orden, activo = @Activo, actualizado_en = @ahora
        WHERE id = @Id AND grupo_id = @GrupoId
        """, new { c.Id, c.GrupoId, c.Nombre, c.PrecioLista, c.Orden, c.Activo, ahora });

    // ------------------------------------------------------------- Precios y disponibilidad

    public async Task<IReadOnlyDictionary<long, decimal>> preciosVariantes(long sucursalId) =>
        (await consultar<FilaPrecio>("SELECT variante_id AS Id, precio AS Precio FROM precio_sucursal_variante WHERE sucursal_id = @sucursalId",
            new { sucursalId })).ToDictionary(f => f.Id, f => f.Precio);

    public async Task<IReadOnlyDictionary<long, decimal>> preciosComplementos(long sucursalId) =>
        (await consultar<FilaPrecio>("SELECT complemento_id AS Id, precio AS Precio FROM precio_sucursal_complemento WHERE sucursal_id = @sucursalId",
            new { sucursalId })).ToDictionary(f => f.Id, f => f.Precio);

    public Task fijarPrecioVariante(long sucursalId, long varianteId, decimal? precio, long? usuarioId, DateTime ahora) => precio is null
        ? ejecutar("DELETE FROM precio_sucursal_variante WHERE sucursal_id = @sucursalId AND variante_id = @varianteId", new { sucursalId, varianteId })
        : ejecutar(
            """
            INSERT INTO precio_sucursal_variante (sucursal_id, variante_id, precio, actualizado_en, actualizado_por_id)
            VALUES (@sucursalId, @varianteId, @precio, @ahora, @usuarioId)
            ON DUPLICATE KEY UPDATE precio = @precio, actualizado_en = @ahora, actualizado_por_id = @usuarioId
            """, new { sucursalId, varianteId, precio, ahora, usuarioId });

    public Task fijarPrecioComplemento(long sucursalId, long complementoId, decimal? precio, long? usuarioId, DateTime ahora) => precio is null
        ? ejecutar("DELETE FROM precio_sucursal_complemento WHERE sucursal_id = @sucursalId AND complemento_id = @complementoId", new { sucursalId, complementoId })
        : ejecutar(
            """
            INSERT INTO precio_sucursal_complemento (sucursal_id, complemento_id, precio, actualizado_en, actualizado_por_id)
            VALUES (@sucursalId, @complementoId, @precio, @ahora, @usuarioId)
            ON DUPLICATE KEY UPDATE precio = @precio, actualizado_en = @ahora, actualizado_por_id = @usuarioId
            """, new { sucursalId, complementoId, precio, ahora, usuarioId });

    public async Task<IReadOnlyDictionary<long, EstadoDisponibilidad>> disponibilidad(long sucursalId) =>
        (await consultar<FilaDisponibilidad>(
            "SELECT producto_id AS ProductoId, disponible AS Disponible, motivo AS Motivo FROM producto_sucursal WHERE sucursal_id = @sucursalId",
            new { sucursalId })).ToDictionary(f => f.ProductoId, f => new EstadoDisponibilidad(f.Disponible, f.Motivo));

    public Task fijarDisponibilidad(long sucursalId, long productoId, bool disponible, string? motivo, long? usuarioId, DateTime ahora) => ejecutar(
        """
        INSERT INTO producto_sucursal (sucursal_id, producto_id, disponible, motivo, actualizado_en, actualizado_por_id)
        VALUES (@sucursalId, @productoId, @disponible, @motivo, @ahora, @usuarioId)
        ON DUPLICATE KEY UPDATE disponible = @disponible, motivo = @motivo, actualizado_en = @ahora, actualizado_por_id = @usuarioId
        """, new { sucursalId, productoId, disponible, motivo, ahora, usuarioId });

    // ------------------------------------------------------------- Imágenes

    public Task<long> insertarImagen(Imagen i) => insertar(
        """
        INSERT INTO imagen (codigo, tipo_mime, ancho, alto, tamano_bytes, sha256, contenido, creado_en, creado_por_id)
        VALUES (@Codigo, @TipoMime, @Ancho, @Alto, @TamanoBytes, @Sha256, @Contenido, @CreadoEn, @CreadoPorId)
        """, i);

    public Task<Imagen?> obtenerImagen(string codigo) => consultarUno<Imagen>(
        "SELECT id, codigo, tipo_mime, ancho, alto, tamano_bytes, sha256, contenido, creado_en, creado_por_id FROM imagen WHERE codigo = @codigo",
        new { codigo });

    public Task borrarImagen(long id) => ejecutar(
        // Solo si ningún producto la sigue usando.
        "DELETE FROM imagen WHERE id = @id AND NOT EXISTS (SELECT 1 FROM producto p WHERE p.imagen_id = @id)", new { id });

    public async Task<IReadOnlyDictionary<long, string>> codigosImagen() =>
        (await consultar<FilaCodigo>("SELECT id AS Id, codigo AS Codigo FROM imagen")).ToDictionary(f => f.Id, f => f.Codigo);

    private sealed class FilaPrecio
    {
        public long Id { get; set; }
        public decimal Precio { get; set; }
    }

    private sealed class FilaDisponibilidad
    {
        public long ProductoId { get; set; }
        public bool Disponible { get; set; }
        public string? Motivo { get; set; }
    }

    private sealed class FilaCodigo
    {
        public long Id { get; set; }
        public string Codigo { get; set; } = "";
    }
}
