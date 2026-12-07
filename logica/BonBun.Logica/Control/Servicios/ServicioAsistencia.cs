
namespace BonBun.Control.Servicios;

/// <summary>
/// Revisión de la asistencia ("asistencia.revisar"): planificado contra real, incidencias,
/// registros y correcciones del encargado, horas de más, solicitudes del personal y el
/// reporte de horas (con costos si además tiene "personal.costos").
///
/// Control de modificaciones: toda corrección pide motivo y queda en el historial con el
/// valor original, el nuevo, quién la hizo y cuándo. Nadie corrige ni aprueba lo propio.
/// </summary>
public sealed class ServicioAsistencia
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloTurnos repo;
    private readonly HerramientasPersonal h;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;

    // Constructores
    public ServicioAsistencia(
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

    private const int DiasMaximos = 92;

    private bool VeCostos => actor.Tiene(Permisos.PersonalCostos);

    private Resultado<(long SucursalId, DateOnly Desde, DateOnly Hasta)> Periodo(long? sucursalId, DateOnly? desde, DateOnly? hasta, int maximo)
    {
        if (h.SucursalPorDefecto(sucursalId) is not { } id) return Error.NoEncontrado("No tenés sucursales asignadas.");
        var d = desde ?? h.Hoy;
        var hh = hasta ?? d;
        if (hh < d) return Error.Validacion(new ErroresValidacion().Agregar("hasta", "La fecha final es anterior a la inicial."));
        if (hh.DayNumber - d.DayNumber >= maximo) return Error.Validacion(new ErroresValidacion().Agregar("hasta", $"Hasta {maximo} días por consulta."));
        return (id, d, hh);
    }

    // =================================================================
    // Planificado contra real
    // =================================================================

    public async Task<Resultado<AsistenciaPeriodoDto>> periodo(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        var p = Periodo(sucursalId, desde, hasta, DiasMaximos);
        if (!p.Exito) return p.Error!;
        var (id, d, hh) = p.Valor;
        var s = await h.sucursal(id);
        if (!s.Exito) return s.Error!;
        var filas = await h.filas(id, null, d, hh);
        var pendientes = (await repo.listarSolicitudes(id, null, EstadosSolicitudPersonal.Pendiente, 200)).Count;
        return new AsistenciaPeriodoDto(id, d, hh, filas, pendientes,
            filas.Count(f => f.ExtraEstado == EstadosHorasExtra.Pendiente), actor.Tiene(Permisos.AsistenciaRevisar));
    }

    public async Task<Resultado<IncidenciaDto>> registrarIncidencia(PeticionIncidencia p)
    {
        var tipo = p.Tipo?.Trim().ToUpperInvariant();
        var detalle = HerramientasPersonal.LimpiarTexto(p.Detalle, 255);
        var errores = new ErroresValidacion()
            .AgregarSi(tipo is null || !TiposIncidencia.Manuales.Contains(tipo), "tipo", "Elegí: ausencia justificada, injustificada u observación.")
            .AgregarSi(p.TurnoId is null && p.Fecha is null, "fecha", "Elegí el día.")
            .AgregarSi(tipo == TiposIncidencia.Observacion && detalle is null, "detalle", "Escribí la observación.");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var s = await h.sucursal(p.SucursalId);
        if (!s.Exito) return s.Error!;
        var e = await h.empleadoDeSucursal(p.EmpleadoId, p.SucursalId);
        if (!e.Exito) return e.Error!;
        if (await h.esPropio(p.EmpleadoId)) return Error.Prohibido("No podés registrar incidencias tuyas.");
        DateOnly fecha;
        if (p.TurnoId is { } turnoId)
        {
            var t = await repo.obtenerTurno(turnoId);
            if (t is null || t.EmpleadoId != p.EmpleadoId || t.SucursalId != p.SucursalId) return Error.NoEncontrado("No existe el turno.");
            if (TiposIncidencia.EsAusencia(tipo!) && await repo.asistenciaDeTurno(turnoId) is not null)
                return Error.Conflicto("Tiene asistencia registrada en ese turno: no puede ser una ausencia.");
            fecha = DateOnly.FromDateTime(t.Fecha);
        }
        else fecha = p.Fecha!.Value;
        if (fecha > h.Hoy.AddDays(60)) return Error.Validacion(new ErroresValidacion().Agregar("fecha", "Revisá la fecha."));

        var i = new IncidenciaLaboral
        {
            EmpleadoId = p.EmpleadoId, SucursalId = p.SucursalId, TurnoId = p.TurnoId, Fecha = fecha.ToDateTime(TimeOnly.MinValue),
            Tipo = tipo!, Detalle = detalle, RegistradaPorId = actor.UsuarioId, RegistradaEn = h.AhoraUtc,
        };
        i.Id = await repo.insertarIncidencia(i);
        await auditor.registrar(AccionesAuditoria.IncidenciaRegistrada, ResultadosAuditoria.Exito, "empleado", p.EmpleadoId,
            detalle: new { incidencia = i.Id, i.Tipo, fecha, turno = p.TurnoId }, sucursalId: p.SucursalId);
        await tx.confirmar();
        i.Empleado = e.Valor!.Nombre;
        return HerramientasPersonal.Incidencia(i);
    }

    // =================================================================
    // Registros y correcciones del encargado
    // =================================================================

    /// <summary>El empleado se olvidó de fichar: lo registra el encargado, con motivo.</summary>
    public async Task<Resultado<FilaAsistenciaDto>> registrarManual(PeticionAsistenciaManual p)
    {
        var motivo = HerramientasPersonal.LimpiarTexto(p.Motivo, 255);
        var errores = new ErroresValidacion()
            .AgregarSi(p.Entrada is null, "entrada", "Poné la hora de entrada.")
            .AgregarSi(motivo is null, "motivo", "Contá por qué lo registrás vos.")
            .AgregarSi(p.TurnoId is null && (p.EmpleadoId is null || p.SucursalId is null), "turnoId", "Elegí el turno o el empleado.");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        TurnoTrabajo? t = null;
        long empleadoId, sucursalId;
        if (p.TurnoId is { } turnoId)
        {
            t = await repo.obtenerTurno(turnoId, bloquear: true);
            if (t is null || !h.AccedeSucursal(t.SucursalId)) return Error.NoEncontrado("No existe el turno.");
            if (!EstadosTurnoTrabajo.Publicado(t.Estado)) return Error.Conflicto("Ese turno no está publicado.");
            if (await repo.asistenciaDeTurno(turnoId) is not null) return Error.Conflicto("Ese turno ya tiene asistencia: corregila.");
            (empleadoId, sucursalId) = (t.EmpleadoId, t.SucursalId);
        }
        else
        {
            (empleadoId, sucursalId) = (p.EmpleadoId!.Value, p.SucursalId!.Value);
            var s = await h.sucursal(sucursalId);
            if (!s.Exito) return s.Error!;
            var e = await h.empleadoDeSucursal(empleadoId, sucursalId);
            if (!e.Exito) return e.Error!;
        }
        if (await h.esPropio(empleadoId)) return Error.Prohibido("No podés registrar tu propia asistencia desde acá: usá \"Mi jornada\".");

        var entrada = HerramientasPersonal.AUtc(p.Entrada!.Value);
        var salida = p.Salida is { } sl ? HerramientasPersonal.AUtc(sl) : (DateTime?)null;
        var validacion = ValidarMarcas(entrada, salida);
        if (validacion is not null) return validacion;
        if (salida is null && await repo.asistenciaAbierta(empleadoId) is not null)
            return Error.Conflicto("Ese empleado ya tiene una entrada sin salida.");

        var a = new Asistencia
        {
            TurnoId = t?.Id, EmpleadoId = empleadoId, SucursalId = sucursalId, Entrada = entrada, Salida = salida,
            Origen = "ENCARGADO", Observaciones = motivo, CreadaEn = h.AhoraUtc,
        };
        a.Id = await repo.insertarAsistencia(a);
        await h.completar(a, t);
        await h.historial("ASISTENCIA", a.Id, empleadoId, "REGISTRO_MANUAL", null, HerramientasPersonal.Foto(a), motivo);
        await auditor.registrar(AccionesAuditoria.AsistenciaManual, ResultadosAuditoria.Exito, "asistencia", a.Id,
            motivo: motivo, detalle: new { empleado = empleadoId, turno = t?.Id }, sucursalId: sucursalId);
        await tx.confirmar();
        return await this.fila(a.Id);
    }

    private Error? ValidarMarcas(DateTime entradaUtc, DateTime? salidaUtc)
    {
        var limite = h.AhoraUtc.AddMinutes(5);
        var errores = new ErroresValidacion()
            .AgregarSi(entradaUtc > limite, "entrada", "La entrada no puede ser en el futuro.")
            .AgregarSi(salidaUtc is { } s && s > limite, "salida", "La salida no puede ser en el futuro.")
            .AgregarSi(salidaUtc is { } s2 && s2 <= entradaUtc, "salida", "La salida tiene que ser después de la entrada.")
            .AgregarSi(salidaUtc is { } s3 && (s3 - entradaUtc).TotalHours > 20, "salida", "Más de 20 horas seguidas: revisá las horas.")
            .AgregarSi(entradaUtc < h.AhoraUtc.AddDays(-62), "entrada", "Solo se pueden registrar los últimos 2 meses.");
        return errores.HayErrores ? Error.Validacion(errores) : null;
    }

    /// <summary>Corrige entrada y/o salida. Guarda el valor original, el nuevo y el motivo.</summary>
    public async Task<Resultado<FilaAsistenciaDto>> corregir(long asistenciaId, PeticionCorreccion p)
    {
        var motivo = HerramientasPersonal.LimpiarTexto(p.Motivo, 255);
        if (motivo is null) return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Contá el motivo de la corrección."));
        if (p.Entrada is null && p.Salida is null) return Error.Validacion(new ErroresValidacion().Agregar("entrada", "No hay nada para corregir."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var a = await repo.obtenerAsistencia(asistenciaId, bloquear: true);
        if (a is null || !h.AccedeSucursal(a.SucursalId)) return Error.NoEncontrado("No existe la asistencia.");
        if (await h.esPropio(a.EmpleadoId)) return Error.Prohibido("No podés corregir tu propia asistencia: hacé una solicitud desde \"Mi jornada\".");
        var r = await aplicarCorreccion(a,
            p.Entrada is { } e ? HerramientasPersonal.AUtc(e) : null,
            p.Salida is { } s ? HerramientasPersonal.AUtc(s) : null, motivo, "CORREGIDA");
        if (r is not null) return r;
        await tx.confirmar();
        return await this.fila(asistenciaId);
    }

    /// <summary>Corrección compartida (directa o por solicitud aprobada). Devuelve el error o null.</summary>
    private async Task<Error?> aplicarCorreccion(Asistencia a, DateTime? entradaUtc, DateTime? salidaUtc, string motivo, string accion)
    {
        var entrada = entradaUtc ?? a.Entrada;
        var salida = salidaUtc ?? a.Salida;
        if (ValidarMarcas(entrada, salida) is { } error) return error;
        var antes = HerramientasPersonal.Foto(a);
        a.Entrada = entrada;
        a.Salida = salida;
        await repo.actualizarAsistencia(a);
        // Los descansos que quedaron fuera de la nueva jornada se recortan al calcular.
        var t = a.TurnoId is { } id ? await repo.obtenerTurno(id, bloquear: true) : null;
        await h.completar(a, t);
        await h.historial("ASISTENCIA", a.Id, a.EmpleadoId, accion, antes, HerramientasPersonal.Foto(a), motivo);
        await auditor.registrar(AccionesAuditoria.AsistenciaCorregida, ResultadosAuditoria.Exito, "asistencia", a.Id,
            motivo: motivo, detalle: new { antes, despues = HerramientasPersonal.Foto(a) }, sucursalId: a.SucursalId);
        return null;
    }

    public async Task<Resultado<FilaAsistenciaDto>> resolverExtra(long asistenciaId, PeticionResolver p)
    {
        var respuesta = HerramientasPersonal.LimpiarTexto(p.Respuesta, 255);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var a = await repo.obtenerAsistencia(asistenciaId, bloquear: true);
        if (a is null || !h.AccedeSucursal(a.SucursalId)) return Error.NoEncontrado("No existe la asistencia.");
        if (a.ExtraEstado is null || a.ExtraMinutos <= 0) return Error.Conflicto("No tiene horas de más para revisar.");
        if (await h.esPropio(a.EmpleadoId)) return Error.Prohibido("No podés aprobar tus propias horas.");
        var antes = HerramientasPersonal.Foto(a);
        a.ExtraEstado = p.Aprobar ? EstadosHorasExtra.Aprobada : EstadosHorasExtra.Rechazada;
        a.RevisadaPorId = actor.UsuarioId;
        a.RevisadaEn = h.AhoraUtc;
        await repo.actualizarAsistencia(a);
        await h.historial("ASISTENCIA", a.Id, a.EmpleadoId, p.Aprobar ? "EXTRA_APROBADA" : "EXTRA_RECHAZADA", antes, HerramientasPersonal.Foto(a), respuesta);
        await auditor.registrar(AccionesAuditoria.HorasExtraResueltas, ResultadosAuditoria.Exito, "asistencia", a.Id,
            motivo: respuesta, detalle: new { minutos = a.ExtraMinutos, aprobadas = p.Aprobar }, sucursalId: a.SucursalId);
        await tx.confirmar();
        return await this.fila(asistenciaId);
    }

    private async Task<Resultado<FilaAsistenciaDto>> fila(long asistenciaId)
    {
        var a = await repo.obtenerAsistencia(asistenciaId);
        if (a is null) return Error.NoEncontrado("No existe la asistencia.");
        var dia = DateOnly.FromDateTime(HerramientasPersonal.ALocal(a.Entrada));
        var t = a.TurnoId is { } id ? await repo.obtenerTurno(id) : null;
        var desde = t is null ? dia : DateOnly.FromDateTime(t.Fecha);
        var filas = await h.filas(a.SucursalId, a.EmpleadoId, desde.AddDays(-1), desde.AddDays(1));
        var fila = filas.FirstOrDefault(f => f.AsistenciaId == asistenciaId);
        if (fila is null) return Error.NoEncontrado("No existe la asistencia.");
        return fila;
    }

    public async Task<Resultado<IReadOnlyList<HistorialDto>>> historialAsistencia(long id)
    {
        var a = await repo.obtenerAsistencia(id);
        if (a is null || !h.AccedeSucursal(a.SucursalId)) return Error.NoEncontrado("No existe la asistencia.");
        return (await repo.listarHistorial("ASISTENCIA", id))
            .Select(x => new HistorialDto(x.Accion, x.Antes, x.Despues, x.Motivo, x.Usuario, x.OcurridoEn)).ToList();
    }

    // =================================================================
    // Solicitudes
    // =================================================================

    public async Task<Resultado<IReadOnlyList<SolicitudDto>>> solicitudes(long? sucursalId, string? estado)
    {
        if (h.SucursalPorDefecto(sucursalId) is not { } id) return Error.NoEncontrado("No tenés sucursales asignadas.");
        var s = await h.sucursal(id);
        if (!s.Exito) return s.Error!;
        estado = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim().ToUpperInvariant();
        return await h.solicitudes(await repo.listarSolicitudes(id, null, estado, 100));
    }

    public async Task<Resultado<SolicitudDto>> resolverSolicitud(long id, PeticionResolver p)
    {
        var respuesta = HerramientasPersonal.LimpiarTexto(p.Respuesta, 255);
        if (!p.Aprobar && respuesta is null)
            return Error.Validacion(new ErroresValidacion().Agregar("respuesta", "Contale por qué no se aprueba."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var s = await repo.obtenerSolicitud(id, bloquear: true);
        if (s is null || !h.AccedeSucursal(s.SucursalId)) return Error.NoEncontrado("No existe la solicitud.");
        if (s.Estado != EstadosSolicitudPersonal.Pendiente) return Error.Conflicto("Esa solicitud ya se resolvió.");
        if (await h.esPropio(s.EmpleadoId)) return Error.Prohibido("No podés resolver tus propias solicitudes.");

        if (p.Aprobar)
        {
            var error = s.Tipo switch
            {
                TiposSolicitudPersonal.CambioHorario => await aprobarCambio(s),
                TiposSolicitudPersonal.DiaLibre => await aprobarDiaLibre(s),
                TiposSolicitudPersonal.Reemplazo => await aprobarReemplazo(s, p.ReemplazoEmpleadoId),
                TiposSolicitudPersonal.CorreccionAsistencia => await aprobarCorreccion(s),
                _ => Error.Conflicto("Tipo de solicitud desconocido."),
            };
            if (error is not null) return error;
        }

        s.Estado = p.Aprobar ? EstadosSolicitudPersonal.Aprobada : EstadosSolicitudPersonal.Rechazada;
        s.Respuesta = respuesta;
        s.ResueltaPorId = actor.UsuarioId;
        s.ResueltaEn = h.AhoraUtc;
        await repo.actualizarSolicitud(s);
        if (s.TurnoId is { } turnoId) await h.liberarTurno(turnoId, s.Id);
        await auditor.registrar(AccionesAuditoria.SolicitudPersonalResuelta, ResultadosAuditoria.Exito, "solicitud_personal", s.Id,
            motivo: respuesta, detalle: new { s.Tipo, s.Estado, empleado = s.EmpleadoId }, sucursalId: s.SucursalId);
        await tx.confirmar();
        var guardada = (await repo.obtenerSolicitud(id))!;
        return h.Solicitud(guardada, s.TurnoId is { } tid ? await repo.obtenerTurno(tid) : null);
    }

    private static string MotivoSolicitud(SolicitudPersonal s) => $"Solicitud #{s.Id}: {s.Motivo}";

    private async Task<Error?> aprobarCambio(SolicitudPersonal s)
    {
        var t = s.TurnoId is { } id ? await repo.obtenerTurno(id, bloquear: true) : null;
        if (t is null || !EstadosTurnoTrabajo.Editable(t.Estado)) return Error.Conflicto("El turno ya no se puede cambiar (terminó o se canceló).");
        if (await repo.asistenciaDeTurno(t.Id) is not null) return Error.Conflicto("El turno ya tiene asistencia registrada.");
        if (s.NuevoInicio is not { } inicio || s.NuevoFin is not { } fin) return Error.Conflicto("La solicitud no tiene el horario nuevo.");
        var empleado = await repo.obtenerEmpleado(t.EmpleadoId);
        var v = await h.validarHorario(t.EmpleadoId, inicio, fin, t.DescansoMinutos, t.Id, empleado?.HorasSemanales);
        if (v.Error is { } error) return Error.Conflicto(error);
        var antes = HerramientasPersonal.Foto(t);
        t.Inicio = inicio;
        t.Fin = fin;
        t.Fecha = inicio.Date;
        t.ActualizadoEn = h.AhoraUtc;
        t.ActualizadoPorId = actor.UsuarioId;
        await repo.actualizarTurno(t);
        await h.historial("TURNO", t.Id, t.EmpleadoId, "CAMBIO_APROBADO", antes, HerramientasPersonal.Foto(t), MotivoSolicitud(s));
        return null;
    }

    private async Task<Error?> aprobarDiaLibre(SolicitudPersonal s)
    {
        if (s.Fecha is not { } fecha) return Error.Conflicto("La solicitud no tiene fecha.");
        var turnos = await repo.listarTurnos(null, s.EmpleadoId, fecha.Date, fecha.Date.AddDays(1));
        foreach (var t in turnos.Where(x => EstadosTurnoTrabajo.Editable(x.Estado)))
        {
            if (await repo.asistenciaDeTurno(t.Id) is not null) return Error.Conflicto("Ese día ya tiene asistencia registrada.");
            var antes = HerramientasPersonal.Foto(t);
            t.EstadoAnterior = null;
            t.Estado = EstadosTurnoTrabajo.Cancelado;
            t.ActualizadoEn = h.AhoraUtc;
            t.ActualizadoPorId = actor.UsuarioId;
            await repo.actualizarTurno(t);
            await h.historial("TURNO", t.Id, t.EmpleadoId, "DIA_LIBRE_APROBADO", antes, HerramientasPersonal.Foto(t), MotivoSolicitud(s));
        }
        return null;
    }

    private async Task<Error?> aprobarReemplazo(SolicitudPersonal s, long? reemplazoPedido)
    {
        var t = s.TurnoId is { } id ? await repo.obtenerTurno(id, bloquear: true) : null;
        if (t is null || !EstadosTurnoTrabajo.Editable(t.Estado)) return Error.Conflicto("El turno ya no se puede cambiar (terminó o se canceló).");
        if (await repo.asistenciaDeTurno(t.Id) is not null) return Error.Conflicto("El turno ya tiene asistencia registrada.");
        var reemplazoId = reemplazoPedido ?? s.ReemplazoEmpleadoId;
        if (reemplazoId is not { } rid || rid == t.EmpleadoId)
            return Error.Validacion(new ErroresValidacion().Agregar("reemplazoEmpleadoId", "Elegí quién cubre el turno."));
        var e = await h.empleadoDeSucursal(rid, t.SucursalId);
        if (!e.Exito) return Error.Validacion(new ErroresValidacion().Agregar("reemplazoEmpleadoId", e.Error!.Mensaje));
        if (e.Valor!.EstadoLaboral != EstadosLaborales.Activo || !e.Valor.UsuarioActivo)
            return Error.Validacion(new ErroresValidacion().Agregar("reemplazoEmpleadoId", "Esa persona no está activa."));
        var v = await h.validarHorario(rid, t.Inicio, t.Fin, t.DescansoMinutos, t.Id, e.Valor.HorasSemanales);
        if (v.Error is { } error) return Error.Conflicto($"{e.Valor.Nombre}: {error}");
        var antes = HerramientasPersonal.Foto(t);
        t.EmpleadoId = rid;
        t.Empleado = e.Valor.Nombre;
        t.Estado = t.EstadoAnterior ?? EstadosTurnoTrabajo.Programado;
        t.EstadoAnterior = null;
        t.ActualizadoEn = h.AhoraUtc;
        t.ActualizadoPorId = actor.UsuarioId;
        await repo.actualizarTurno(t);
        s.ReemplazoEmpleadoId = rid;
        await h.historial("TURNO", t.Id, s.EmpleadoId, "REEMPLAZO_APROBADO", antes, HerramientasPersonal.Foto(t), MotivoSolicitud(s));
        return null;
    }

    private async Task<Error?> aprobarCorreccion(SolicitudPersonal s)
    {
        var a = s.AsistenciaId is { } id ? await repo.obtenerAsistencia(id, bloquear: true) : null;
        if (a is null) return Error.Conflicto("No existe la asistencia a corregir.");
        return await aplicarCorreccion(a, s.NuevoInicio, s.NuevoFin, MotivoSolicitud(s), "CORRECCION_APROBADA");
    }

    // =================================================================
    // Horas trabajadas y costos
    // =================================================================

    public async Task<Resultado<HorasPeriodoDto>> horas(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        var hoy = h.Hoy;
        var p = Periodo(sucursalId, desde ?? new DateOnly(hoy.Year, hoy.Month, 1), hasta ?? hoy, DiasMaximos);
        if (!p.Exito) return p.Error!;
        var (id, d, hh) = p.Valor;
        var s = await h.sucursal(id);
        if (!s.Exito) return s.Error!;
        var parametros = await h.parametros();
        var tol = parametros.ToleranciaTardeMinutos;
        var filas = await h.filas(id, null, d, hh);
        var incidencias = await repo.listarIncidencias(id, null, d.ToDateTime(TimeOnly.MinValue), hh.ToDateTime(TimeOnly.MinValue));
        var empleados = await repo.listarEmpleados(id);
        var dias = hh.DayNumber - d.DayNumber + 1;

        var ids = filas.Select(f => f.EmpleadoId).Concat(empleados.Where(e => e.EstadoLaboral != EstadosLaborales.Baja && e.UsuarioActivo).Select(e => e.Id)).Distinct();
        var lista = new List<HorasEmpleadoDto>();
        foreach (var empleadoId in ids)
        {
            var e = empleados.FirstOrDefault(x => x.Id == empleadoId);
            var propias = filas.Where(f => f.EmpleadoId == empleadoId).ToList();
            var conTurno = propias.Where(f => f.TurnoId is not null).ToList();
            var tardes = conTurno.Where(f => f.DiferenciaEntrada > tol).ToList();
            var ausencias = incidencias.Where(i => i.EmpleadoId == empleadoId && TiposIncidencia.EsAusencia(i.Tipo))
                .GroupBy(i => (i.Fecha, i.TurnoId)).Select(g => g.First()).ToList();
            var trabajados = propias.Sum(f => f.MinutosTrabajados ?? 0);
            var rechazados = propias.Where(f => f.ExtraEstado == EstadosHorasExtra.Rechazada).Sum(f => f.ExtraMinutos);
            decimal? costo = VeCostos && e?.CostoHora is { } ch ? Math.Round(ch * (trabajados - rechazados) / 60m, 2) : null;
            lista.Add(new HorasEmpleadoDto(
                empleadoId, e?.Nombre ?? propias.FirstOrDefault()?.Empleado ?? "", e?.Puesto,
                conTurno.Count, conTurno.Count(f => f.Situacion == "CUMPLIDO"),
                conTurno.Sum(f => f.MinutosProgramados), trabajados,
                tardes.Count, tardes.Sum(f => f.DiferenciaEntrada ?? 0),
                ausencias.Count(i => i.Tipo == TiposIncidencia.AusenciaJustificada),
                ausencias.Count(i => i.Tipo == TiposIncidencia.AusenciaInjustificada),
                conTurno.Count(f => f.DiferenciaSalida < -tol),
                propias.Where(f => f.ExtraEstado == EstadosHorasExtra.Aprobada).Sum(f => f.ExtraMinutos),
                propias.Where(f => f.ExtraEstado == EstadosHorasExtra.Pendiente).Sum(f => f.ExtraMinutos),
                e?.HorasSemanales is { } hs ? Math.Round(hs * dias / 7m, 1) : null,
                costo));
        }
        lista = lista.OrderByDescending(x => x.MinutosTrabajados).ThenBy(x => x.Nombre).ToList();

        decimal? costoTotal = VeCostos ? lista.Sum(x => x.CostoEstimado ?? 0m) : null;
        decimal? ventas = VeCostos ? await repo.ventas(id, d.ToDateTime(TimeOnly.MinValue), hh.ToDateTime(TimeOnly.MinValue)) : null;
        decimal? porcentaje = costoTotal is { } c && ventas is > 0 ? Math.Round(c / ventas.Value * 100m, 1) : null;
        return new HorasPeriodoDto(id, d, hh, lista, lista.Sum(x => x.MinutosProgramados), lista.Sum(x => x.MinutosTrabajados),
            costoTotal, ventas, porcentaje, VeCostos);
    }
}
