
namespace BonBun.Control.Servicios;

/// <summary>
/// "Mi jornada" ("jornada.propia"): el empleado ve sus turnos publicados, registra su
/// entrada, sus descansos y su salida (la hora la pone el servidor, no el dispositivo),
/// informa su disponibilidad y hace solicitudes. No ve datos laborales de compañeros
/// (solo sus nombres, para pedir un reemplazo) ni puede editar registros pasados:
/// para eso pide una corrección.
/// </summary>
public sealed class ServicioJornada
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloTurnos repo;
    private readonly HerramientasPersonal h;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;

    // Constructores
    public ServicioJornada(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloTurnos repo,
        HerramientasPersonal h,
        Auditor auditor,
        ContextoUsuario actor)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repo = repo;
        this.h = h;
        this.auditor = auditor;
        this.actor = actor;
    }

    private async Task<Resultado<EmpleadoLaboral>> yo()
    {
        if (actor.UsuarioId is not { } u || await repo.empleadoDeUsuario(u) is not { } e)
            return Error.NoEncontrado("Tu cuenta no tiene legajo de empleado.");
        return e;
    }

    // =================================================================
    // Consultar
    // =================================================================

    public async Task<Resultado<MiJornadaDto>> obtener()
    {
        var r = await yo();
        if (!r.Exito) return r.Error!;
        var e = r.Valor!;
        var hoy = h.Hoy;
        var lunes = ReglasTurnos.InicioSemana(hoy);

        var turnos = (await repo.listarTurnos(null, e.Id, lunes.ToDateTime(TimeOnly.MinValue), lunes.AddDays(21).ToDateTime(TimeOnly.MinValue)))
            .Where(t => EstadosTurnoTrabajo.Publicado(t.Estado)).ToList();
        var turnosDto = await h.turnos(turnos);
        var recientes = await h.filas(null, e.Id, hoy.AddDays(-14), hoy);
        recientes.Reverse();
        var solicitudes = await h.solicitudes(await repo.listarSolicitudes(null, e.Id, null, 20));
        var disponibilidad = (await repo.listarDisponibilidad([e.Id])).Select(HerramientasPersonal.Franja).ToList();

        var companeros = new List<CompaneroDto>();
        if (e.SucursalId is { } sucursal)
            companeros = (await repo.listarEmpleados(sucursal))
                .Where(x => x.Id != e.Id && x.EstadoLaboral == EstadosLaborales.Activo && x.UsuarioActivo)
                .Select(x => new CompaneroDto(x.Id, x.Nombre, x.Puesto)).ToList();

        // Horas del mes.
        var primero = new DateOnly(hoy.Year, hoy.Month, 1);
        var delMes = await h.filas(null, e.Id, primero, primero.AddMonths(1).AddDays(-1));
        return new MiJornadaDto(e.Id, e.Nombre, e.Puesto, e.SucursalId, await this.hoy(e), turnosDto, recientes, solicitudes,
            disponibilidad, companeros, delMes.Sum(f => f.MinutosTrabajados ?? 0), delMes.Sum(f => f.MinutosProgramados));
    }

    /// <summary>El turno en el que se puede registrar la entrada ahora (con la anticipación configurada).</summary>
    private async Task<(TurnoTrabajo? Actual, TurnoTrabajo? Proximo)> turnosDeAhora(long empleadoId)
    {
        var p = await h.parametros();
        var ahora = h.AhoraLocal;
        var candidatos = (await repo.turnosDelEmpleado(empleadoId, ahora.AddHours(-16), ahora.AddDays(8)))
            .Where(t => EstadosTurnoTrabajo.Trabajable(t.Estado)).ToList();
        var conAsistencia = (await repo.asistenciasDeTurnos(candidatos.Select(t => t.Id).ToList())).Select(a => a.TurnoId).ToHashSet();
        candidatos = candidatos.Where(t => !conAsistencia.Contains(t.Id)).ToList();
        var actual = candidatos.Where(t => t.Inicio.AddMinutes(-p.EntradaAnticipadaMinutos) <= ahora && ahora < t.Fin)
            .OrderBy(t => t.Inicio).FirstOrDefault();
        var proximo = candidatos.Where(t => t.Inicio > ahora && t.Id != actual?.Id).OrderBy(t => t.Inicio).FirstOrDefault();
        return (actual, proximo);
    }

    private async Task<HoyDto> hoy(EmpleadoLaboral e)
    {
        var ahora = h.AhoraLocal;
        var p = await h.parametros();
        var abierta = await repo.asistenciaAbierta(e.Id);
        if (abierta is not null)
        {
            var t = abierta.TurnoId is { } id ? await repo.obtenerTurno(id) : null;
            var descansos = await repo.listarDescansos([abierta.Id]);
            var enDescanso = descansos.FirstOrDefault(d => d.Fin is null);
            var resumen = HerramientasPersonal.Resumen(abierta, t, descansos);
            var mensaje = enDescanso is not null
                ? $"En descanso desde las {HerramientasPersonal.ALocal(enDescanso.Inicio):HH:mm}."
                : $"Entraste a las {resumen!.Entrada:HH:mm}" + (t is null ? " (sin turno programado)." : $". Tu turno termina a las {t.Fin:HH:mm}.");
            return new HoyDto(enDescanso is null ? "EN_TURNO" : "EN_DESCANSO", mensaje,
                t is null ? null : HerramientasPersonal.Turno(t, [], resumen), resumen,
                enDescanso is null ? null : HerramientasPersonal.ALocal(enDescanso.Inicio),
                false, false, true, true, ahora);
        }
        var (actual, proximo) = await turnosDeAhora(e.Id);
        if (actual is not null)
        {
            var tarde = ReglasTurnos.MinutosTarde(actual.Inicio, ahora, p.ToleranciaTardeMinutos);
            var mensaje = $"Tu turno de hoy: {actual.Inicio:HH:mm} a {actual.Fin:HH:mm} ({actual.Puesto})." +
                (tarde > 0 ? $" Vas {ReglasTurnos.Horas(tarde)} tarde." : "");
            return new HoyDto("PUEDE_ENTRAR", mensaje, HerramientasPersonal.Turno(actual, [], null), null, null, true, false, false, false, ahora);
        }
        if (proximo is not null)
            return new HoyDto("PROXIMO", $"Tu próximo turno: {HerramientasPersonal.DescribirTurno(proximo)}.",
                HerramientasPersonal.Turno(proximo, [], null), null, null, true, true, false, false, ahora);
        return new HoyDto("LIBRE", "No tenés turnos próximos publicados.", null, null, null, true, true, false, false, ahora);
    }

    // =================================================================
    // Fichaje
    // =================================================================

    public async Task<Resultado<MiJornadaDto>> entrada(PeticionFichaje p)
    {
        await using (var tx = await unidadDeTrabajo.iniciarTransaccion())
        {
            var r = await yo();
            if (!r.Exito) return r.Error!;
            var e = r.Valor!;
            if (await repo.asistenciaAbierta(e.Id) is { } abierta)
                return Error.Conflicto($"Ya registraste tu entrada a las {HerramientasPersonal.ALocal(abierta.Entrada):HH:mm}.");
            var (actual, _) = await turnosDeAhora(e.Id);
            var motivo = HerramientasPersonal.LimpiarTexto(p.Motivo, 255);
            long sucursalId;
            if (actual is not null) sucursalId = actual.SucursalId;
            else
            {
                // Sin turno: se registra igual, pero el motivo es obligatorio y las horas quedan para revisar.
                if (motivo is null)
                    return Error.Validacion(new ErroresValidacion().Agregar("motivo", "No tenés un turno ahora: contá por qué entrás."));
                var mias = await repo.sucursalesDeEmpleado(e.Id);
                var pedida = p.SucursalId ?? e.SucursalId;
                if (pedida is not { } s || !mias.Contains(s))
                    return Error.Validacion(new ErroresValidacion().Agregar("sucursalId", "Elegí una de tus sucursales."));
                sucursalId = s;
            }
            var a = new Asistencia
            {
                TurnoId = actual?.Id, EmpleadoId = e.Id, SucursalId = sucursalId, Entrada = h.AhoraUtc,
                Origen = "EMPLEADO", Observaciones = actual is null ? motivo : null, CreadaEn = h.AhoraUtc,
            };
            try
            {
                a.Id = await repo.insertarAsistencia(a);
            }
            catch (ExcepcionDuplicado)
            {
                return Error.Conflicto("Ese turno ya tiene la entrada registrada.");
            }
            await h.historial("ASISTENCIA", a.Id, e.Id, "ENTRADA", null, HerramientasPersonal.Foto(a), motivo);
            await auditor.registrar(AccionesAuditoria.EntradaRegistrada, ResultadosAuditoria.Exito, "asistencia", a.Id,
                motivo: motivo, detalle: new { turno = actual?.Id }, sucursalId: sucursalId);
            await tx.confirmar();
        }
        return await obtener();
    }

    /// <summary>Empieza o termina un descanso.</summary>
    public async Task<Resultado<MiJornadaDto>> descanso()
    {
        await using (var tx = await unidadDeTrabajo.iniciarTransaccion())
        {
            var r = await yo();
            if (!r.Exito) return r.Error!;
            var a = await repo.asistenciaAbierta(r.Valor!.Id);
            if (a is null) return Error.Conflicto("Primero registrá tu entrada.");
            var abierto = (await repo.listarDescansos([a.Id])).FirstOrDefault(d => d.Fin is null);
            var ahora = h.AhoraUtc;
            if (abierto is not null) await repo.cerrarDescanso(abierto.Id, ahora > abierto.Inicio ? ahora : abierto.Inicio.AddSeconds(1));
            else await repo.insertarDescanso(new DescansoAsistencia { AsistenciaId = a.Id, Inicio = ahora });
            await tx.confirmar();
        }
        return await obtener();
    }

    public async Task<Resultado<MiJornadaDto>> salida()
    {
        await using (var tx = await unidadDeTrabajo.iniciarTransaccion())
        {
            var r = await yo();
            if (!r.Exito) return r.Error!;
            var e = r.Valor!;
            var a = await repo.asistenciaAbierta(e.Id);
            if (a is null) return Error.Conflicto("No tenés una entrada sin salida.");
            var ahora = h.AhoraUtc;
            var salida = ahora > a.Entrada ? ahora : a.Entrada.AddSeconds(1);
            var abierto = (await repo.listarDescansos([a.Id])).FirstOrDefault(d => d.Fin is null);
            if (abierto is not null) await repo.cerrarDescanso(abierto.Id, salida > abierto.Inicio ? salida : abierto.Inicio.AddSeconds(1));
            a.Salida = salida;
            var t = a.TurnoId is { } id ? await repo.obtenerTurno(id, bloquear: true) : null;
            await h.completar(a, t);
            await h.historial("ASISTENCIA", a.Id, e.Id, "SALIDA", null, HerramientasPersonal.Foto(a), null);
            await auditor.registrar(AccionesAuditoria.SalidaRegistrada, ResultadosAuditoria.Exito, "asistencia", a.Id,
                detalle: new { turno = a.TurnoId, extra = a.ExtraMinutos }, sucursalId: a.SucursalId);
            await tx.confirmar();
        }
        return await obtener();
    }

    // =================================================================
    // Disponibilidad y solicitudes
    // =================================================================

    public async Task<Resultado<IReadOnlyList<FranjaDto>>> guardarDisponibilidad(PeticionFranjas p)
    {
        var (franjas, errores) = HerramientasPersonal.ValidarFranjas(p.Franjas);
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await yo();
        if (!r.Exito) return r.Error!;
        await repo.reemplazarDisponibilidad(r.Valor!.Id, franjas, h.AhoraUtc);
        await auditor.registrar(AccionesAuditoria.DisponibilidadActualizada, ResultadosAuditoria.Exito, "empleado", r.Valor.Id,
            detalle: new { franjas = franjas.Count, propia = true });
        await tx.confirmar();
        return franjas.Select(HerramientasPersonal.Franja).ToList();
    }

    public async Task<Resultado<SolicitudDto>> crearSolicitud(PeticionSolicitud p)
    {
        var tipo = p.Tipo?.Trim().ToUpperInvariant();
        var motivo = HerramientasPersonal.LimpiarTexto(p.Motivo, 255);
        var errores = new ErroresValidacion()
            .AgregarSi(tipo is null || !TiposSolicitudPersonal.Todos.Contains(tipo), "tipo", "Elegí qué querés pedir.")
            .AgregarSi(motivo is null, "motivo", "Contá el motivo.");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await yo();
        if (!r.Exito) return r.Error!;
        var e = r.Valor!;
        var s = new SolicitudPersonal
        {
            EmpleadoId = e.Id, Tipo = tipo!, Motivo = motivo!, Estado = EstadosSolicitudPersonal.Pendiente, CreadaEn = h.AhoraUtc,
        };
        TurnoTrabajo? turno = null;

        async Task<Resultado<TurnoTrabajo>> turnoPropio()
        {
            if (p.TurnoId is not { } id) return Error.Validacion(new ErroresValidacion().Agregar("turnoId", "Elegí el turno."));
            var t = await repo.obtenerTurno(id, bloquear: true);
            if (t is null || t.EmpleadoId != e.Id || !EstadosTurnoTrabajo.Publicado(t.Estado)) return Error.NoEncontrado("No existe el turno.");
            if (!EstadosTurnoTrabajo.Editable(t.Estado) || t.Fin <= h.AhoraLocal) return Error.Conflicto("Ese turno ya pasó o se canceló.");
            if (await repo.asistenciaDeTurno(id) is not null) return Error.Conflicto("Ese turno ya tiene asistencia registrada.");
            if (await repo.solicitudesPendientesDeTurno(id) > 0) return Error.Conflicto("Ya tenés una solicitud pendiente para ese turno.");
            return t;
        }

        switch (tipo)
        {
            case TiposSolicitudPersonal.CambioHorario:
            {
                var t = await turnoPropio();
                if (!t.Exito) return t.Error!;
                turno = t.Valor!;
                if (p.NuevoInicio is not { } ni || p.NuevoFin is not { } nf || nf <= ni)
                    return Error.Validacion(new ErroresValidacion().Agregar("nuevoInicio", "Poné el horario nuevo (el fin después del inicio)."));
                if ((nf - ni).TotalHours > ReglasTurnos.DuracionMaximaHoras)
                    return Error.Validacion(new ErroresValidacion().Agregar("nuevoFin", $"Hasta {ReglasTurnos.DuracionMaximaHoras} horas."));
                s.NuevoInicio = ni;
                s.NuevoFin = nf;
                break;
            }
            case TiposSolicitudPersonal.Reemplazo:
            {
                var t = await turnoPropio();
                if (!t.Exito) return t.Error!;
                turno = t.Valor!;
                if (p.ReemplazoEmpleadoId is { } rid)
                {
                    var c = await h.empleadoDeSucursal(rid, turno.SucursalId);
                    if (!c.Exito || rid == e.Id) return Error.Validacion(new ErroresValidacion().Agregar("reemplazoEmpleadoId", "Elegí un compañero de la sucursal."));
                    s.ReemplazoEmpleadoId = rid;
                }
                break;
            }
            case TiposSolicitudPersonal.DiaLibre:
            {
                if (p.Fecha is not { } fecha || fecha < h.Hoy)
                    return Error.Validacion(new ErroresValidacion().Agregar("fecha", "Elegí un día de hoy en adelante."));
                s.Fecha = fecha.ToDateTime(TimeOnly.MinValue);
                var delDia = (await repo.listarTurnos(null, e.Id, s.Fecha.Value, s.Fecha.Value.AddDays(1)))
                    .FirstOrDefault(t => EstadosTurnoTrabajo.Publicado(t.Estado) && EstadosTurnoTrabajo.Editable(t.Estado));
                if (delDia is not null)
                {
                    if (await repo.asistenciaDeTurno(delDia.Id) is not null) return Error.Conflicto("Ese día ya tiene asistencia registrada.");
                    if (await repo.solicitudesPendientesDeTurno(delDia.Id) > 0) return Error.Conflicto("Ya tenés una solicitud pendiente para ese día.");
                    turno = await repo.obtenerTurno(delDia.Id, bloquear: true);
                }
                break;
            }
            case TiposSolicitudPersonal.CorreccionAsistencia:
            {
                var a = p.AsistenciaId is { } aid ? await repo.obtenerAsistencia(aid) : null;
                if (a is null || a.EmpleadoId != e.Id) return Error.NoEncontrado("No existe ese registro.");
                if (p.NuevoInicio is null && p.NuevoFin is null)
                    return Error.Validacion(new ErroresValidacion().Agregar("nuevoInicio", "Poné la entrada o la salida correcta."));
                var entrada = p.NuevoInicio is { } x ? HerramientasPersonal.AUtc(x) : a.Entrada;
                var salida = p.NuevoFin is { } y ? HerramientasPersonal.AUtc(y) : a.Salida;
                if (salida is { } sl && sl <= entrada)
                    return Error.Validacion(new ErroresValidacion().Agregar("nuevoFin", "La salida tiene que ser después de la entrada."));
                if (entrada > h.AhoraUtc || salida > h.AhoraUtc)
                    return Error.Validacion(new ErroresValidacion().Agregar("nuevoInicio", "No puede ser una hora futura."));
                s.AsistenciaId = a.Id;
                s.SucursalId = a.SucursalId;
                s.NuevoInicio = p.NuevoInicio is null ? null : entrada;
                s.NuevoFin = p.NuevoFin is null ? null : salida;
                break;
            }
        }

        if (turno is not null)
        {
            s.TurnoId = turno.Id;
            s.SucursalId = turno.SucursalId;
        }
        if (s.SucursalId == 0)
        {
            if (e.SucursalId is not { } suc) return Error.Conflicto("No tenés una sucursal asignada.");
            s.SucursalId = suc;
        }
        s.Id = await repo.insertarSolicitud(s);
        if (turno is not null)
        {
            var antes = HerramientasPersonal.Foto(turno);
            await h.marcarPendiente(turno);
            await h.historial("TURNO", turno.Id, e.Id, "SOLICITUD", antes, new { solicitud = s.Id, s.Tipo }, motivo);
        }
        await auditor.registrar(AccionesAuditoria.SolicitudPersonalCreada, ResultadosAuditoria.Exito, "solicitud_personal", s.Id,
            detalle: new { s.Tipo, turno = s.TurnoId, asistencia = s.AsistenciaId }, sucursalId: s.SucursalId);
        await tx.confirmar();
        var guardada = (await repo.obtenerSolicitud(s.Id))!;
        return h.Solicitud(guardada, turno);
    }

    public async Task<Resultado<SolicitudDto>> cancelarSolicitud(long id)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await yo();
        if (!r.Exito) return r.Error!;
        var s = await repo.obtenerSolicitud(id, bloquear: true);
        if (s is null || s.EmpleadoId != r.Valor!.Id) return Error.NoEncontrado("No existe la solicitud.");
        if (s.Estado != EstadosSolicitudPersonal.Pendiente) return Error.Conflicto("Esa solicitud ya se resolvió.");
        s.Estado = EstadosSolicitudPersonal.Cancelada;
        s.ResueltaPorId = actor.UsuarioId;
        s.ResueltaEn = h.AhoraUtc;
        await repo.actualizarSolicitud(s);
        if (s.TurnoId is { } turnoId) await h.liberarTurno(turnoId, s.Id);
        await auditor.registrar(AccionesAuditoria.SolicitudPersonalCancelada, ResultadosAuditoria.Exito, "solicitud_personal", s.Id, sucursalId: s.SucursalId);
        await tx.confirmar();
        var guardada = (await repo.obtenerSolicitud(id))!;
        return h.Solicitud(guardada, s.TurnoId is { } tid ? await repo.obtenerTurno(tid) : null);
    }
}
