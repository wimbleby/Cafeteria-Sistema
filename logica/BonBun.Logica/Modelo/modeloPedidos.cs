
namespace BonBun.Modelo;

public sealed class modeloPedidos : modeloBase
{
    private const string Columnas =
        """
        id, sucursal_id, fecha_local, numero, canal, origen, estado, cliente_usuario_id, mesa_id, comensales, nombre_cliente,
        telefono_contacto, direccion_texto, direccion_latitud, direccion_longitud, distancia_km, notas, subtotal, costo_envio, descuento,
        total, pagado, puntos_ganados, clave_idempotencia, creado_por_id, creado_en, actualizado_en, cerrado_en, motivo_cancelacion
        """;

    private static readonly string[] EstadosMesaAbierta = [EstadosPedido.Abierto, EstadosPedido.CuentaPedida];

    public async Task<int> siguienteNumero(long sucursalId, DateTime fechaLocal)
    {
        // El upsert bloquea la fila del contador hasta el fin de la transacción: no hay números repetidos.
        await ejecutar(
            """
            INSERT INTO contador_pedido (sucursal_id, fecha, ultimo) VALUES (@sucursalId, @fecha, 1)
            ON DUPLICATE KEY UPDATE ultimo = ultimo + 1
            """, new { sucursalId, fecha = fechaLocal.Date });
        return await escalar<int>("SELECT ultimo FROM contador_pedido WHERE sucursal_id = @sucursalId AND fecha = @fecha",
            new { sucursalId, fecha = fechaLocal.Date });
    }

    public Task<long> insertar(Pedido p) => insertar(
        """
        INSERT INTO pedido (sucursal_id, fecha_local, numero, canal, origen, estado, cliente_usuario_id, mesa_id, comensales,
            nombre_cliente, telefono_contacto, direccion_texto, direccion_latitud, direccion_longitud, distancia_km, notas,
            subtotal, costo_envio, total, clave_idempotencia, creado_por_id, creado_en, actualizado_en)
        VALUES (@SucursalId, @FechaLocal, @Numero, @Canal, @Origen, @Estado, @ClienteUsuarioId, @MesaId, @Comensales,
            @NombreCliente, @TelefonoContacto, @DireccionTexto, @DireccionLatitud, @DireccionLongitud, @DistanciaKm, @Notas,
            @Subtotal, @CostoEnvio, @Total, @ClaveIdempotencia, @CreadoPorId, @CreadoEn, @ActualizadoEn)
        """, p);

    public Task<Pedido?> obtener(long id, bool bloquearFila = false) =>
        consultarUno<Pedido>($"SELECT {Columnas} FROM pedido WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<Pedido?> obtenerPorIdempotencia(long creadoPorId, Guid clave) =>
        consultarUno<Pedido>($"SELECT {Columnas} FROM pedido WHERE creado_por_id = @creadoPorId AND clave_idempotencia = @clave",
            new { creadoPorId, clave });

    public Task actualizarEstado(long id, string estado, string? motivoCancelacion, DateTime? cerradoEn, DateTime ahora) => ejecutar(
        """
        UPDATE pedido SET estado = @estado, motivo_cancelacion = COALESCE(@motivoCancelacion, motivo_cancelacion),
            cerrado_en = @cerradoEn, actualizado_en = @ahora
        WHERE id = @id
        """, new { id, estado, motivoCancelacion, cerradoEn, ahora });

    public Task actualizarImportes(long id, decimal subtotal, decimal costoEnvio, decimal total, DateTime ahora) => ejecutar(
        "UPDATE pedido SET subtotal = @subtotal, costo_envio = @costoEnvio, total = @total, actualizado_en = @ahora WHERE id = @id",
        new { id, subtotal, costoEnvio, total, ahora });

    public async Task<long> insertarItem(PedidoItem i)
    {
        var id = await insertar(
            """
            INSERT INTO pedido_item (pedido_id, ronda, producto_id, variante_id, nombre_producto, nombre_variante, sector,
                precio_unitario, cantidad, subtotal, notas, estado, listo_en, anulado, creado_en, creado_por_id)
            VALUES (@PedidoId, @Ronda, @ProductoId, @VarianteId, @NombreProducto, @NombreVariante, @Sector,
                @PrecioUnitario, @Cantidad, @Subtotal, @Notas, @Estado, @ListoEn, 0, @CreadoEn, @CreadoPorId)
            """, i);
        i.Id = id;
        foreach (var c in i.Complementos)
        {
            c.ItemId = id;
            await ejecutar(
                "INSERT INTO pedido_item_complemento (item_id, complemento_id, nombre, precio) VALUES (@ItemId, @ComplementoId, @Nombre, @Precio)", c);
        }
        return id;
    }

    public async Task<IReadOnlyList<PedidoItem>> listarItems(IReadOnlyCollection<long> pedidoIds)
    {
        if (pedidoIds.Count == 0) return [];
        var ids = pedidoIds.ToArray();
        var items = await consultar<PedidoItem>(
            """
            SELECT id, pedido_id, ronda, producto_id, variante_id, nombre_producto, nombre_variante, sector, precio_unitario, cantidad,
                   subtotal, notas, estado, iniciado_en, listo_en, entregado_en, stock_descontado, desechos, anulado, motivo_anulacion, creado_en, creado_por_id
            FROM pedido_item WHERE pedido_id IN @ids ORDER BY pedido_id, ronda, id
            """, new { ids });
        if (items.Count == 0) return items;
        var complementos = (await consultar<PedidoItemComplemento>(
            "SELECT id, item_id, complemento_id, nombre, precio FROM pedido_item_complemento WHERE item_id IN @itemIds ORDER BY id",
            new { itemIds = items.Select(i => i.Id).ToArray() })).ToLookup(c => c.ItemId);
        foreach (var item in items) item.Complementos = complementos[item.Id].ToList();
        return items;
    }

    public Task<PedidoItem?> obtenerItem(long itemId) => consultarUno<PedidoItem>(
        """
        SELECT id, pedido_id, ronda, producto_id, variante_id, nombre_producto, nombre_variante, sector, precio_unitario, cantidad,
               subtotal, notas, estado, iniciado_en, listo_en, entregado_en, stock_descontado, desechos, anulado, motivo_anulacion, creado_en, creado_por_id
        FROM pedido_item WHERE id = @itemId
        """, new { itemId });

    public Task anularItem(long itemId, string motivo) => ejecutar(
        "UPDATE pedido_item SET anulado = 1, motivo_anulacion = @motivo WHERE id = @itemId", new { itemId, motivo });

    public Task actualizarPagado(long id, decimal pagado, DateTime ahora) => ejecutar(
        "UPDATE pedido SET pagado = @pagado, actualizado_en = @ahora WHERE id = @id", new { id, pagado, ahora });

    public Task cambiarEstadoItem(long itemId, string estado, DateTime ahora) => ejecutar(
        """
        UPDATE pedido_item SET
            iniciado_en = CASE WHEN @estado = 'PENDIENTE' THEN NULL
                               WHEN @estado IN ('EN_PREPARACION', 'LISTO') THEN COALESCE(iniciado_en, @ahora) ELSE iniciado_en END,
            listo_en = CASE WHEN @estado = 'LISTO' THEN @ahora WHEN @estado IN ('PENDIENTE', 'EN_PREPARACION') THEN NULL ELSE listo_en END,
            entregado_en = CASE WHEN @estado = 'ENTREGADO' THEN @ahora ELSE entregado_en END,
            estado = @estado
        WHERE id = @itemId
        """, new { itemId, estado, ahora });

    public Task<int> entregarItems(long pedidoId, IReadOnlyCollection<string> desde, DateTime ahora) => ejecutar(
        """
        UPDATE pedido_item SET estado = 'ENTREGADO', entregado_en = @ahora
        WHERE pedido_id = @pedidoId AND anulado = 0 AND estado IN @desde
        """, new { pedidoId, desde = desde.ToArray(), ahora });

    public async Task<IReadOnlyList<ItemEnComanda>> listarComandas(long sucursalId, string sector, DateTime listosDesde)
    {
        var filas = await consultar<ItemEnComanda>(
            """
            SELECT i.id AS ItemId, i.pedido_id AS PedidoId, pe.numero AS Numero, pe.canal AS Canal, m.numero AS MesaNumero,
                   pe.nombre_cliente AS Nombre, pe.estado AS EstadoPedido, pe.creado_en AS PedidoCreadoEn, i.ronda AS Ronda,
                   i.nombre_producto AS Producto, i.nombre_variante AS Variante, i.cantidad AS Cantidad, i.notas AS Notas,
                   i.estado AS Estado, i.creado_en AS CreadoEn, i.iniciado_en AS IniciadoEn, i.listo_en AS ListoEn
            FROM pedido_item i
            JOIN pedido pe ON pe.id = i.pedido_id
            LEFT JOIN mesa m ON m.id = pe.mesa_id
            WHERE pe.sucursal_id = @sucursalId AND i.sector = @sector AND i.anulado = 0
              AND pe.estado IN ('ABIERTO', 'CUENTA_PEDIDA', 'CONFIRMADO', 'EN_PREPARACION', 'LISTO', 'EN_CAMINO')
              AND (i.estado IN ('PENDIENTE', 'EN_PREPARACION') OR (i.estado = 'LISTO' AND i.listo_en >= @listosDesde))
            ORDER BY i.creado_en, i.id
            """, new { sucursalId, sector, listosDesde });
        if (filas.Count == 0) return filas;
        var complementos = (await consultar<PedidoItemComplemento>(
            "SELECT id, item_id, complemento_id, nombre, precio FROM pedido_item_complemento WHERE item_id IN @ids ORDER BY id",
            new { ids = filas.Select(f => f.ItemId).ToArray() })).ToLookup(c => c.ItemId);
        foreach (var f in filas) f.Complementos = complementos[f.ItemId].Select(c => c.Nombre).ToList();
        return filas;
    }

    public async Task<int> ultimaRonda(long pedidoId) =>
        await escalar<int?>("SELECT MAX(ronda) FROM pedido_item WHERE pedido_id = @pedidoId", new { pedidoId }) ?? 0;

    public Task insertarHistorial(long pedidoId, string? anterior, string nuevo, long? usuarioId, string? motivo, DateTime ahora) => ejecutar(
        """
        INSERT INTO pedido_historial (pedido_id, estado_anterior, estado_nuevo, usuario_id, motivo, ocurrido_en)
        VALUES (@pedidoId, @anterior, @nuevo, @usuarioId, @motivo, @ahora)
        """, new { pedidoId, anterior, nuevo, usuarioId, motivo, ahora });

    public Task<IReadOnlyList<PedidoHistorial>> listarHistorial(long pedidoId) => consultar<PedidoHistorial>(
        """
        SELECT h.id, h.pedido_id, h.estado_anterior, h.estado_nuevo, h.usuario_id, CONCAT(u.nombre, ' ', u.apellido) AS usuario_nombre,
               h.motivo, h.ocurrido_en
        FROM pedido_historial h LEFT JOIN usuario u ON u.id = h.usuario_id
        WHERE h.pedido_id = @pedidoId ORDER BY h.ocurrido_en, h.id
        """, new { pedidoId });

    private const string ColumnasEnMesa =
        """
        id AS PedidoId, mesa_id AS MesaId, numero AS Numero, estado AS Estado, comensales AS Comensales, total AS Total, creado_en AS CreadoEn,
        pagado AS Pagado,
        CAST((SELECT COALESCE(SUM(i.cantidad), 0) FROM pedido_item i WHERE i.pedido_id = pedido.id AND i.anulado = 0 AND i.estado = 'LISTO') AS SIGNED) AS ItemsListos
        """;

    public Task<PedidoEnMesa?> pedidoAbiertoEnMesa(long mesaId) => consultarUno<PedidoEnMesa>(
        $"""
        SELECT {ColumnasEnMesa}
        FROM pedido WHERE mesa_id = @mesaId AND estado IN @estados ORDER BY id DESC LIMIT 1
        """, new { mesaId, estados = EstadosMesaAbierta });

    public Task<IReadOnlyList<PedidoEnMesa>> pedidosAbiertosEnMesas(long sucursalId) => consultar<PedidoEnMesa>(
        $"""
        SELECT {ColumnasEnMesa}
        FROM pedido WHERE sucursal_id = @sucursalId AND mesa_id IS NOT NULL AND estado IN @estados
        """, new { sucursalId, estados = EstadosMesaAbierta });

    public async Task<Paginado<PedidoResumenDto>> listar(FiltroPedidos filtro, int pagina, int tamano,
        IReadOnlyCollection<long>? sucursalesVisibles, long? clienteUsuarioId = null)
    {
        var condiciones = new List<string>();
        var p = new Parametros();
        if (clienteUsuarioId is { } cliente)
        {
            condiciones.Add("pe.cliente_usuario_id = @cliente");
            p.Add("cliente", cliente);
        }
        if (filtro.SucursalId is { } s)
        {
            condiciones.Add("pe.sucursal_id = @sucursal");
            p.Add("sucursal", s);
        }
        if (sucursalesVisibles is not null)
        {
            if (sucursalesVisibles.Count == 0) condiciones.Add("1 = 0");
            else
            {
                condiciones.Add("pe.sucursal_id IN @visibles");
                p.Add("visibles", sucursalesVisibles.ToArray());
            }
        }
        if (filtro.Activos == true)
        {
            condiciones.Add("pe.estado NOT IN @finales");
            p.Add("finales", EstadosPedido.Finales.ToArray());
        }
        if (!string.IsNullOrWhiteSpace(filtro.Canal))
        {
            condiciones.Add("pe.canal = @canal");
            p.Add("canal", filtro.Canal);
        }
        if (!string.IsNullOrWhiteSpace(filtro.Estado))
        {
            condiciones.Add("pe.estado = @estado");
            p.Add("estado", filtro.Estado);
        }
        var where = condiciones.Count == 0 ? "" : "WHERE " + string.Join(" AND ", condiciones);
        var total = await escalar<long>($"SELECT COUNT(*) FROM pedido pe {where}", p);
        p.Add("tamano", tamano);
        p.Add("salto", (pagina - 1) * tamano);
        var filas = await consultar<FilaResumen>(
            $"""
            SELECT pe.id, pe.numero, pe.sucursal_id, pe.canal, pe.origen, pe.estado, pe.nombre_cliente AS nombre, m.numero AS mesa_numero,
                   pe.total, pe.pagado, pe.creado_en, pe.actualizado_en,
                   (SELECT COALESCE(SUM(i.cantidad), 0) FROM pedido_item i WHERE i.pedido_id = pe.id AND i.anulado = 0) AS cantidad_items
            FROM pedido pe LEFT JOIN mesa m ON m.id = pe.mesa_id
            {where}
            ORDER BY pe.creado_en DESC, pe.id DESC
            LIMIT @tamano OFFSET @salto
            """, p);
        var elementos = filas.Select(f => new PedidoResumenDto(f.Id, f.Numero, f.SucursalId, f.Canal, f.Origen, f.Estado, f.Nombre,
            f.MesaNumero, f.Total, (int)f.CantidadItems, f.CreadoEn, f.ActualizadoEn, f.Pagado)).ToList();
        return new Paginado<PedidoResumenDto>(elementos, pagina, tamano, (int)total);
    }

    public async Task<int> contarActivosDelCliente(long clienteUsuarioId) =>
        (int)await escalar<long>("SELECT COUNT(*) FROM pedido WHERE cliente_usuario_id = @clienteUsuarioId AND estado NOT IN @finales",
            new { clienteUsuarioId, finales = EstadosPedido.Finales.ToArray() });

    public Task anonimizarPedidosDelCliente(long clienteUsuarioId) => ejecutar(
        """
        UPDATE pedido SET nombre_cliente = NULL, telefono_contacto = NULL, direccion_texto = NULL,
            direccion_latitud = NULL, direccion_longitud = NULL, notas = NULL
        WHERE cliente_usuario_id = @clienteUsuarioId
        """, new { clienteUsuarioId });

    private sealed class FilaResumen
    {
        public long Id { get; set; }
        public int Numero { get; set; }
        public long SucursalId { get; set; }
        public string Canal { get; set; } = "";
        public string Origen { get; set; } = "";
        public string Estado { get; set; } = "";
        public string? Nombre { get; set; }
        public int? MesaNumero { get; set; }
        public decimal Total { get; set; }
        public decimal Pagado { get; set; }
        public long CantidadItems { get; set; }
        public DateTime CreadoEn { get; set; }
        public DateTime ActualizadoEn { get; set; }
    }
}
