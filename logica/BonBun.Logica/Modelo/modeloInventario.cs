
namespace BonBun.Modelo;

public sealed class modeloInventario : modeloBase
{
    // ---------- Insumos ----------

    public Task<IReadOnlyList<Insumo>> listarInsumos() =>
        consultar<Insumo>("SELECT id, nombre, categoria, unidad, costo_unitario, activo FROM insumo ORDER BY nombre");

    public Task<Insumo?> obtenerInsumo(long id) =>
        consultarUno<Insumo>("SELECT id, nombre, categoria, unidad, costo_unitario, activo FROM insumo WHERE id = @id", new { id });

    public async Task<bool> existeInsumo(string nombre, long? excepto = null) =>
        await escalar<long>("SELECT COUNT(*) FROM insumo WHERE nombre = @nombre AND (@excepto IS NULL OR id <> @excepto)", new { nombre, excepto }) > 0;

    public Task<long> insertarInsumo(Insumo i, DateTime ahora) => insertar(
        """
        INSERT INTO insumo (nombre, categoria, unidad, costo_unitario, activo, creado_en, actualizado_en)
        VALUES (@Nombre, @Categoria, @Unidad, @CostoUnitario, @Activo, @ahora, @ahora)
        """, new { i.Nombre, i.Categoria, i.Unidad, i.CostoUnitario, i.Activo, ahora });

    public Task actualizarInsumo(Insumo i, DateTime ahora) => ejecutar(
        """
        UPDATE insumo SET nombre = @Nombre, categoria = @Categoria, unidad = @Unidad, costo_unitario = @CostoUnitario, activo = @Activo,
            actualizado_en = @ahora
        WHERE id = @Id
        """, new { i.Id, i.Nombre, i.Categoria, i.Unidad, i.CostoUnitario, i.Activo, ahora });

    public Task actualizarCosto(long insumoId, decimal costo, DateTime ahora) => ejecutar(
        "UPDATE insumo SET costo_unitario = @costo, actualizado_en = @ahora WHERE id = @insumoId", new { insumoId, costo, ahora });

    public async Task<bool> tieneMovimientos(long insumoId) =>
        await escalar<long>("SELECT COUNT(*) FROM movimiento_inventario WHERE insumo_id = @insumoId", new { insumoId }) > 0;

    // ---------- Existencias ----------

    public async Task<IReadOnlyList<ExistenciaDto>> listarExistencias(long sucursalId, DateTime hoy)
    {
        var filas = await consultar<FilaExistencia>(
            """
            SELECT i.id AS insumo_id, i.nombre, i.categoria, i.unidad, i.costo_unitario, i.activo,
                   COALESCE(e.cantidad, 0) AS cantidad, COALESCE(e.minimo, 0) AS minimo,
                   (SELECT MIN(l.vence_en) FROM lote_insumo l
                     WHERE l.sucursal_id = @sucursalId AND l.insumo_id = i.id AND l.restante > 0 AND l.vence_en IS NOT NULL) AS proximo_vencimiento,
                   CAST((SELECT COUNT(*) FROM receta_variante rv WHERE rv.insumo_id = i.id)
                      + (SELECT COUNT(*) FROM receta_complemento rc WHERE rc.insumo_id = i.id OR rc.reemplaza_insumo_id = i.id) AS SIGNED) AS usado_en_recetas
            FROM insumo i LEFT JOIN existencia e ON e.insumo_id = i.id AND e.sucursal_id = @sucursalId
            ORDER BY i.categoria, i.nombre
            """, new { sucursalId });
        return filas.Select(f => new ExistenciaDto(f.InsumoId, f.Nombre, f.Categoria, f.Unidad, f.CostoUnitario, f.Activo, f.Cantidad, f.Minimo,
            ReglasInventario.Estado(f.Cantidad, f.Minimo), f.ProximoVencimiento is { } v ? DateOnly.FromDateTime(v) : null, (int)f.UsadoEnRecetas)).ToList();
    }

    public async Task<(decimal Cantidad, decimal Minimo)> obtenerExistencia(long sucursalId, long insumoId, bool bloquearFila = false)
    {
        var fila = await consultarUno<FilaCantidad>(
            $"SELECT cantidad, minimo FROM existencia WHERE sucursal_id = @sucursalId AND insumo_id = @insumoId{(bloquearFila ? " FOR UPDATE" : "")}",
            new { sucursalId, insumoId });
        return fila is null ? (0, 0) : (fila.Cantidad, fila.Minimo);
    }

    public Task guardarMinimo(long sucursalId, long insumoId, decimal minimo, DateTime ahora) => ejecutar(
        """
        INSERT INTO existencia (sucursal_id, insumo_id, cantidad, minimo, actualizado_en) VALUES (@sucursalId, @insumoId, 0, @minimo, @ahora)
        ON DUPLICATE KEY UPDATE minimo = @minimo, actualizado_en = @ahora
        """, new { sucursalId, insumoId, minimo, ahora });

    public async Task<decimal> mover(NuevoMovimiento m)
    {
        await ejecutar(
            """
            INSERT INTO existencia (sucursal_id, insumo_id, cantidad, minimo, actualizado_en) VALUES (@SucursalId, @InsumoId, @Cantidad, 0, @Ahora)
            ON DUPLICATE KEY UPDATE cantidad = cantidad + @Cantidad, actualizado_en = @Ahora
            """, new { m.SucursalId, m.InsumoId, m.Cantidad, m.Ahora });
        var despues = await escalar<decimal>("SELECT cantidad FROM existencia WHERE sucursal_id = @SucursalId AND insumo_id = @InsumoId",
            new { m.SucursalId, m.InsumoId });
        await insertar(
            """
            INSERT INTO movimiento_inventario (sucursal_id, insumo_id, tipo, cantidad, existencia_despues, costo_unitario, pedido_id, item_id,
                orden_id, motivo, usuario_id, creado_en)
            VALUES (@SucursalId, @InsumoId, @Tipo, @Cantidad, @despues, @CostoUnitario, @PedidoId, @ItemId, @OrdenId, @Motivo, @UsuarioId, @Ahora)
            """, new { m.SucursalId, m.InsumoId, m.Tipo, m.Cantidad, despues, m.CostoUnitario, m.PedidoId, m.ItemId, m.OrdenId,
                Motivo = m.Motivo is { Length: > 200 } x ? x[..200] : m.Motivo, m.UsuarioId, m.Ahora });

        if (m.Cantidad > 0)
        {
            await insertar(
                """
                INSERT INTO lote_insumo (sucursal_id, insumo_id, orden_id, cantidad_inicial, restante, vence_en, creado_en)
                VALUES (@SucursalId, @InsumoId, @OrdenId, @Cantidad, @Cantidad, @VenceEn, @Ahora)
                """, new { m.SucursalId, m.InsumoId, m.OrdenId, m.Cantidad, VenceEn = m.VenceEn?.Date, m.Ahora });
        }
        else
        {
            // Sale primero lo que vence antes (lo sin vencimiento, al final).
            var falta = -m.Cantidad;
            var lotes = await consultar<FilaLote>(
                """
                SELECT id, restante FROM lote_insumo
                WHERE sucursal_id = @SucursalId AND insumo_id = @InsumoId AND restante > 0
                ORDER BY (vence_en IS NULL), vence_en, id FOR UPDATE
                """, new { m.SucursalId, m.InsumoId });
            foreach (var lote in lotes)
            {
                if (falta <= 0) break;
                var usa = Math.Min(falta, lote.Restante);
                await ejecutar("UPDATE lote_insumo SET restante = restante - @usa WHERE id = @Id", new { usa, lote.Id });
                falta -= usa;
            }
        }
        return despues;
    }

    public async Task<Paginado<MovimientoInventarioDto>> listarMovimientos(long sucursalId, long? insumoId, string? tipo, int pagina, int tamano)
    {
        const string desde =
            """
            FROM movimiento_inventario m JOIN insumo i ON i.id = m.insumo_id
            LEFT JOIN usuario u ON u.id = m.usuario_id LEFT JOIN pedido pe ON pe.id = m.pedido_id
            WHERE m.sucursal_id = @sucursalId AND (@insumoId IS NULL OR m.insumo_id = @insumoId) AND (@tipo IS NULL OR m.tipo = @tipo)
            """;
        var p = new { sucursalId, insumoId, tipo = string.IsNullOrEmpty(tipo) ? null : tipo, tamano, salto = (pagina - 1) * tamano };
        var total = await escalar<long>($"SELECT COUNT(*) {desde}", p);
        var filas = await consultar<FilaMovimiento>(
            $"""
            SELECT m.id, m.insumo_id, i.nombre AS insumo, i.unidad, m.tipo, m.cantidad, m.existencia_despues, pe.numero AS pedido_numero,
                   m.orden_id, m.motivo, CONCAT(u.nombre, ' ', u.apellido) AS usuario, m.creado_en
            {desde}
            ORDER BY m.creado_en DESC, m.id DESC LIMIT @tamano OFFSET @salto
            """, p);
        return new Paginado<MovimientoInventarioDto>(filas.Select(f => new MovimientoInventarioDto(f.Id, f.InsumoId, f.Insumo, f.Unidad, f.Tipo,
            f.Cantidad, f.ExistenciaDespues, f.PedidoNumero, f.OrdenId, f.Motivo, f.Usuario, f.CreadoEn)).ToList(), pagina, tamano, (int)total);
    }

    public async Task<IReadOnlyList<LoteDto>> lotesPorVencer(long sucursalId, DateTime hasta, DateTime hoy) =>
        (await consultar<FilaLoteVence>(
            """
            SELECT l.id, l.insumo_id, i.nombre AS insumo, i.unidad, l.restante, l.vence_en
            FROM lote_insumo l JOIN insumo i ON i.id = l.insumo_id
            WHERE l.sucursal_id = @sucursalId AND l.restante > 0 AND l.vence_en IS NOT NULL AND l.vence_en <= @hasta
            ORDER BY l.vence_en, i.nombre
            """, new { sucursalId, hasta = hasta.Date }))
        .Select(f => new LoteDto(f.Id, f.InsumoId, f.Insumo, f.Unidad, f.Restante, DateOnly.FromDateTime(f.VenceEn), f.VenceEn.Date < hoy.Date)).ToList();

    // ---------- Recetas ----------

    public async Task<IReadOnlyList<(long VarianteId, LineaReceta Linea)>> recetasDeVariantes(IReadOnlyCollection<long> varianteIds)
    {
        if (varianteIds.Count == 0) return [];
        var filas = await consultar<FilaRecetaVariante>(
            "SELECT variante_id, insumo_id, cantidad FROM receta_variante WHERE variante_id IN @ids", new { ids = varianteIds.ToArray() });
        return filas.Select(f => (f.VarianteId, new LineaReceta(f.InsumoId, f.Cantidad))).ToList();
    }

    public async Task<IReadOnlyList<(long ComplementoId, LineaRecetaComplemento Linea)>> recetasDeComplementos(IReadOnlyCollection<long> complementoIds)
    {
        if (complementoIds.Count == 0) return [];
        var filas = await consultar<FilaRecetaComplemento>(
            "SELECT complemento_id, insumo_id, cantidad, reemplaza_insumo_id FROM receta_complemento WHERE complemento_id IN @ids",
            new { ids = complementoIds.ToArray() });
        return filas.Select(f => (f.ComplementoId, new LineaRecetaComplemento(f.InsumoId, f.Cantidad, f.ReemplazaInsumoId))).ToList();
    }

    public async Task<RecetasDto> listarRecetas()
    {
        var variantes = await consultar<FilaVariante>(
            """
            SELECT p.id AS producto_id, p.nombre AS producto, c.nombre AS categoria, p.activo AS producto_activo,
                   v.id AS variante_id, v.nombre AS variante, v.activa
            FROM producto p JOIN categoria c ON c.id = p.categoria_id JOIN producto_variante v ON v.producto_id = p.id
            ORDER BY c.orden, c.nombre, p.orden, p.nombre, v.orden, v.id
            """);
        var lineasVariante = (await consultar<FilaLineaVariante>(
            """
            SELECT r.variante_id, r.insumo_id, i.nombre AS insumo, i.unidad, r.cantidad
            FROM receta_variante r JOIN insumo i ON i.id = r.insumo_id ORDER BY i.nombre
            """)).ToLookup(l => l.VarianteId);
        var complementos = await consultar<FilaComplemento>(
            """
            SELECT co.id AS complemento_id, co.nombre, g.nombre AS grupo, co.activo
            FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id ORDER BY g.orden, g.nombre, co.orden, co.id
            """);
        var lineasComplemento = (await consultar<FilaLineaComplemento>(
            """
            SELECT r.complemento_id, r.insumo_id, i.nombre AS insumo, i.unidad, r.cantidad, r.reemplaza_insumo_id, ir.nombre AS reemplaza
            FROM receta_complemento r JOIN insumo i ON i.id = r.insumo_id LEFT JOIN insumo ir ON ir.id = r.reemplaza_insumo_id ORDER BY i.nombre
            """)).ToLookup(l => l.ComplementoId);
        var productos = variantes.GroupBy(v => v.ProductoId).Select(g =>
        {
            var f = g.First();
            return new ProductoRecetaDto(f.ProductoId, f.Producto, f.Categoria, f.ProductoActivo,
                g.Select(v => new VarianteRecetaDto(v.VarianteId, v.Variante, v.Activa,
                    lineasVariante[v.VarianteId].Select(l => new LineaRecetaDto(l.InsumoId, l.Insumo, l.Unidad, l.Cantidad)).ToList())).ToList());
        }).ToList();
        return new RecetasDto(productos, complementos.Select(c => new ComplementoRecetaDto(c.ComplementoId, c.Nombre, c.Grupo, c.Activo,
            lineasComplemento[c.ComplementoId].Select(l => new LineaRecetaDto(l.InsumoId, l.Insumo, l.Unidad, l.Cantidad, l.ReemplazaInsumoId, l.Reemplaza))
                .ToList())).ToList(),
            (await listarInsumos()).Select(i => new InsumoRecetaDto(i.Id, i.Nombre, i.Categoria, i.Unidad, i.Activo)).ToList());
    }

    public async Task<bool> existeVariante(long varianteId) =>
        await escalar<long>("SELECT COUNT(*) FROM producto_variante WHERE id = @varianteId", new { varianteId }) > 0;

    public async Task<bool> existeComplemento(long complementoId) =>
        await escalar<long>("SELECT COUNT(*) FROM complemento WHERE id = @complementoId", new { complementoId }) > 0;

    public async Task reemplazarRecetaVariante(long varianteId, IReadOnlyList<LineaReceta> lineas)
    {
        await ejecutar("DELETE FROM receta_variante WHERE variante_id = @varianteId", new { varianteId });
        foreach (var l in lineas)
            await ejecutar("INSERT INTO receta_variante (variante_id, insumo_id, cantidad) VALUES (@varianteId, @InsumoId, @Cantidad)",
                new { varianteId, l.InsumoId, l.Cantidad });
    }

    public async Task reemplazarRecetaComplemento(long complementoId, IReadOnlyList<LineaRecetaComplemento> lineas)
    {
        await ejecutar("DELETE FROM receta_complemento WHERE complemento_id = @complementoId", new { complementoId });
        foreach (var l in lineas)
            await ejecutar(
                """
                INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
                VALUES (@complementoId, @InsumoId, @Cantidad, @ReemplazaInsumoId)
                """, new { complementoId, l.InsumoId, l.Cantidad, l.ReemplazaInsumoId });
    }

    public Task marcarDescontados(IReadOnlyCollection<long> itemIds) => itemIds.Count == 0 ? Task.CompletedTask :
        ejecutar("UPDATE pedido_item SET stock_descontado = 1 WHERE id IN @ids", new { ids = itemIds.ToArray() });

    public Task guardarCostoItem(long itemId, decimal? costoUnitario) =>
        ejecutar("UPDATE pedido_item SET costo_unitario = @costoUnitario WHERE id = @itemId", new { itemId, costoUnitario });

    public Task sumarDesecho(long itemId) => ejecutar("UPDATE pedido_item SET desechos = desechos + 1 WHERE id = @itemId", new { itemId });

    // ---------- Filas ----------

    private sealed class FilaExistencia
    {
        public long InsumoId { get; set; }
        public string Nombre { get; set; } = "";
        public string Categoria { get; set; } = "";
        public string Unidad { get; set; } = "";
        public decimal? CostoUnitario { get; set; }
        public bool Activo { get; set; }
        public decimal Cantidad { get; set; }
        public decimal Minimo { get; set; }
        public DateTime? ProximoVencimiento { get; set; }
        public long UsadoEnRecetas { get; set; }
    }

    private sealed class FilaCantidad
    {
        public decimal Cantidad { get; set; }
        public decimal Minimo { get; set; }
    }

    private sealed class FilaLote
    {
        public long Id { get; set; }
        public decimal Restante { get; set; }
    }

    private sealed class FilaLoteVence
    {
        public long Id { get; set; }
        public long InsumoId { get; set; }
        public string Insumo { get; set; } = "";
        public string Unidad { get; set; } = "";
        public decimal Restante { get; set; }
        public DateTime VenceEn { get; set; }
    }

    private sealed class FilaMovimiento
    {
        public long Id { get; set; }
        public long InsumoId { get; set; }
        public string Insumo { get; set; } = "";
        public string Unidad { get; set; } = "";
        public string Tipo { get; set; } = "";
        public decimal Cantidad { get; set; }
        public decimal ExistenciaDespues { get; set; }
        public int? PedidoNumero { get; set; }
        public long? OrdenId { get; set; }
        public string? Motivo { get; set; }
        public string? Usuario { get; set; }
        public DateTime CreadoEn { get; set; }
    }

    private sealed class FilaRecetaVariante
    {
        public long VarianteId { get; set; }
        public long InsumoId { get; set; }
        public decimal Cantidad { get; set; }
    }

    private sealed class FilaRecetaComplemento
    {
        public long ComplementoId { get; set; }
        public long InsumoId { get; set; }
        public decimal Cantidad { get; set; }
        public long? ReemplazaInsumoId { get; set; }
    }

    private sealed class FilaVariante
    {
        public long ProductoId { get; set; }
        public string Producto { get; set; } = "";
        public string Categoria { get; set; } = "";
        public bool ProductoActivo { get; set; }
        public long VarianteId { get; set; }
        public string Variante { get; set; } = "";
        public bool Activa { get; set; }
    }

    private sealed class FilaLineaVariante
    {
        public long VarianteId { get; set; }
        public long InsumoId { get; set; }
        public string Insumo { get; set; } = "";
        public string Unidad { get; set; } = "";
        public decimal Cantidad { get; set; }
    }

    private sealed class FilaComplemento
    {
        public long ComplementoId { get; set; }
        public string Nombre { get; set; } = "";
        public string Grupo { get; set; } = "";
        public bool Activo { get; set; }
    }

    private sealed class FilaLineaComplemento
    {
        public long ComplementoId { get; set; }
        public long InsumoId { get; set; }
        public string Insumo { get; set; } = "";
        public string Unidad { get; set; } = "";
        public decimal Cantidad { get; set; }
        public long? ReemplazaInsumoId { get; set; }
        public string? Reemplaza { get; set; }
    }
}
