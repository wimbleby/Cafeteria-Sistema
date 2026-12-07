
namespace BonBun.Modelo;

public sealed class modeloFidelizacion : modeloBase
{
    // =================================================================
    // Programa
    // =================================================================

    public async Task<ProgramaFidelizacion> obtenerPrograma() =>
        (await consultarUno<ProgramaFidelizacion>(
            """
            SELECT pesos_por_punto, meses_vigencia, premium_compras, premium_dias, premium_meses, cumpleanos_puntos, cumpleanos_dias,
                   cupon_dias, activo, actualizado_en
            FROM programa_fidelizacion WHERE id = 1
            """))!;

    public Task guardarPrograma(ProgramaFidelizacion p, long? usuarioId, DateTime ahora) => ejecutar(
        """
        UPDATE programa_fidelizacion SET pesos_por_punto = @PesosPorPunto, meses_vigencia = @MesesVigencia, premium_compras = @PremiumCompras,
            premium_dias = @PremiumDias, premium_meses = @PremiumMeses, cumpleanos_puntos = @CumpleanosPuntos, cumpleanos_dias = @CumpleanosDias,
            cupon_dias = @CuponDias, activo = @Activo, actualizado_en = @ahora, actualizado_por_id = @usuarioId
        WHERE id = 1
        """, new { p.PesosPorPunto, p.MesesVigencia, p.PremiumCompras, p.PremiumDias, p.PremiumMeses, p.CumpleanosPuntos, p.CumpleanosDias,
            p.CuponDias, p.Activo, ahora, usuarioId });

    // =================================================================
    // Cuentas
    // =================================================================

    private const string ColumnasCuenta =
        "usuario_id, codigo, premium_desde, premium_hasta, premium_origen, premium_automatico_bloqueado, ultimo_cumpleanos, creado_en, actualizado_en";

    public Task<CuentaFidelizacion?> obtenerCuenta(long usuarioId, bool bloquearFila = false) =>
        consultarUno<CuentaFidelizacion>($"SELECT {ColumnasCuenta} FROM cuenta_fidelizacion WHERE usuario_id = @usuarioId{(bloquearFila ? " FOR UPDATE" : "")}",
            new { usuarioId });

    public Task<CuentaFidelizacion?> obtenerCuentaPorCodigo(string codigo) =>
        consultarUno<CuentaFidelizacion>($"SELECT {ColumnasCuenta} FROM cuenta_fidelizacion WHERE codigo = @codigo", new { codigo });

    public Task insertarCuenta(CuentaFidelizacion c) => ejecutar(
        """
        INSERT INTO cuenta_fidelizacion (usuario_id, codigo, premium_automatico_bloqueado, creado_en, actualizado_en)
        VALUES (@UsuarioId, @Codigo, 0, @CreadoEn, @ActualizadoEn)
        """, c);

    public Task actualizarPremium(CuentaFidelizacion c, DateTime ahora) => ejecutar(
        """
        UPDATE cuenta_fidelizacion SET premium_desde = @PremiumDesde, premium_hasta = @PremiumHasta, premium_origen = @PremiumOrigen,
            premium_automatico_bloqueado = @PremiumAutomaticoBloqueado, actualizado_en = @ahora
        WHERE usuario_id = @UsuarioId
        """, new { c.UsuarioId, c.PremiumDesde, PremiumHasta = c.PremiumHasta?.Date, c.PremiumOrigen, c.PremiumAutomaticoBloqueado, ahora });

    public Task marcarCumpleanos(long usuarioId, int anio, DateTime ahora) => ejecutar(
        "UPDATE cuenta_fidelizacion SET ultimo_cumpleanos = @anio, actualizado_en = @ahora WHERE usuario_id = @usuarioId",
        new { usuarioId, anio, ahora });

    private const string ConsultaCliente =
        """
        SELECT u.id AS usuario_id, CONCAT(u.nombre, ' ', u.apellido) AS nombre, c.apodo, u.email, c.fecha_nacimiento
        FROM usuario u JOIN cliente c ON c.usuario_id = u.id
        WHERE u.tipo_cuenta = 'CLIENTE' AND u.activo = 1
        """;

    public async Task<DatosClientePrograma?> datosCliente(long usuarioId) =>
        (await consultarUno<FilaCliente>(ConsultaCliente + " AND u.id = @usuarioId", new { usuarioId }))?.ADatos();

    public async Task<IReadOnlyList<DatosClientePrograma>> buscarClientes(string texto, int limite) =>
        (await consultar<FilaCliente>(ConsultaCliente +
            """
             AND (CONCAT(u.nombre, ' ', u.apellido) LIKE @patron OR u.email LIKE @patron OR c.apodo LIKE @patron
                  OR EXISTS (SELECT 1 FROM cuenta_fidelizacion f WHERE f.usuario_id = u.id AND f.codigo = @codigo))
            ORDER BY u.nombre, u.apellido LIMIT @limite
            """, new { patron = patronContiene(texto), codigo = ReglasFidelizacion.NormalizarCodigo(texto), limite }))
        .Select(f => f.ADatos()).ToList();

    // =================================================================
    // Puntos
    // =================================================================

    public async Task<IReadOnlyList<LotePuntos>> listarLotes(long usuarioId) =>
        (await consultar<FilaLote>("SELECT id, restante, vence_en FROM lote_puntos WHERE usuario_id = @usuarioId AND restante > 0", new { usuarioId }))
        .Select(f => new LotePuntos(f.Id, f.Restante, DateOnly.FromDateTime(f.VenceEn))).ToList();

    public Task<long> insertarMovimiento(long usuarioId, string tipo, int puntos, int saldoDespues, long? pedidoId, long? cuponId,
        string? motivo, long? registradoPor, DateTime ahora) => insertar(
        """
        INSERT INTO movimiento_puntos (usuario_id, tipo, puntos, saldo_despues, pedido_id, cupon_id, motivo, registrado_por, creado_en)
        VALUES (@usuarioId, @tipo, @puntos, @saldoDespues, @pedidoId, @cuponId, @motivo, @registradoPor, @ahora)
        """, new { usuarioId, tipo, puntos, saldoDespues, pedidoId, cuponId, motivo, registradoPor, ahora });

    public Task insertarLote(long usuarioId, long movimientoId, int puntos, DateTime venceEn) => ejecutar(
        "INSERT INTO lote_puntos (usuario_id, movimiento_id, puntos, restante, vence_en) VALUES (@usuarioId, @movimientoId, @puntos, @puntos, @venceEn)",
        new { usuarioId, movimientoId, puntos, venceEn = venceEn.Date });

    public Task sumarALote(long loteId, int puntos) =>
        ejecutar("UPDATE lote_puntos SET restante = restante + @puntos WHERE id = @loteId", new { loteId, puntos });

    public async Task<int> vaciarLotesVencidos(long usuarioId, DateTime hoy)
    {
        var perdidos = await escalar<long?>(
            "SELECT SUM(restante) FROM lote_puntos WHERE usuario_id = @usuarioId AND restante > 0 AND vence_en < @hoy",
            new { usuarioId, hoy = hoy.Date }) ?? 0;
        if (perdidos > 0)
            await ejecutar("UPDATE lote_puntos SET restante = 0 WHERE usuario_id = @usuarioId AND restante > 0 AND vence_en < @hoy",
                new { usuarioId, hoy = hoy.Date });
        return (int)perdidos;
    }

    public Task insertarCuponLote(long cuponId, long loteId, int puntos) => ejecutar(
        "INSERT INTO cupon_lote (cupon_id, lote_id, puntos) VALUES (@cuponId, @loteId, @puntos)", new { cuponId, loteId, puntos });

    public async Task<IReadOnlyList<(long LoteId, int Puntos, DateTime VenceEn)>> lotesDeCupon(long cuponId) =>
        (await consultar<FilaCuponLote>(
            "SELECT cl.lote_id, cl.puntos, l.vence_en FROM cupon_lote cl JOIN lote_puntos l ON l.id = cl.lote_id WHERE cl.cupon_id = @cuponId",
            new { cuponId })).Select(f => (f.LoteId, f.Puntos, f.VenceEn)).ToList();

    public async Task<IReadOnlyList<MovimientoPuntosDto>> listarMovimientos(long usuarioId, int limite) =>
        (await consultar<FilaMovimiento>(
            """
            SELECT m.id, m.tipo, m.puntos, m.saldo_despues, p.numero AS pedido_numero, c.nombre AS cupon, m.motivo, m.creado_en
            FROM movimiento_puntos m LEFT JOIN pedido p ON p.id = m.pedido_id LEFT JOIN cupon c ON c.id = m.cupon_id
            WHERE m.usuario_id = @usuarioId ORDER BY m.id DESC LIMIT @limite
            """, new { usuarioId, limite }))
        .Select(f => new MovimientoPuntosDto(f.Id, f.Tipo, f.Puntos, f.SaldoDespues, f.PedidoNumero, f.Cupon, f.Motivo, f.CreadoEn)).ToList();

    public async Task<int> contarCompras(long usuarioId, DateTime desde) => (int)await escalar<long>(
        "SELECT COUNT(*) FROM pedido WHERE cliente_usuario_id = @usuarioId AND puntos_ganados > 0 AND cerrado_en >= @desde",
        new { usuarioId, desde });

    // =================================================================
    // Recompensas
    // =================================================================

    private const string ColumnasRecompensa =
        "r.id, r.nombre, r.descripcion, r.tipo, r.puntos, r.variante_id, r.porcentaje, r.tope, r.stock, r.solo_premium, r.regalo_cumpleanos, r.activa, r.orden";

    public async Task<IReadOnlyList<(Recompensa Recompensa, string? Producto)>> listarRecompensas() =>
        (await consultar<FilaRecompensa>(
            $"""
            SELECT {ColumnasRecompensa}, CONCAT(p.nombre, ' (', v.nombre, ')') AS producto
            FROM recompensa r LEFT JOIN producto_variante v ON v.id = r.variante_id LEFT JOIN producto p ON p.id = v.producto_id
            ORDER BY r.activa DESC, r.orden, r.puntos, r.nombre
            """)).Select(f => (f.ARecompensa(), f.Producto)).ToList();

    public async Task<Recompensa?> obtenerRecompensa(long id, bool bloquearFila = false) =>
        (await consultarUno<FilaRecompensa>($"SELECT {ColumnasRecompensa}, NULL AS producto FROM recompensa r WHERE r.id = @id{(bloquearFila ? " FOR UPDATE" : "")}",
            new { id }))?.ARecompensa();

    public async Task<bool> existeRecompensa(string nombre, long? excepto = null) =>
        await escalar<long>("SELECT COUNT(*) FROM recompensa WHERE nombre = @nombre AND (@excepto IS NULL OR id <> @excepto)", new { nombre, excepto }) > 0;

    public Task<long> insertarRecompensa(Recompensa r, DateTime ahora) => insertar(
        """
        INSERT INTO recompensa (nombre, descripcion, tipo, puntos, variante_id, porcentaje, tope, stock, solo_premium, regalo_cumpleanos, activa, orden,
            creado_en, actualizado_en)
        VALUES (@Nombre, @Descripcion, @Tipo, @Puntos, @VarianteId, @Porcentaje, @Tope, @Stock, @SoloPremium, @RegaloCumpleanos, @Activa, @Orden,
            @ahora, @ahora)
        """, new { r.Nombre, r.Descripcion, r.Tipo, r.Puntos, r.VarianteId, r.Porcentaje, r.Tope, r.Stock, r.SoloPremium, r.RegaloCumpleanos, r.Activa,
            r.Orden, ahora });

    public Task actualizarRecompensa(Recompensa r, DateTime ahora) => ejecutar(
        """
        UPDATE recompensa SET nombre = @Nombre, descripcion = @Descripcion, tipo = @Tipo, puntos = @Puntos, variante_id = @VarianteId,
            porcentaje = @Porcentaje, tope = @Tope, stock = @Stock, solo_premium = @SoloPremium, regalo_cumpleanos = @RegaloCumpleanos,
            activa = @Activa, orden = @Orden, actualizado_en = @ahora
        WHERE id = @Id
        """, new { r.Id, r.Nombre, r.Descripcion, r.Tipo, r.Puntos, r.VarianteId, r.Porcentaje, r.Tope, r.Stock, r.SoloPremium, r.RegaloCumpleanos,
            r.Activa, r.Orden, ahora });

    public Task cambiarStock(long recompensaId, int diferencia) => ejecutar(
        "UPDATE recompensa SET stock = stock + @diferencia WHERE id = @recompensaId AND stock IS NOT NULL", new { recompensaId, diferencia });

    public Task<string?> nombreVariante(long varianteId) => consultarUno<string>(
        "SELECT CONCAT(p.nombre, ' (', v.nombre, ')') FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE v.id = @varianteId",
        new { varianteId });

    // =================================================================
    // Cupones
    // =================================================================

    private const string ColumnasCupon =
        """
        c.id, c.codigo, c.usuario_id, c.recompensa_id, c.nombre, c.tipo, c.variante_id, c.porcentaje, c.tope, c.puntos, c.origen, c.estado, c.vence_en,
        c.pedido_id, c.descuento, c.sucursal_id, c.usado_en, c.usado_por_id, c.motivo_anulacion, c.creado_en, c.actualizado_en
        """;

    public Task<long> insertarCupon(Cupon c) => insertar(
        """
        INSERT INTO cupon (codigo, usuario_id, recompensa_id, nombre, tipo, variante_id, porcentaje, tope, puntos, origen, estado, vence_en,
            creado_en, actualizado_en)
        VALUES (@Codigo, @UsuarioId, @RecompensaId, @Nombre, @Tipo, @VarianteId, @Porcentaje, @Tope, @Puntos, @Origen, @Estado, @VenceEn,
            @CreadoEn, @ActualizadoEn)
        """, new { c.Codigo, c.UsuarioId, c.RecompensaId, c.Nombre, c.Tipo, c.VarianteId, c.Porcentaje, c.Tope, c.Puntos, c.Origen, c.Estado,
            VenceEn = c.VenceEn.Date, c.CreadoEn, c.ActualizadoEn });

    public Task<Cupon?> obtenerCupon(long id, bool bloquearFila = false) =>
        consultarUno<Cupon>($"SELECT {ColumnasCupon} FROM cupon c WHERE c.id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<Cupon?> obtenerCuponPorCodigo(string codigo, bool bloquearFila = false) =>
        consultarUno<Cupon>($"SELECT {ColumnasCupon} FROM cupon c WHERE c.codigo = @codigo{(bloquearFila ? " FOR UPDATE" : "")}", new { codigo });

    public async Task<IReadOnlyList<CuponConDatos>> listarCupones(long usuarioId, bool soloDisponibles, int limite)
    {
        var cupones = await consultar<Cupon>(
            $"""
            SELECT {ColumnasCupon} FROM cupon c
            WHERE c.usuario_id = @usuarioId AND (@soloDisponibles = 0 OR c.estado = 'DISPONIBLE')
            ORDER BY (c.estado = 'DISPONIBLE') DESC, c.vence_en, c.id DESC LIMIT @limite
            """, new { usuarioId, soloDisponibles, limite });
        return await conDatos(cupones);
    }

    private async Task<IReadOnlyList<CuponConDatos>> conDatos(IReadOnlyList<Cupon> cupones)
    {
        if (cupones.Count == 0) return [];
        var pedidoIds = cupones.Where(c => c.PedidoId is not null).Select(c => c.PedidoId!.Value).Distinct().ToArray();
        var numeros = pedidoIds.Length == 0 ? new Dictionary<long, int>()
            : (await consultar<(long Id, int Numero)>("SELECT id, numero FROM pedido WHERE id IN @pedidoIds", new { pedidoIds })).ToDictionary(x => x.Id, x => x.Numero);
        var varianteIds = cupones.Where(c => c.VarianteId is not null).Select(c => c.VarianteId!.Value).Distinct().ToArray();
        var productos = varianteIds.Length == 0 ? new Dictionary<long, string>()
            : (await consultar<(long Id, string Nombre)>(
                "SELECT v.id, CONCAT(p.nombre, ' (', v.nombre, ')') FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE v.id IN @varianteIds",
                new { varianteIds })).ToDictionary(x => x.Id, x => x.Nombre);
        return cupones.Select(c => new CuponConDatos(c,
            c.PedidoId is { } p && numeros.TryGetValue(p, out var n) ? n : null,
            c.VarianteId is { } v && productos.TryGetValue(v, out var nombre) ? nombre : null)).ToList();
    }

    public Task<IReadOnlyList<Cupon>> cuponesDePedido(long pedidoId) =>
        consultar<Cupon>($"SELECT {ColumnasCupon} FROM cupon c WHERE c.pedido_id = @pedidoId AND c.estado = 'USADO' ORDER BY c.id", new { pedidoId });

    public Task actualizarCupon(Cupon c) => ejecutar(
        """
        UPDATE cupon SET estado = @Estado, pedido_id = @PedidoId, descuento = @Descuento, sucursal_id = @SucursalId, usado_en = @UsadoEn,
            usado_por_id = @UsadoPorId, motivo_anulacion = @MotivoAnulacion, actualizado_en = @ActualizadoEn
        WHERE id = @Id
        """, c);

    public Task vencerCupones(long usuarioId, DateTime hoy) => ejecutar(
        "UPDATE cupon SET estado = 'VENCIDO', actualizado_en = UTC_TIMESTAMP(3) WHERE usuario_id = @usuarioId AND estado = 'DISPONIBLE' AND vence_en < @hoy",
        new { usuarioId, hoy = hoy.Date });

    // =================================================================
    // Pedido
    // =================================================================

    public Task marcarPuntosPedido(long pedidoId, int puntos) =>
        ejecutar("UPDATE pedido SET puntos_ganados = @puntos WHERE id = @pedidoId", new { pedidoId, puntos });

    public Task asignarClientePedido(long pedidoId, long? usuarioId, string? nombreCliente, DateTime ahora) => ejecutar(
        """
        UPDATE pedido SET cliente_usuario_id = @usuarioId, nombre_cliente = COALESCE(nombre_cliente, @nombreCliente), actualizado_en = @ahora
        WHERE id = @pedidoId
        """, new { pedidoId, usuarioId, nombreCliente, ahora });

    public Task actualizarImportesPedido(long pedidoId, decimal subtotal, decimal descuento, decimal total, DateTime ahora) => ejecutar(
        "UPDATE pedido SET subtotal = @subtotal, descuento = @descuento, total = @total, actualizado_en = @ahora WHERE id = @pedidoId",
        new { pedidoId, subtotal, descuento, total, ahora });

    // =================================================================

    private sealed class FilaCliente
    {
        public long UsuarioId { get; set; }
        public string Nombre { get; set; } = "";
        public string? Apodo { get; set; }
        public string Email { get; set; } = "";
        public DateTime? FechaNacimiento { get; set; }
        public DatosClientePrograma ADatos() => new(UsuarioId, Nombre, Apodo, Email, FechaNacimiento);
    }

    private sealed class FilaLote
    {
        public long Id { get; set; }
        public int Restante { get; set; }
        public DateTime VenceEn { get; set; }
    }

    private sealed class FilaCuponLote
    {
        public long LoteId { get; set; }
        public int Puntos { get; set; }
        public DateTime VenceEn { get; set; }
    }

    private sealed class FilaMovimiento
    {
        public long Id { get; set; }
        public string Tipo { get; set; } = "";
        public int Puntos { get; set; }
        public int SaldoDespues { get; set; }
        public int? PedidoNumero { get; set; }
        public string? Cupon { get; set; }
        public string? Motivo { get; set; }
        public DateTime CreadoEn { get; set; }
    }

    private sealed class FilaRecompensa
    {
        public long Id { get; set; }
        public string Nombre { get; set; } = "";
        public string? Descripcion { get; set; }
        public string Tipo { get; set; } = "";
        public int Puntos { get; set; }
        public long? VarianteId { get; set; }
        public decimal? Porcentaje { get; set; }
        public decimal? Tope { get; set; }
        public int? Stock { get; set; }
        public bool SoloPremium { get; set; }
        public bool RegaloCumpleanos { get; set; }
        public bool Activa { get; set; }
        public int Orden { get; set; }
        public string? Producto { get; set; }

        public Recompensa ARecompensa() => new()
        {
            Id = Id, Nombre = Nombre, Descripcion = Descripcion, Tipo = Tipo, Puntos = Puntos, VarianteId = VarianteId, Porcentaje = Porcentaje,
            Tope = Tope, Stock = Stock, SoloPremium = SoloPremium, RegaloCumpleanos = RegaloCumpleanos, Activa = Activa, Orden = Orden,
        };
    }
}
