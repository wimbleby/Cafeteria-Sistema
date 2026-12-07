
namespace BonBun.Modelo;

public sealed class modeloCaja : modeloBase
{
    private const string ColumnasTurno =
        """
        id, caja_id, sucursal_id, estado, fondo_inicial, abierto_por_id, abierto_en, cerrado_por_id, cerrado_en,
        efectivo_esperado, efectivo_contado, diferencia, observaciones
        """;

    // ---------- Cajas ----------

    public Task<IReadOnlyList<Caja>> listarCajas(long sucursalId) =>
        consultar<Caja>("SELECT id, sucursal_id, nombre, activa FROM caja WHERE sucursal_id = @sucursalId ORDER BY nombre", new { sucursalId });

    public Task<Caja?> obtenerCaja(long id, bool bloquearFila = false) =>
        consultarUno<Caja>($"SELECT id, sucursal_id, nombre, activa FROM caja WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<long> insertarCaja(Caja c, DateTime ahora) => insertar(
        "INSERT INTO caja (sucursal_id, nombre, activa, creado_en, actualizado_en) VALUES (@SucursalId, @Nombre, @Activa, @ahora, @ahora)",
        new { c.SucursalId, c.Nombre, c.Activa, ahora });

    public async Task<bool> existeCaja(long sucursalId, string nombre) =>
        await escalar<long>("SELECT COUNT(*) FROM caja WHERE sucursal_id = @sucursalId AND nombre = @nombre", new { sucursalId, nombre }) > 0;

    // ---------- Turnos ----------

    public Task<TurnoCaja?> obtenerTurno(long id, bool bloquearFila = false) =>
        consultarUno<TurnoCaja>($"SELECT {ColumnasTurno} FROM turno_caja WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<TurnoCaja?> turnoAbiertoDeCaja(long cajaId) =>
        consultarUno<TurnoCaja>($"SELECT {ColumnasTurno} FROM turno_caja WHERE caja_id = @cajaId AND estado = 'ABIERTO' LIMIT 1", new { cajaId });

    public Task<IReadOnlyList<TurnoCaja>> turnosAbiertos(long sucursalId) =>
        consultar<TurnoCaja>($"SELECT {ColumnasTurno} FROM turno_caja WHERE sucursal_id = @sucursalId AND estado = 'ABIERTO' ORDER BY abierto_en",
            new { sucursalId });

    public Task<long> insertarTurno(TurnoCaja t) => insertar(
        """
        INSERT INTO turno_caja (caja_id, sucursal_id, estado, fondo_inicial, abierto_por_id, abierto_en)
        VALUES (@CajaId, @SucursalId, @Estado, @FondoInicial, @AbiertoPorId, @AbiertoEn)
        """, t);

    public Task cerrarTurno(TurnoCaja t) => ejecutar(
        """
        UPDATE turno_caja SET estado = 'CERRADO', cerrado_por_id = @CerradoPorId, cerrado_en = @CerradoEn,
            efectivo_esperado = @EfectivoEsperado, efectivo_contado = @EfectivoContado, diferencia = @Diferencia, observaciones = @Observaciones
        WHERE id = @Id
        """, t);

    public async Task<Paginado<TurnoResumenDto>> listarTurnos(long sucursalId, int pagina, int tamano)
    {
        var total = await escalar<long>("SELECT COUNT(*) FROM turno_caja WHERE sucursal_id = @sucursalId", new { sucursalId });
        var filas = await consultar<FilaTurno>(
            """
            SELECT t.id, c.nombre AS caja, t.estado, CONCAT(u.nombre, ' ', u.apellido) AS abierto_por, t.abierto_en, t.cerrado_en, t.diferencia,
                   (SELECT COALESCE(SUM(p.monto), 0) FROM pago p WHERE p.turno_id = t.id AND p.estado = 'APROBADO') AS total_cobrado
            FROM turno_caja t JOIN caja c ON c.id = t.caja_id JOIN usuario u ON u.id = t.abierto_por_id
            WHERE t.sucursal_id = @sucursalId
            ORDER BY t.abierto_en DESC, t.id DESC
            LIMIT @tamano OFFSET @salto
            """, new { sucursalId, tamano, salto = (pagina - 1) * tamano });
        return new Paginado<TurnoResumenDto>(filas.Select(f => new TurnoResumenDto(f.Id, f.Caja, f.Estado, f.AbiertoPor, f.AbiertoEn, f.CerradoEn,
            f.TotalCobrado, f.Diferencia)).ToList(), pagina, tamano, (int)total);
    }

    // ---------- Pagos ----------

    public Task<long> insertarPago(Pago p) => insertar(
        """
        INSERT INTO pago (pedido_id, turno_id, medio, monto, recibido, vuelto, referencia, proveedor, estado, clave_idempotencia,
            creado_por_id, creado_en)
        VALUES (@PedidoId, @TurnoId, @Medio, @Monto, @Recibido, @Vuelto, @Referencia, @Proveedor, @Estado, @ClaveIdempotencia,
            @CreadoPorId, @CreadoEn)
        """, p);

    public Task<Pago?> obtenerPago(long id, bool bloquearFila = false) => consultarUno<Pago>(
        $"""
        SELECT id, pedido_id, turno_id, medio, monto, recibido, vuelto, referencia, proveedor, estado, clave_idempotencia,
               creado_por_id, creado_en, anulado_por_id, anulado_en, motivo_anulacion
        FROM pago WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}
        """, new { id });

    public async Task<bool> existePagoConClave(long creadoPorId, Guid clave) =>
        await escalar<long>("SELECT COUNT(*) FROM pago WHERE creado_por_id = @creadoPorId AND clave_idempotencia = @clave",
            new { creadoPorId, clave }) > 0;

    public Task anularPago(long id, long usuarioId, string motivo, DateTime ahora) => ejecutar(
        """
        UPDATE pago SET estado = 'ANULADO', anulado_por_id = @usuarioId, anulado_en = @ahora, motivo_anulacion = @motivo
        WHERE id = @id
        """, new { id, usuarioId, motivo, ahora });

    private const string ConsultaPagos =
        """
        SELECT p.id, p.pedido_id, pe.numero AS pedido_numero, p.medio, p.monto, p.recibido, p.vuelto, p.referencia, p.estado,
               CONCAT(u.nombre, ' ', u.apellido) AS usuario, p.creado_en, p.motivo_anulacion
        FROM pago p JOIN pedido pe ON pe.id = p.pedido_id JOIN usuario u ON u.id = p.creado_por_id
        """;

    public async Task<IReadOnlyList<PagoDto>> listarPagosDePedido(long pedidoId) =>
        (await consultar<FilaPago>($"{ConsultaPagos} WHERE p.pedido_id = @pedidoId ORDER BY p.creado_en, p.id", new { pedidoId }))
        .Select(f => f.ADto()).ToList();

    public async Task<IReadOnlyList<PagoDto>> listarPagosDeTurno(long turnoId) =>
        (await consultar<FilaPago>($"{ConsultaPagos} WHERE p.turno_id = @turnoId ORDER BY p.creado_en DESC, p.id DESC", new { turnoId }))
        .Select(f => f.ADto()).ToList();

    public Task<decimal> totalAprobadoDePedido(long pedidoId) =>
        escalar<decimal>("SELECT COALESCE(SUM(monto), 0) FROM pago WHERE pedido_id = @pedidoId AND estado = 'APROBADO'", new { pedidoId });

    // ---------- Movimientos ----------

    public Task<long> insertarMovimiento(MovimientoCaja m) => insertar(
        """
        INSERT INTO movimiento_caja (turno_id, tipo, monto, motivo, creado_por_id, creado_en)
        VALUES (@TurnoId, @Tipo, @Monto, @Motivo, @CreadoPorId, @CreadoEn)
        """, m);

    public async Task<IReadOnlyList<MovimientoCajaDto>> listarMovimientos(long turnoId) =>
        (await consultar<FilaMovimiento>(
            """
            SELECT m.id, m.tipo, m.monto, m.motivo, CONCAT(u.nombre, ' ', u.apellido) AS usuario, m.creado_en
            FROM movimiento_caja m JOIN usuario u ON u.id = m.creado_por_id
            WHERE m.turno_id = @turnoId ORDER BY m.creado_en DESC, m.id DESC
            """, new { turnoId }))
        .Select(f => new MovimientoCajaDto(f.Id, f.Tipo, f.Monto, f.Motivo, f.Usuario, f.CreadoEn)).ToList();

    // ---------- Por cobrar ----------

    public async Task<IReadOnlyList<PorCobrarDto>> listarPorCobrar(long sucursalId) =>
        (await consultar<FilaPorCobrar>(
            """
            SELECT pe.id AS pedido_id, pe.numero, pe.canal, pe.estado, pe.nombre_cliente AS nombre, m.numero AS mesa_numero,
                   pe.total, pe.pagado, pe.creado_en
            FROM pedido pe LEFT JOIN mesa m ON m.id = pe.mesa_id
            WHERE pe.sucursal_id = @sucursalId AND pe.pagado < pe.total
              AND pe.estado NOT IN ('PENDIENTE', 'CANCELADO', 'RECHAZADO', 'ENTREGADO', 'CERRADO')
            ORDER BY (pe.estado = 'CUENTA_PEDIDA') DESC, pe.creado_en
            """, new { sucursalId }))
        .Select(f => new PorCobrarDto(f.PedidoId, f.Numero, f.Canal, f.Estado, f.Nombre, f.MesaNumero, f.Total, f.Pagado,
            ReglasCaja.Saldo(f.Total, f.Pagado), f.CreadoEn)).ToList();

    public Task<string?> nombreUsuario(long usuarioId) =>
        consultarUno<string>("SELECT CONCAT(nombre, ' ', apellido) FROM usuario WHERE id = @usuarioId", new { usuarioId });

    // ---------- Filas ----------

    private sealed class FilaTurno
    {
        public long Id { get; set; }
        public string Caja { get; set; } = "";
        public string Estado { get; set; } = "";
        public string? AbiertoPor { get; set; }
        public DateTime AbiertoEn { get; set; }
        public DateTime? CerradoEn { get; set; }
        public decimal? Diferencia { get; set; }
        public decimal TotalCobrado { get; set; }
    }

    private sealed class FilaPago
    {
        public long Id { get; set; }
        public long PedidoId { get; set; }
        public int PedidoNumero { get; set; }
        public string Medio { get; set; } = "";
        public decimal Monto { get; set; }
        public decimal? Recibido { get; set; }
        public decimal Vuelto { get; set; }
        public string? Referencia { get; set; }
        public string Estado { get; set; } = "";
        public string? Usuario { get; set; }
        public DateTime CreadoEn { get; set; }
        public string? MotivoAnulacion { get; set; }

        public PagoDto ADto() => new(Id, PedidoId, PedidoNumero, Medio, Monto, Recibido, Vuelto, Referencia, Estado, Usuario, CreadoEn, MotivoAnulacion);
    }

    private sealed class FilaMovimiento
    {
        public long Id { get; set; }
        public string Tipo { get; set; } = "";
        public decimal Monto { get; set; }
        public string Motivo { get; set; } = "";
        public string? Usuario { get; set; }
        public DateTime CreadoEn { get; set; }
    }

    private sealed class FilaPorCobrar
    {
        public long PedidoId { get; set; }
        public int Numero { get; set; }
        public string Canal { get; set; } = "";
        public string Estado { get; set; } = "";
        public string? Nombre { get; set; }
        public int? MesaNumero { get; set; }
        public decimal Total { get; set; }
        public decimal Pagado { get; set; }
        public DateTime CreadoEn { get; set; }
    }
}
