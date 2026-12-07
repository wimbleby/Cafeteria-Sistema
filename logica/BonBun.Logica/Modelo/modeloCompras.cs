
namespace BonBun.Modelo;

public sealed class modeloCompras : modeloBase
{
    private const string ColumnasProveedor = "id, nombre, cuit, contacto, telefono, email, notas, activo";

    private const string ColumnasOrden =
        """
        id, sucursal_id, proveedor_id, estado, notas, total_estimado, creado_por_id, creado_en, enviada_en, aprobado_por_id, aprobado_en,
        motivo_rechazo, actualizado_en
        """;

    // ---------- Proveedores ----------

    public Task<IReadOnlyList<Proveedor>> listarProveedores() =>
        consultar<Proveedor>($"SELECT {ColumnasProveedor} FROM proveedor ORDER BY activo DESC, nombre");

    public Task<Proveedor?> obtenerProveedor(long id) =>
        consultarUno<Proveedor>($"SELECT {ColumnasProveedor} FROM proveedor WHERE id = @id", new { id });

    public async Task<bool> existeProveedor(string nombre, long? excepto = null) =>
        await escalar<long>("SELECT COUNT(*) FROM proveedor WHERE nombre = @nombre AND (@excepto IS NULL OR id <> @excepto)", new { nombre, excepto }) > 0;

    public Task<long> insertarProveedor(Proveedor p, DateTime ahora) => insertar(
        """
        INSERT INTO proveedor (nombre, cuit, contacto, telefono, email, notas, activo, creado_en, actualizado_en)
        VALUES (@Nombre, @Cuit, @Contacto, @Telefono, @Email, @Notas, @Activo, @ahora, @ahora)
        """, new { p.Nombre, p.Cuit, p.Contacto, p.Telefono, p.Email, p.Notas, p.Activo, ahora });

    public Task actualizarProveedor(Proveedor p, DateTime ahora) => ejecutar(
        """
        UPDATE proveedor SET nombre = @Nombre, cuit = @Cuit, contacto = @Contacto, telefono = @Telefono, email = @Email, notas = @Notas,
            activo = @Activo, actualizado_en = @ahora
        WHERE id = @Id
        """, new { p.Id, p.Nombre, p.Cuit, p.Contacto, p.Telefono, p.Email, p.Notas, p.Activo, ahora });

    // ---------- Órdenes ----------

    public Task<OrdenCompra?> obtenerOrden(long id, bool bloquearFila = false) =>
        consultarUno<OrdenCompra>($"SELECT {ColumnasOrden} FROM orden_compra WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<IReadOnlyList<OrdenCompraLinea>> listarLineas(long ordenId) => consultar<OrdenCompraLinea>(
        "SELECT id, orden_id, insumo_id, cantidad, precio_unitario, recibido FROM orden_compra_linea WHERE orden_id = @ordenId ORDER BY id", new { ordenId });

    public Task<long> insertarOrden(OrdenCompra o) => insertar(
        """
        INSERT INTO orden_compra (sucursal_id, proveedor_id, estado, notas, total_estimado, creado_por_id, creado_en, actualizado_en)
        VALUES (@SucursalId, @ProveedorId, @Estado, @Notas, @TotalEstimado, @CreadoPorId, @CreadoEn, @ActualizadoEn)
        """, o);

    public Task actualizarOrden(OrdenCompra o) => ejecutar(
        """
        UPDATE orden_compra SET proveedor_id = @ProveedorId, estado = @Estado, notas = @Notas, total_estimado = @TotalEstimado,
            enviada_en = @EnviadaEn, aprobado_por_id = @AprobadoPorId, aprobado_en = @AprobadoEn, motivo_rechazo = @MotivoRechazo,
            actualizado_en = @ActualizadoEn
        WHERE id = @Id
        """, o);

    public async Task reemplazarLineas(long ordenId, IReadOnlyList<OrdenCompraLinea> lineas)
    {
        await ejecutar("DELETE FROM orden_compra_linea WHERE orden_id = @ordenId", new { ordenId });
        foreach (var l in lineas)
            await insertar(
                """
                INSERT INTO orden_compra_linea (orden_id, insumo_id, cantidad, precio_unitario, recibido)
                VALUES (@ordenId, @InsumoId, @Cantidad, @PrecioUnitario, 0)
                """, new { ordenId, l.InsumoId, l.Cantidad, l.PrecioUnitario });
    }

    public Task sumarRecibido(long lineaId, decimal cantidad, decimal precio) => ejecutar(
        "UPDATE orden_compra_linea SET recibido = recibido + @cantidad, precio_unitario = @precio WHERE id = @lineaId", new { lineaId, cantidad, precio });

    public async Task<IReadOnlyList<OrdenCompraResumenDto>> listarOrdenes(long sucursalId, string? estado) =>
        (await consultar<FilaOrden>(
            """
            SELECT o.id, o.sucursal_id, p.nombre AS proveedor, o.estado, o.total_estimado,
                   (SELECT COUNT(*) FROM orden_compra_linea l WHERE l.orden_id = o.id) AS cantidad_lineas,
                   CONCAT(u.nombre, ' ', u.apellido) AS creado_por, o.creado_en, o.actualizado_en
            FROM orden_compra o JOIN proveedor p ON p.id = o.proveedor_id JOIN usuario u ON u.id = o.creado_por_id
            WHERE o.sucursal_id = @sucursalId AND (@estado IS NULL OR o.estado = @estado)
            ORDER BY (o.estado = 'PENDIENTE') DESC, o.actualizado_en DESC
            LIMIT 200
            """, new { sucursalId, estado = string.IsNullOrEmpty(estado) ? null : estado }))
        .Select(f => new OrdenCompraResumenDto(f.Id, f.SucursalId, f.Proveedor, f.Estado, f.TotalEstimado, (int)f.CantidadLineas, f.CreadoPor,
            f.CreadoEn, f.ActualizadoEn)).ToList();

    public async Task<IReadOnlyList<PrecioProveedorDto>> precios(long insumoId)
    {
        var filas = await consultar<FilaPrecio>(
            """
            SELECT o.proveedor_id, p.nombre AS proveedor, l.precio_unitario, o.actualizado_en AS fecha
            FROM orden_compra_linea l JOIN orden_compra o ON o.id = l.orden_id JOIN proveedor p ON p.id = o.proveedor_id
            WHERE l.insumo_id = @insumoId AND l.recibido > 0
            ORDER BY o.actualizado_en DESC
            """, new { insumoId });
        // El último precio de cada proveedor.
        return filas.GroupBy(f => f.ProveedorId).Select(g => g.First())
            .Select(f => new PrecioProveedorDto(f.ProveedorId, f.Proveedor, f.PrecioUnitario, f.Fecha)).OrderBy(x => x.PrecioUnitario).ToList();
    }

    public Task<string?> nombreUsuario(long usuarioId) =>
        consultarUno<string>("SELECT CONCAT(nombre, ' ', apellido) FROM usuario WHERE id = @usuarioId", new { usuarioId });

    private sealed class FilaOrden
    {
        public long Id { get; set; }
        public long SucursalId { get; set; }
        public string Proveedor { get; set; } = "";
        public string Estado { get; set; } = "";
        public decimal TotalEstimado { get; set; }
        public long CantidadLineas { get; set; }
        public string? CreadoPor { get; set; }
        public DateTime CreadoEn { get; set; }
        public DateTime ActualizadoEn { get; set; }
    }

    private sealed class FilaPrecio
    {
        public long ProveedorId { get; set; }
        public string Proveedor { get; set; } = "";
        public decimal PrecioUnitario { get; set; }
        public DateTime Fecha { get; set; }
    }
}
