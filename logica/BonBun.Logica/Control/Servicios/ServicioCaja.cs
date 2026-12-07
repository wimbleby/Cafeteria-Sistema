
namespace BonBun.Control.Servicios;

/// <summary>
/// Caja: turnos (apertura con fondo, cierre con arqueo), cobros con uno o
/// varios medios y en partes, anulación de cobros, ingresos y egresos de
/// efectivo, pedidos por cobrar y ticket no fiscal.
///
/// Reglas:
///  * Se cobra en un turno abierto de una caja de la sucursal del pedido.
///  * Nunca se cobra más que el saldo; en efectivo, lo que sobra de lo recibido es vuelto.
///  * Un cobro no se borra: se anula con motivo (supervisión) mientras el turno siga abierto.
///  * Al cerrar, se cuenta el efectivo sin ver el esperado; si hay diferencia, se explica.
///  * Nunca se guarda un número de tarjeta.
/// </summary>
public sealed class ServicioCaja
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloCaja cajas;
    private readonly modeloPedidos pedidos;
    private readonly modeloSucursales sucursales;
    private readonly modeloMesas mesas;
    private readonly ServicioPedidos servicioPedidos;
    private readonly modeloFidelizacion fidelizacion;
    private readonly modeloPromociones promociones;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioCaja(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloCaja cajas,
        modeloPedidos pedidos,
        modeloSucursales sucursales,
        modeloMesas mesas,
        ServicioPedidos servicioPedidos,
        modeloFidelizacion fidelizacion,
        modeloPromociones promociones,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.cajas = cajas;
        this.pedidos = pedidos;
        this.sucursales = sucursales;
        this.mesas = mesas;
        this.servicioPedidos = servicioPedidos;
        this.fidelizacion = fidelizacion;
        this.promociones = promociones;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoPagosPorCobro = 6;

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    private static bool MontoValido(decimal? monto, bool permiteCero = false) =>
        monto is { } m && (permiteCero ? m >= 0 : m > 0) && m <= ReglasCaja.MontoMaximo && decimal.Round(m, 2) == m;

    // =================================================================
    // Cajas
    // =================================================================

    public async Task<Resultado<IReadOnlyList<CajaDto>>> listarCajas(long sucursalId)
    {
        if (!VeSucursal(sucursalId) || await sucursales.obtenerPorId(sucursalId) is null)
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var abiertos = (await cajas.turnosAbiertos(sucursalId)).ToDictionary(t => t.CajaId);
        var resultado = new List<CajaDto>();
        foreach (var c in await cajas.listarCajas(sucursalId))
        {
            var turno = abiertos.GetValueOrDefault(c.Id);
            resultado.Add(new CajaDto(c.Id, c.SucursalId, c.Nombre, c.Activa, turno?.Id,
                turno is null ? null : await cajas.nombreUsuario(turno.AbiertoPorId), turno?.AbiertoEn));
        }
        return resultado;
    }

    public async Task<Resultado<CajaDto>> crearCaja(PeticionCaja p)
    {
        var nombre = p.Nombre?.Trim();
        if (string.IsNullOrEmpty(nombre) || nombre.Length > 40)
            return Error.Validacion(new ErroresValidacion().Agregar("nombre", "Poné un nombre (hasta 40 caracteres), por ejemplo \"Caja 2\"."));
        if (p.SucursalId is not { } sucursalId || !VeSucursal(sucursalId) || await sucursales.obtenerPorId(sucursalId) is null)
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        if (await cajas.existeCaja(sucursalId, nombre))
            return Error.Conflicto($"Ya hay una caja llamada \"{nombre}\".");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var caja = new Caja { SucursalId = sucursalId, Nombre = nombre, Activa = true };
        caja.Id = await cajas.insertarCaja(caja, Ahora);
        await auditor.registrar(AccionesAuditoria.CajaCreada, ResultadosAuditoria.Exito, "caja", caja.Id, detalle: new { nombre }, sucursalId: sucursalId);
        await tx.confirmar();
        return new CajaDto(caja.Id, sucursalId, nombre, true, null, null, null);
    }

    // =================================================================
    // Turnos
    // =================================================================

    public async Task<Resultado<TurnoDto>> abrirTurno(PeticionAbrirTurno p)
    {
        if (!MontoValido(p.FondoInicial, permiteCero: true))
            return Error.Validacion(new ErroresValidacion().Agregar("fondoInicial", "Indicá con cuánto efectivo arranca la caja (puede ser 0)."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var caja = p.CajaId is { } cajaId ? await cajas.obtenerCaja(cajaId, bloquearFila: true) : null;
        if (caja is null || !VeSucursal(caja.SucursalId)) return Error.NoEncontrado("No existe la caja o no es de tu sucursal.");
        if (!caja.Activa) return Error.Conflicto($"\"{caja.Nombre}\" está desactivada.");
        if (await cajas.turnoAbiertoDeCaja(caja.Id) is { } abierto)
            return Error.Conflicto($"\"{caja.Nombre}\" ya está abierta (la abrió {await cajas.nombreUsuario(abierto.AbiertoPorId)}).");

        var turno = new TurnoCaja
        {
            CajaId = caja.Id,
            SucursalId = caja.SucursalId,
            Estado = EstadosTurno.Abierto,
            FondoInicial = p.FondoInicial!.Value,
            AbiertoPorId = actor.UsuarioId!.Value,
            AbiertoEn = Ahora,
        };
        turno.Id = await cajas.insertarTurno(turno);
        await auditor.registrar(AccionesAuditoria.TurnoAbierto, ResultadosAuditoria.Exito, "turno_caja", turno.Id,
            detalle: new { caja = caja.Nombre, turno.FondoInicial }, sucursalId: caja.SucursalId);
        await tx.confirmar();
        return await armarTurno(turno);
    }

    public async Task<Resultado<TurnoDto>> obtenerTurno(long id)
    {
        var turno = await cajas.obtenerTurno(id);
        if (turno is null || !VeSucursal(turno.SucursalId)) return Error.NoEncontrado("No existe el turno.");
        return await armarTurno(turno);
    }

    public async Task<Resultado<Paginado<TurnoResumenDto>>> listarTurnos(long sucursalId, int? pagina, int? tamano)
    {
        if (!VeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var (p, t) = Paginacion.Normalizar(pagina, tamano);
        return await cajas.listarTurnos(sucursalId, p, t);
    }

    public async Task<Resultado<TurnoDto>> registrarMovimiento(long turnoId, PeticionMovimientoCaja p)
    {
        var tipo = p.Tipo?.Trim().ToUpperInvariant();
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        var errores = new ErroresValidacion()
            .AgregarSi(!TiposMovimientoCaja.EsValido(tipo), "tipo", "Elegí si es un ingreso o un egreso de efectivo.")
            .AgregarSi(!MontoValido(p.Monto), "monto", "Indicá un monto mayor a 0 (con hasta dos decimales).")
            .AgregarSi(motivo is null || motivo.Length > 200, "motivo", "Indicá el motivo (hasta 200 caracteres).");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var turno = await cajas.obtenerTurno(turnoId, bloquearFila: true);
        if (turno is null || !VeSucursal(turno.SucursalId)) return Error.NoEncontrado("No existe el turno.");
        if (turno.Estado != EstadosTurno.Abierto) return Error.Conflicto("La caja ya está cerrada.");
        if (tipo == TiposMovimientoCaja.Egreso)
        {
            var disponible = (await calcular(turno)).Esperado;
            if (p.Monto > disponible)
                return Error.Validacion(new ErroresValidacion().Agregar("monto",
                    $"En la caja debería haber {disponible:N2} en efectivo: no se puede sacar más que eso."));
        }
        var mov = new MovimientoCaja
        {
            TurnoId = turno.Id, Tipo = tipo!, Monto = p.Monto!.Value, Motivo = motivo!, CreadoPorId = actor.UsuarioId!.Value, CreadoEn = Ahora,
        };
        mov.Id = await cajas.insertarMovimiento(mov);
        await auditor.registrar(AccionesAuditoria.MovimientoCaja, ResultadosAuditoria.Exito, "turno_caja", turno.Id, motivo,
            new { mov.Tipo, mov.Monto }, sucursalId: turno.SucursalId);
        await tx.confirmar();
        return await armarTurno(turno);
    }

    /// <summary>Cierra el turno con el efectivo contado. Si no coincide con lo esperado, hay que explicar la diferencia.</summary>
    public async Task<Resultado<TurnoDto>> cerrarTurno(long turnoId, PeticionCerrarTurno p)
    {
        if (!MontoValido(p.EfectivoContado, permiteCero: true))
            return Error.Validacion(new ErroresValidacion().Agregar("efectivoContado", "Indicá cuánto efectivo contaste (puede ser 0)."));
        var observaciones = ReglasDatos.LimpiarOpcional(p.Observaciones);
        if (observaciones is { Length: > 300 })
            return Error.Validacion(new ErroresValidacion().Agregar("observaciones", "Las observaciones no pueden superar los 300 caracteres."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var turno = await cajas.obtenerTurno(turnoId, bloquearFila: true);
        if (turno is null || !VeSucursal(turno.SucursalId)) return Error.NoEncontrado("No existe el turno.");
        if (turno.Estado != EstadosTurno.Abierto) return Error.Conflicto("La caja ya estaba cerrada.");
        if (turno.AbiertoPorId != actor.UsuarioId && !actor.Tiene(Permisos.CajaSupervisar))
            return Error.Prohibido("Solo quien abrió la caja (o un encargado) la puede cerrar.");

        var calculo = await calcular(turno);
        var diferencia = ReglasCaja.Diferencia(p.EfectivoContado!.Value, calculo.Esperado);
        if (diferencia != 0 && observaciones is null)
            return Error.Validacion(new ErroresValidacion().Agregar("observaciones",
                $"El efectivo no coincide ({(diferencia > 0 ? "sobran" : "faltan")} {Math.Abs(diferencia):N2}). Volvé a contar o explicá la diferencia."));

        turno.Estado = EstadosTurno.Cerrado;
        turno.CerradoPorId = actor.UsuarioId;
        turno.CerradoEn = Ahora;
        turno.EfectivoEsperado = calculo.Esperado;
        turno.EfectivoContado = p.EfectivoContado;
        turno.Diferencia = diferencia;
        turno.Observaciones = observaciones;
        await cajas.cerrarTurno(turno);
        await auditor.registrar(AccionesAuditoria.TurnoCerrado, diferencia == 0 ? ResultadosAuditoria.Exito : ResultadosAuditoria.Fallo,
            "turno_caja", turno.Id, observaciones,
            new { esperado = calculo.Esperado, contado = p.EfectivoContado, diferencia, cobrado = calculo.TotalCobrado }, sucursalId: turno.SucursalId);
        await tx.confirmar();
        return await armarTurno(turno);
    }

    // =================================================================
    // Cobros
    // =================================================================

    public async Task<Resultado<PedidoDto>> cobrar(PeticionCobro p)
    {
        var lineas = p.Pagos ?? [];
        var errores = new ErroresValidacion()
            .AgregarSi(p.PedidoId is null, "pedidoId", "Falta el pedido.")
            .AgregarSi(p.TurnoId is null, "turnoId", "Elegí la caja abierta donde cobrás.")
            .AgregarSi(lineas.Count == 0, "pagos", "Indicá con qué paga.")
            .AgregarSi(lineas.Count > MaximoPagosPorCobro, "pagos", $"Se pueden combinar hasta {MaximoPagosPorCobro} medios por cobro.");
        foreach (var l in lineas)
        {
            var medio = l.Medio?.Trim().ToUpperInvariant();
            if (!MediosPago.EsValido(medio)) { errores.Agregar("pagos", "Hay un medio de pago que no existe."); continue; }
            if (!MontoValido(l.Monto)) errores.Agregar("pagos", $"{MediosPago.Nombre(medio!)}: el monto tiene que ser mayor a 0 (con hasta dos decimales).");
            if (l.Recibido is not null && medio != MediosPago.Efectivo)
                errores.Agregar("pagos", "\"Recibido\" es solo para efectivo.");
            if (l.Recibido is { } r && (r < (l.Monto ?? 0) || !MontoValido(r)))
                errores.Agregar("pagos", "Lo recibido en efectivo no puede ser menor que lo que se cobra.");
            if (!ReglasCaja.ReferenciaValida(l.Referencia))
                errores.Agregar("pagos", "La referencia es para el número de operación (hasta 60 caracteres). Nunca escribas el número de la tarjeta.");
        }
        if (errores.HayErrores) return Error.Validacion(errores);

        var usuarioId = actor.UsuarioId!.Value;
        if (p.ClaveIdempotencia is { } claveRepetida && await cajas.existePagoConClave(usuarioId, claveRepetida))
            return await servicioPedidos.obtener(p.PedidoId!.Value);

        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pedido = await pedidos.obtener(p.PedidoId!.Value, bloquearFila: true);
        if (pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el pedido.");
        if (pedido.Estado is EstadosPedido.Pendiente)
            return Error.Conflicto("Primero aceptá el pedido; después se cobra.");
        if (pedido.Estado is EstadosPedido.Cancelado or EstadosPedido.Rechazado or EstadosPedido.Entregado or EstadosPedido.Cerrado)
            return Error.Conflicto($"El pedido está {ServicioPedidos.NombreEstado(pedido.Estado)}: ya no se puede cobrar.");
        var turno = await cajas.obtenerTurno(p.TurnoId!.Value, bloquearFila: true);
        if (turno is null || turno.SucursalId != pedido.SucursalId) return Error.NoEncontrado("Esa caja no es de la sucursal del pedido.");
        if (turno.Estado != EstadosTurno.Abierto) return Error.Conflicto("Esa caja está cerrada: abrila para cobrar.");

        var saldo = ReglasCaja.Saldo(pedido.Total, pedido.Pagado);
        var aCobrar = lineas.Sum(l => l.Monto!.Value);
        if (saldo == 0) return Error.Conflicto("El pedido ya está cobrado.");
        if (aCobrar > saldo)
            return Error.Validacion(new ErroresValidacion().Agregar("pagos",
                $"Se está cobrando de más: el saldo es {saldo:N2}. En efectivo, poné lo que te dieron en \"recibido\" y se calcula el vuelto."));

        var primero = true;
        foreach (var l in lineas)
        {
            var medio = l.Medio!.Trim().ToUpperInvariant();
            await cajas.insertarPago(new Pago
            {
                PedidoId = pedido.Id,
                TurnoId = turno.Id,
                Medio = medio,
                Monto = l.Monto!.Value,
                Recibido = medio == MediosPago.Efectivo ? l.Recibido ?? l.Monto : null,
                Vuelto = medio == MediosPago.Efectivo ? ReglasCaja.Vuelto(l.Monto!.Value, l.Recibido) : 0,
                Referencia = ReglasDatos.LimpiarOpcional(l.Referencia),
                Estado = EstadosPago.Aprobado,
                // La clave va en el primer pago del cobro: alcanza para reconocer un reintento.
                ClaveIdempotencia = primero ? p.ClaveIdempotencia : null,
                CreadoPorId = usuarioId,
                CreadoEn = ahora,
            });
            primero = false;
        }
        var pagado = await cajas.totalAprobadoDePedido(pedido.Id);
        await pedidos.actualizarPagado(pedido.Id, pagado, ahora);
        await auditor.registrar(AccionesAuditoria.Cobro, ResultadosAuditoria.Exito, "pedido", pedido.Id,
            detalle: new { pedido.Numero, cobrado = aCobrar, medios = lineas.Select(l => l.Medio!.Trim().ToUpperInvariant()).ToList(), turno = turno.Id },
            sucursalId: pedido.SucursalId);
        await tx.confirmar();
        return await servicioPedidos.obtener(pedido.Id);
    }

    public async Task<Resultado<PedidoDto>> anularPago(long pagoId, PeticionAnularPago p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is null || motivo.Length > 200)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo (hasta 200 caracteres)."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var pago = await cajas.obtenerPago(pagoId, bloquearFila: true);
        var pedido = pago is null ? null : await pedidos.obtener(pago.PedidoId, bloquearFila: true);
        if (pago is null || pedido is null || !VeSucursal(pedido.SucursalId)) return Error.NoEncontrado("No existe el cobro.");
        if (pago.Estado != EstadosPago.Aprobado) return Error.Conflicto("Ese cobro ya estaba anulado.");
        var turno = await cajas.obtenerTurno(pago.TurnoId);
        if (turno?.Estado != EstadosTurno.Abierto)
            return Error.Conflicto("La caja de ese cobro ya cerró: registrá la devolución como egreso en la caja abierta.");
        if (pedido.Estado is EstadosPedido.Entregado or EstadosPedido.Cerrado)
            return Error.Conflicto("El pedido ya está terminado: registrá la devolución como egreso.");
        var ahora = Ahora;
        await cajas.anularPago(pago.Id, actor.UsuarioId!.Value, motivo, ahora);
        await pedidos.actualizarPagado(pedido.Id, await cajas.totalAprobadoDePedido(pedido.Id), ahora);
        await auditor.registrar(AccionesAuditoria.PagoAnulado, ResultadosAuditoria.Exito, "pago", pago.Id, motivo,
            new { pedido.Numero, pago.Medio, pago.Monto }, sucursalId: pedido.SucursalId);
        await tx.confirmar();
        return await servicioPedidos.obtener(pedido.Id);
    }

    public async Task<Resultado<IReadOnlyList<PorCobrarDto>>> porCobrar(long sucursalId)
    {
        if (!VeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        return Resultado<IReadOnlyList<PorCobrarDto>>.Ok(await cajas.listarPorCobrar(sucursalId));
    }

    // =================================================================
    // Ticket
    // =================================================================

    public const string LeyendaTicket = "Comprobante no válido como factura.";

    public async Task<Resultado<TicketDto>> ticket(long pedidoId)
    {
        var pedido = await pedidos.obtener(pedidoId);
        if (pedido is null) return Error.NoEncontrado("No existe el pedido.");
        var esPersonal = (actor.Tiene(Permisos.PedidosVer) || actor.Tiene(Permisos.CajaOperar)) && VeSucursal(pedido.SucursalId);
        if (!esPersonal && pedido.ClienteUsuarioId != actor.UsuarioId) return Error.NoEncontrado("No existe el pedido.");

        var sucursal = await sucursales.obtenerPorId(pedido.SucursalId);
        var items = (await pedidos.listarItems([pedido.Id])).Where(i => !i.Anulado).ToList();
        var pagos = (await cajas.listarPagosDePedido(pedido.Id)).Where(x => x.Estado == EstadosPago.Aprobado).ToList();
        var mesa = pedido.MesaId is { } mid ? await mesas.obtener(mid) : null;
        var lineas = items.Select(i => new TicketLineaDto(i.Cantidad,
            i.NombreProducto + (i.NombreVariante is "Único" or "Unidad" or "Porción" ? "" : $" ({i.NombreVariante})"),
            i.Complementos.Select(c => c.Precio > 0 ? $"{c.Nombre} +{c.Precio:N2}" : c.Nombre).ToList(), i.Subtotal)).ToList();
        var porMedio = pagos.GroupBy(x => x.Medio).Select(g => new TicketPagoDto(MediosPago.Nombre(g.Key), g.Sum(x => x.Monto))).ToList();
        return new TicketDto(sucursal?.Nombre ?? "Bon&Bun Coffee", sucursal?.Direccion, sucursal?.Ciudad, sucursal?.Telefono, pedido.Numero,
            pedido.CreadoEn, pedido.Canal, mesa?.Numero, pedido.NombreCliente, lineas, pedido.Subtotal, pedido.CostoEnvio, pedido.Total,
            porMedio, pedido.Pagado, ReglasCaja.Saldo(pedido.Total, pedido.Pagado), pagos.Sum(x => x.Vuelto), LeyendaTicket,
            (await fidelizacion.cuponesDePedido(pedido.Id)).Select(c => new TicketDescuentoDto(c.Nombre, c.Descuento ?? 0))
                .Concat((await promociones.dePedido(pedido.Id)).Where(x => x.Descuento > 0).Select(x => new TicketDescuentoDto(x.Nombre, x.Descuento)))
                .ToList(),
            pedido.PuntosGanados);
    }

    // =================================================================

    private sealed record Calculo(IReadOnlyList<TotalMedioDto> Totales, decimal TotalCobrado, decimal Ingresos, decimal Egresos, decimal Esperado,
        IReadOnlyList<PagoDto> Pagos, IReadOnlyList<MovimientoCajaDto> Movimientos);

    private async Task<Calculo> calcular(TurnoCaja turno)
    {
        var pagos = await cajas.listarPagosDeTurno(turno.Id);
        var movimientos = await cajas.listarMovimientos(turno.Id);
        var aprobados = pagos.Where(x => x.Estado == EstadosPago.Aprobado).ToList();
        var totales = MediosPago.Todos
            .Select(m => new TotalMedioDto(m, aprobados.Count(x => x.Medio == m), aprobados.Where(x => x.Medio == m).Sum(x => x.Monto)))
            .Where(t => t.Cantidad > 0).ToList();
        var ingresos = movimientos.Where(x => x.Tipo == TiposMovimientoCaja.Ingreso).Sum(x => x.Monto);
        var egresos = movimientos.Where(x => x.Tipo == TiposMovimientoCaja.Egreso).Sum(x => x.Monto);
        var efectivo = aprobados.Where(x => x.Medio == MediosPago.Efectivo).Sum(x => x.Monto);
        return new Calculo(totales, aprobados.Sum(x => x.Monto), ingresos, egresos,
            ReglasCaja.EfectivoEsperado(turno.FondoInicial, efectivo, ingresos, egresos), pagos, movimientos);
    }

    private async Task<TurnoDto> armarTurno(TurnoCaja turno)
    {
        var c = await calcular(turno);
        var caja = await cajas.obtenerCaja(turno.CajaId);
        var abierto = turno.Estado == EstadosTurno.Abierto;
        // Mientras está abierta, el esperado solo lo ve quien supervisa (el arqueo de quien cobra es a ciegas).
        var verEsperado = !abierto || actor.Tiene(Permisos.CajaSupervisar);
        return new TurnoDto(turno.Id, turno.CajaId, caja?.Nombre ?? "", turno.SucursalId, turno.Estado, turno.FondoInicial,
            await cajas.nombreUsuario(turno.AbiertoPorId), turno.AbiertoEn,
            turno.CerradoPorId is { } cp ? await cajas.nombreUsuario(cp) : null, turno.CerradoEn,
            c.Totales, c.TotalCobrado, c.Ingresos, c.Egresos,
            verEsperado ? (abierto ? c.Esperado : turno.EfectivoEsperado) : null, turno.EfectivoContado, turno.Diferencia, turno.Observaciones,
            c.Pagos, c.Movimientos, abierto ? (await cajas.listarPorCobrar(turno.SucursalId)).Count : 0);
    }
}
