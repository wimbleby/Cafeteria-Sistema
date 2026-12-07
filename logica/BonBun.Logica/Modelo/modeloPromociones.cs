
namespace BonBun.Modelo;

/// <summary>Promociones y su aplicación en pedidos (V014).</summary>
public sealed class modeloPromociones : modeloBase
{
    private const string Columnas = """
        id, nombre, descripcion, beneficio, valor, tope, aplicacion, codigo, segmento, canales, monto_minimo, vigente_desde, vigente_hasta,
        dias_semana, hora_desde, hora_hasta, limite_usos, limite_por_cliente, limite_cliente_anual, prioridad, combinable, combina_con_cupones,
        activa, creado_en, actualizado_en, actualizado_por_id
        """;

    // Pedidos que cuentan como uso: no cancelados ni rechazados, y con descuento.
    private const string UsoValido = "pp.descuento > 0 AND pe.estado NOT IN ('CANCELADO', 'RECHAZADO')";

    public Task<IReadOnlyList<Promocion>> listar() => consultar<Promocion>($"SELECT {Columnas} FROM promocion ORDER BY nombre");

    public Task<Promocion?> obtener(long id) => consultarUno<Promocion>($"SELECT {Columnas} FROM promocion WHERE id = @id", new { id });

    public Task<Promocion?> obtenerPorCodigo(string codigo) =>
        consultarUno<Promocion>($"SELECT {Columnas} FROM promocion WHERE codigo = @codigo", new { codigo });

    public async Task<IReadOnlyList<GrupoPromocion>> grupos(IReadOnlyCollection<long>? promocionIds = null)
    {
        var filtro = promocionIds is null ? "" : promocionIds.Count == 0 ? " WHERE 1 = 0" : " WHERE promocion_id IN @ids";
        var ids = promocionIds?.ToArray() ?? [];
        var grupos = await consultar<GrupoPromocion>(
            $"SELECT id, promocion_id, nombre, cantidad, orden FROM promocion_grupo{filtro} ORDER BY promocion_id, orden", new { ids });
        if (grupos.Count == 0) return grupos;
        var items = await consultar<FilaItem>(
            "SELECT grupo_id, tipo, referencia_id FROM promocion_grupo_item WHERE grupo_id IN @grupos", new { grupos = grupos.Select(g => g.Id).ToArray() });
        foreach (var g in grupos)
        {
            g.ProductoIds = items.Where(i => i.GrupoId == g.Id && i.Tipo == "PRODUCTO").Select(i => i.ReferenciaId).ToList();
            g.CategoriaIds = items.Where(i => i.GrupoId == g.Id && i.Tipo == "CATEGORIA").Select(i => i.ReferenciaId).ToList();
        }
        return grupos;
    }

    public async Task<IReadOnlyDictionary<long, IReadOnlyList<long>>> sucursales() =>
        (await consultar<FilaSucursal>("SELECT promocion_id, sucursal_id FROM promocion_sucursal"))
        .GroupBy(f => f.PromocionId).ToDictionary(g => g.Key, g => (IReadOnlyList<long>)g.Select(f => f.SucursalId).ToList());

    public async Task<IReadOnlyDictionary<long, UsoPromocion>> usos() =>
        (await consultar<FilaUso>(
            $"""
            SELECT pp.promocion_id, CAST(COUNT(*) AS SIGNED) AS usos, COALESCE(SUM(pp.descuento), 0) AS total
            FROM pedido_promocion pp JOIN pedido pe ON pe.id = pp.pedido_id
            WHERE {UsoValido}
            GROUP BY pp.promocion_id
            """)).ToDictionary(f => f.PromocionId, f => new UsoPromocion(f.PromocionId, (int)f.Usos, f.Total));

    public Task<long> insertar(Promocion p) => insertar(
        """
        INSERT INTO promocion (nombre, descripcion, beneficio, valor, tope, aplicacion, codigo, segmento, canales, monto_minimo, vigente_desde,
            vigente_hasta, dias_semana, hora_desde, hora_hasta, limite_usos, limite_por_cliente, limite_cliente_anual, prioridad, combinable,
            combina_con_cupones, activa, creado_en, actualizado_en, actualizado_por_id)
        VALUES (@Nombre, @Descripcion, @Beneficio, @Valor, @Tope, @Aplicacion, @Codigo, @Segmento, @Canales, @MontoMinimo, @VigenteDesde,
            @VigenteHasta, @DiasSemana, @HoraDesde, @HoraHasta, @LimiteUsos, @LimitePorCliente, @LimiteClienteAnual, @Prioridad, @Combinable,
            @CombinaConCupones, @Activa, @CreadoEn, @ActualizadoEn, @ActualizadoPorId)
        """, p);

    public Task actualizar(Promocion p) => ejecutar(
        """
        UPDATE promocion SET nombre = @Nombre, descripcion = @Descripcion, beneficio = @Beneficio, valor = @Valor, tope = @Tope,
            aplicacion = @Aplicacion, codigo = @Codigo, segmento = @Segmento, canales = @Canales, monto_minimo = @MontoMinimo,
            vigente_desde = @VigenteDesde, vigente_hasta = @VigenteHasta, dias_semana = @DiasSemana, hora_desde = @HoraDesde,
            hora_hasta = @HoraHasta, limite_usos = @LimiteUsos, limite_por_cliente = @LimitePorCliente,
            limite_cliente_anual = @LimiteClienteAnual, prioridad = @Prioridad, combinable = @Combinable,
            combina_con_cupones = @CombinaConCupones, actualizado_en = @ActualizadoEn, actualizado_por_id = @ActualizadoPorId
        WHERE id = @Id
        """, p);

    public Task cambiarEstado(long id, bool activa, long? usuarioId, DateTime ahora) => ejecutar(
        "UPDATE promocion SET activa = @activa, actualizado_en = @ahora, actualizado_por_id = @usuarioId WHERE id = @id",
        new { id, activa, usuarioId, ahora });

    public async Task reemplazarSucursales(long promocionId, IReadOnlyCollection<long> sucursalIds)
    {
        await ejecutar("DELETE FROM promocion_sucursal WHERE promocion_id = @promocionId", new { promocionId });
        foreach (var sucursalId in sucursalIds)
            await ejecutar("INSERT INTO promocion_sucursal (promocion_id, sucursal_id) VALUES (@promocionId, @sucursalId)", new { promocionId, sucursalId });
    }

    public async Task reemplazarGrupos(long promocionId, IReadOnlyList<GrupoPromocion> grupos)
    {
        await ejecutar("DELETE FROM promocion_grupo WHERE promocion_id = @promocionId", new { promocionId });
        foreach (var g in grupos)
        {
            var grupoId = await insertar(
                "INSERT INTO promocion_grupo (promocion_id, nombre, cantidad, orden) VALUES (@promocionId, @Nombre, @Cantidad, @Orden)",
                new { promocionId, g.Nombre, g.Cantidad, g.Orden });
            foreach (var p in g.ProductoIds)
                await ejecutar("INSERT INTO promocion_grupo_item (grupo_id, tipo, referencia_id) VALUES (@grupoId, 'PRODUCTO', @p)", new { grupoId, p });
            foreach (var c in g.CategoriaIds)
                await ejecutar("INSERT INTO promocion_grupo_item (grupo_id, tipo, referencia_id) VALUES (@grupoId, 'CATEGORIA', @c)", new { grupoId, c });
        }
    }

    public async Task<int> contarUsos(long promocionId, long excluirPedidoId) =>
        (int)await escalar<long>(
            $"""
            SELECT COUNT(*) FROM pedido_promocion pp JOIN pedido pe ON pe.id = pp.pedido_id
            WHERE pp.promocion_id = @promocionId AND pp.pedido_id <> @excluirPedidoId AND {UsoValido}
            """, new { promocionId, excluirPedidoId });

    public async Task<int> contarUsosCliente(long promocionId, long clienteUsuarioId, DateTime? desdeUtc, long excluirPedidoId) =>
        (int)await escalar<long>(
            $"""
            SELECT COUNT(*) FROM pedido_promocion pp JOIN pedido pe ON pe.id = pp.pedido_id
            WHERE pp.promocion_id = @promocionId AND pp.cliente_usuario_id = @clienteUsuarioId AND pp.pedido_id <> @excluirPedidoId
              AND (@desdeUtc IS NULL OR pe.creado_en >= @desdeUtc) AND {UsoValido}
            """, new { promocionId, clienteUsuarioId, desdeUtc, excluirPedidoId });

    public async Task<int> contarComprasCliente(long clienteUsuarioId, long excluirPedidoId) =>
        (int)await escalar<long>(
            """
            SELECT COUNT(*) FROM pedido
            WHERE cliente_usuario_id = @clienteUsuarioId AND id <> @excluirPedidoId AND estado IN ('ENTREGADO', 'CERRADO')
            """, new { clienteUsuarioId, excluirPedidoId });

    public async Task<bool> esInvitado(long clienteUsuarioId) =>
        await escalar<long>("SELECT COUNT(*) FROM invitacion WHERE invitado_usuario_id = @clienteUsuarioId", new { clienteUsuarioId }) > 0;

    public async Task<int> invitacionesCompletadas(long clienteUsuarioId) => (int)await escalar<long>(
        """
        SELECT COUNT(*) FROM invitacion i
        WHERE i.invitador_usuario_id = @clienteUsuarioId
          AND EXISTS (SELECT 1 FROM pedido p WHERE p.cliente_usuario_id = i.invitado_usuario_id AND p.estado IN ('ENTREGADO', 'CERRADO'))
        """, new { clienteUsuarioId });

    public async Task<IReadOnlyDictionary<long, long>> categoriasDeProductos(IReadOnlyCollection<long> productoIds)
    {
        if (productoIds.Count == 0) return new Dictionary<long, long>();
        return (await consultar<FilaCategoria>("SELECT id, categoria_id FROM producto WHERE id IN @ids", new { ids = productoIds.ToArray() }))
            .ToDictionary(f => f.Id, f => f.CategoriaId);
    }

    public Task<IReadOnlyList<PedidoPromocion>> dePedido(long pedidoId) => consultar<PedidoPromocion>(
        """
        SELECT pp.id, pp.pedido_id, pp.promocion_id, pp.nombre, pp.origen, pp.descuento, pp.detalle, pp.motivo, pp.cliente_usuario_id,
               pp.aplicada_por_id, pp.creado_en, pp.actualizado_en, CONCAT(u.nombre, ' ', u.apellido) AS aplicada_por
        FROM pedido_promocion pp LEFT JOIN usuario u ON u.id = pp.aplicada_por_id
        WHERE pp.pedido_id = @pedidoId
        ORDER BY pp.id
        """, new { pedidoId });

    public Task guardarEnPedido(PedidoPromocion pp) => ejecutar(
        """
        INSERT INTO pedido_promocion (pedido_id, promocion_id, nombre, origen, descuento, detalle, motivo, cliente_usuario_id, aplicada_por_id,
            creado_en, actualizado_en)
        VALUES (@PedidoId, @PromocionId, @Nombre, @Origen, @Descuento, @Detalle, @Motivo, @ClienteUsuarioId, @AplicadaPorId, @CreadoEn, @ActualizadoEn)
        ON DUPLICATE KEY UPDATE origen = VALUES(origen), descuento = VALUES(descuento), detalle = VALUES(detalle), motivo = VALUES(motivo),
            cliente_usuario_id = VALUES(cliente_usuario_id), aplicada_por_id = VALUES(aplicada_por_id), actualizado_en = VALUES(actualizado_en)
        """, pp);

    public Task quitarDePedido(long pedidoId, long promocionId) =>
        ejecutar("DELETE FROM pedido_promocion WHERE pedido_id = @pedidoId AND promocion_id = @promocionId", new { pedidoId, promocionId });

    public Task actualizarDescuentoPedido(long pedidoId, decimal descuentoPromociones) =>
        ejecutar("UPDATE pedido SET descuento_promociones = @descuentoPromociones WHERE id = @pedidoId", new { pedidoId, descuentoPromociones });

    private sealed class FilaItem
    {
        public long GrupoId { get; set; }
        public string Tipo { get; set; } = "";
        public long ReferenciaId { get; set; }
    }

    private sealed class FilaSucursal
    {
        public long PromocionId { get; set; }
        public long SucursalId { get; set; }
    }

    private sealed class FilaUso
    {
        public long PromocionId { get; set; }
        public long Usos { get; set; }
        public decimal Total { get; set; }
    }

    private sealed class FilaCategoria
    {
        public long Id { get; set; }
        public long CategoriaId { get; set; }
    }
}
