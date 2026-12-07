using System.Text.Json;

namespace BonBun.Control.Servicios;

/// <summary>
/// Lo que comparten la planificación, la revisión de asistencia y "Mi jornada":
/// hora local, parámetros, acceso por sucursal, historial y armado de respuestas.
/// </summary>
public sealed class HerramientasPersonal
{
    // Atributos de instancia
    private readonly modeloTurnos repo;
    private readonly modeloConfiguracion configuracion;
    private readonly modeloSucursales sucursales;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public HerramientasPersonal(
        modeloTurnos repo,
        modeloConfiguracion configuracion,
        modeloSucursales sucursales,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.repo = repo;
        this.configuracion = configuracion;
        this.sucursales = sucursales;
        this.actor = actor;
        this.reloj = reloj;
    }

    private static readonly TimeZoneInfo? Zona =
        TimeZoneInfo.TryFindSystemTimeZoneById("America/Argentina/Buenos_Aires", out var z) ? z : null;

    public static DateTime ALocal(DateTime utc) =>
        Zona is null ? utc.AddHours(-3) : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zona);

    public static DateTime AUtc(DateTime local) =>
        Zona is null ? local.AddHours(3) : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zona);

    public DateTime AhoraUtc => reloj.GetUtcNow().UtcDateTime;
    public DateTime AhoraLocal => ALocal(AhoraUtc);
    public DateOnly Hoy => DateOnly.FromDateTime(AhoraLocal);

    private ParametrosPersonal? _parametros;

    public async Task<ParametrosPersonal> parametros()
    {
        if (_parametros is not null) return _parametros;
        var v = await configuracion.obtenerTodo();
        int Leer(string clave, int defecto) => v.TryGetValue(clave, out var t) && int.TryParse(t, out var n) && n >= 0 ? n : defecto;
        var d = new ParametrosPersonal();
        return _parametros = new ParametrosPersonal(
            Leer(ClavesConfiguracion.ToleranciaTarde, d.ToleranciaTardeMinutos),
            Leer(ClavesConfiguracion.DescansoEntreTurnos, d.DescansoEntreTurnosHoras),
            Leer(ClavesConfiguracion.HorasMaximasDia, d.HorasMaximasDia),
            Leer(ClavesConfiguracion.HorasMaximasSemana, d.HorasMaximasSemana),
            Leer(ClavesConfiguracion.DescansoMinimo, d.DescansoMinimoMinutos),
            Leer(ClavesConfiguracion.EntradaAnticipada, d.EntradaAnticipadaMinutos));
    }

    // =================================================================
    // Acceso
    // =================================================================

    public bool AccedeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    /// <summary>La sucursal, si existe y quien consulta trabaja en ella (o tiene todas).</summary>
    public async Task<Resultado<Sucursal>> sucursal(long sucursalId)
    {
        var s = await sucursales.obtenerPorId(sucursalId);
        if (s is null || !AccedeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal.");
        return s;
    }

    /// <summary>Sucursal por defecto: la pedida o la primera de quien consulta.</summary>
    public long? SucursalPorDefecto(long? pedida) =>
        pedida is > 0 ? pedida : actor.SucursalIds.Count > 0 ? actor.SucursalIds[0] : null;

    /// <summary>El empleado, si está asignado a esa sucursal.</summary>
    public async Task<Resultado<EmpleadoLaboral>> empleadoDeSucursal(long empleadoId, long sucursalId)
    {
        var e = await repo.obtenerEmpleado(empleadoId);
        if (e is null || !(await repo.sucursalesDeEmpleado(empleadoId)).Contains(sucursalId))
            return Error.NoEncontrado("Ese empleado no trabaja en esta sucursal.");
        return e;
    }

    /// <summary>
    /// Nadie corrige ni aprueba su propia asistencia o sus solicitudes (salvo la administración del sistema).
    /// </summary>
    public async Task<bool> esPropio(long empleadoId)
    {
        if (actor.Tiene(Permisos.RolesGestionar) || actor.UsuarioId is not { } u) return false;
        var propio = await repo.empleadoDeUsuario(u);
        return propio?.Id == empleadoId;
    }

    // =================================================================
    // Historial
    // =================================================================

    public Task historial(string entidad, long entidadId, long empleadoId, string accion, object? antes, object? despues, string? motivo) =>
        repo.insertarHistorial(new HistorialPersonal
        {
            Entidad = entidad,
            EntidadId = entidadId,
            EmpleadoId = empleadoId,
            Accion = accion,
            Antes = antes is null ? null : JsonSerializer.Serialize(antes),
            Despues = despues is null ? null : JsonSerializer.Serialize(despues),
            Motivo = motivo,
            UsuarioId = actor.UsuarioId,
            OcurridoEn = AhoraUtc,
        });

    public static object Foto(TurnoTrabajo t) => new
    {
        empleado = t.Empleado ?? t.EmpleadoId.ToString(),
        puesto = t.Puesto ?? t.PuestoId.ToString(),
        inicio = t.Inicio.ToString("yyyy-MM-dd HH:mm"),
        fin = t.Fin.ToString("yyyy-MM-dd HH:mm"),
        descanso = t.DescansoMinutos,
        estado = t.Estado,
    };

    public static object Foto(Asistencia a) => new
    {
        entrada = ALocal(a.Entrada).ToString("yyyy-MM-dd HH:mm"),
        salida = a.Salida is { } s ? ALocal(s).ToString("yyyy-MM-dd HH:mm") : null,
        extra = a.ExtraMinutos,
        extraEstado = a.ExtraEstado,
    };

    // =================================================================
    // Validación compartida
    // =================================================================

    public static string? LimpiarTexto(string? texto, int maximo) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim()[..Math.Min(texto.Trim().Length, maximo)];

    /// <summary>Franjas de disponibilidad: días 1 a 7, "HH:mm", hasta mayor que desde.</summary>
    public static (List<Disponibilidad> Franjas, ErroresValidacion Errores) ValidarFranjas(IReadOnlyList<FranjaPeticion>? peticion)
    {
        var errores = new ErroresValidacion();
        var franjas = new List<Disponibilidad>();
        if (peticion is { Count: > 28 }) errores.Agregar("franjas", "Hasta 28 franjas.");
        foreach (var f in peticion ?? [])
        {
            var desde = ReglasTurnos.LeerHora(f.Desde);
            var hasta = f.Hasta?.Trim() is "24:00" or "00:00" ? new TimeSpan(23, 59, 0) : ReglasTurnos.LeerHora(f.Hasta);
            if (f.DiaSemana is < 1 or > 7) { errores.Agregar("franjas", "Día inválido."); continue; }
            if (desde is null || hasta is null) { errores.Agregar("franjas", $"Revisá las horas del {ReglasTurnos.NombreDia(f.DiaSemana)} (formato HH:mm)."); continue; }
            if (hasta <= desde) { errores.Agregar("franjas", $"El {ReglasTurnos.NombreDia(f.DiaSemana)}: la hora de fin tiene que ser mayor que la de inicio."); continue; }
            franjas.Add(new Disponibilidad { DiaSemana = f.DiaSemana, Desde = desde.Value, Hasta = hasta.Value });
        }
        return (franjas, errores);
    }

    public static FranjaDto Franja(Disponibilidad d) => new(d.DiaSemana, ReglasTurnos.Hora(d.Desde), d.Hasta >= new TimeSpan(23, 59, 0) ? "24:00" : ReglasTurnos.Hora(d.Hasta));

    public static FranjaDisponible ParaReglas(Disponibilidad d) => new(d.DiaSemana, d.Desde, d.Hasta);

    /// <summary>Valida el horario de un turno contra los demás del empleado.</summary>
    public async Task<ValidacionTurno> validarHorario(long empleadoId, DateTime inicio, DateTime fin, int descanso, long? excluirId, decimal? horasPrevistas)
    {
        var p = await parametros();
        var otros = await repo.turnosDelEmpleado(empleadoId, inicio.AddDays(-8), fin.AddDays(8), excluirId);
        var disponibilidad = await repo.listarDisponibilidad([empleadoId]);
        return ReglasTurnos.Validar(inicio, fin, descanso,
            otros.Select(o => new TurnoOcupado(o.Id, o.Inicio, o.Fin, o.DescansoMinutos, o.Sucursal ?? "")).ToList(),
            disponibilidad.Select(ParaReglas).ToList(), horasPrevistas, p);
    }

    // =================================================================
    // Operaciones compartidas
    // =================================================================

    /// <summary>
    /// Con la salida ya puesta: calcula las horas de más (quedan pendientes de aprobación)
    /// y marca el turno como completado.
    /// </summary>
    public async Task completar(Asistencia a, TurnoTrabajo? t)
    {
        if (a.Salida is not { } salida) return;
        var descansos = await repo.listarDescansos([a.Id]);
        var trabajados = ReglasTurnos.MinutosTrabajados(a.Entrada, salida, descansos.Select(d => (d.Inicio, d.Fin)));
        var programados = t is null ? 0 : ReglasTurnos.MinutosTrabajo(t.Inicio, t.Fin, t.DescansoMinutos);
        var extra = ReglasTurnos.MinutosExtra(trabajados, programados);
        if (extra != a.ExtraMinutos || (extra > 0) != (a.ExtraEstado is not null))
        {
            a.ExtraMinutos = extra;
            a.ExtraEstado = extra > 0 ? EstadosHorasExtra.Pendiente : null;
            a.RevisadaPorId = null;
            a.RevisadaEn = null;
        }
        await repo.actualizarAsistencia(a);
        if (t is not null && t.Estado != EstadosTurnoTrabajo.Completado)
        {
            t.EstadoAnterior = null;
            t.Estado = EstadosTurnoTrabajo.Completado;
            t.ActualizadoEn = AhoraUtc;
            t.ActualizadoPorId = actor.UsuarioId;
            await repo.actualizarTurno(t);
        }
    }

    /// <summary>Si el turno quedó "pendiente" por solicitudes y ya no le queda ninguna, vuelve a su estado.</summary>
    public async Task liberarTurno(long turnoId, long solicitudResueltaId)
    {
        var t = await repo.obtenerTurno(turnoId, bloquear: true);
        if (t is null || t.Estado != EstadosTurnoTrabajo.Pendiente) return;
        if (await repo.solicitudesPendientesDeTurno(turnoId, solicitudResueltaId) > 0) return;
        t.Estado = t.EstadoAnterior ?? EstadosTurnoTrabajo.Programado;
        t.EstadoAnterior = null;
        t.ActualizadoEn = AhoraUtc;
        t.ActualizadoPorId = actor.UsuarioId;
        await repo.actualizarTurno(t);
    }

    /// <summary>Marca el turno como pendiente mientras haya una solicitud sin resolver.</summary>
    public async Task marcarPendiente(TurnoTrabajo t)
    {
        if (t.Estado is not (EstadosTurnoTrabajo.Programado or EstadosTurnoTrabajo.Confirmado)) return;
        t.EstadoAnterior = t.Estado;
        t.Estado = EstadosTurnoTrabajo.Pendiente;
        t.ActualizadoEn = AhoraUtc;
        t.ActualizadoPorId = actor.UsuarioId;
        await repo.actualizarTurno(t);
    }

    // =================================================================
    // Armado de respuestas
    // =================================================================

    public static AsistenciaResumenDto? Resumen(Asistencia? a, TurnoTrabajo? t, IEnumerable<DescansoAsistencia> descansos)
    {
        if (a is null) return null;
        var entrada = ALocal(a.Entrada);
        var salida = a.Salida is { } s ? ALocal(s) : (DateTime?)null;
        int? trabajados = a.Salida is { } fin
            ? ReglasTurnos.MinutosTrabajados(a.Entrada, fin, descansos.Where(d => d.AsistenciaId == a.Id).Select(d => (d.Inicio, d.Fin)))
            : null;
        return new AsistenciaResumenDto(a.Id, entrada, salida,
            t is null ? 0 : ReglasTurnos.Diferencia(t.Inicio, entrada),
            t is not null && salida is { } x ? ReglasTurnos.Diferencia(t.Fin, x) : null,
            trabajados);
    }

    public static TurnoTrabajoDto Turno(TurnoTrabajo t, IReadOnlyList<string> advertencias, AsistenciaResumenDto? asistencia) => new(
        t.Id, t.EmpleadoId, t.Empleado ?? "", t.SucursalId, t.Sucursal ?? "", t.PuestoId, t.Puesto ?? "", t.PuestoColor ?? "#B5838D",
        DateOnly.FromDateTime(t.Fecha), t.Inicio, t.Fin, t.DescansoMinutos, ReglasTurnos.MinutosTrabajo(t.Inicio, t.Fin, t.DescansoMinutos),
        t.Estado, t.Observaciones, t.Extraordinario, advertencias, asistencia);

    /// <summary>Turnos con su asistencia (sin advertencias).</summary>
    public async Task<List<TurnoTrabajoDto>> turnos(IReadOnlyList<TurnoTrabajo> turnos)
    {
        var asistencias = await repo.asistenciasDeTurnos(turnos.Select(t => t.Id).ToList());
        var descansos = await repo.listarDescansos(asistencias.Select(a => a.Id).ToList());
        return turnos.Select(t =>
        {
            var a = asistencias.FirstOrDefault(x => x.TurnoId == t.Id);
            return Turno(t, [], Resumen(a, t, descansos));
        }).ToList();
    }

    public static IncidenciaDto Incidencia(IncidenciaLaboral i) => new(
        i.Id, i.EmpleadoId, i.Empleado ?? "", i.TurnoId, DateOnly.FromDateTime(i.Fecha), i.Tipo, i.Minutos, i.Detalle,
        i.RegistradaPor, i.RegistradaEn);

    public static string DescribirTurno(TurnoTrabajo t) =>
        $"{ReglasTurnos.NombreDia(ReglasTurnos.DiaSemana(t.Inicio))} {t.Inicio:dd/MM} de {t.Inicio:HH:mm} a {t.Fin:HH:mm}" +
        (t.Puesto is { } p ? $" ({p})" : "");

    public SolicitudDto Solicitud(SolicitudPersonal s, TurnoTrabajo? t)
    {
        // Las correcciones de asistencia guardan UTC; los cambios de horario, hora local.
        var esCorreccion = s.Tipo == TiposSolicitudPersonal.CorreccionAsistencia;
        DateTime? Ver(DateTime? d) => d is { } x ? (esCorreccion ? ALocal(x) : x) : null;
        return new SolicitudDto(s.Id, s.EmpleadoId, s.Empleado ?? "", s.Tipo, s.Estado, s.TurnoId, t is null ? null : DescribirTurno(t),
            s.AsistenciaId, s.Fecha is { } f ? DateOnly.FromDateTime(f) : null, Ver(s.NuevoInicio), Ver(s.NuevoFin),
            s.ReemplazoEmpleadoId, s.Reemplazo, s.Motivo, s.Respuesta, s.CreadaEn, s.ResueltaPor, s.ResueltaEn);
    }

    public async Task<List<SolicitudDto>> solicitudes(IReadOnlyList<SolicitudPersonal> lista)
    {
        var resultado = new List<SolicitudDto>();
        var cache = new Dictionary<long, TurnoTrabajo?>();
        foreach (var s in lista)
        {
            TurnoTrabajo? t = null;
            if (s.TurnoId is { } id)
            {
                if (!cache.TryGetValue(id, out t)) cache[id] = t = await repo.obtenerTurno(id);
            }
            resultado.Add(Solicitud(s, t));
        }
        return resultado;
    }

    /// <summary>
    /// Planificado contra real, una fila por turno publicado (y una por cada asistencia sin turno),
    /// entre esas fechas locales.
    /// </summary>
    public async Task<List<FilaAsistenciaDto>> filas(long? sucursalId, long? empleadoId, DateOnly desde, DateOnly hasta)
    {
        var inicio = desde.ToDateTime(TimeOnly.MinValue);
        var fin = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var turnos = (await repo.listarTurnos(sucursalId, empleadoId, inicio, fin))
            .Where(t => t.Estado is not (EstadosTurnoTrabajo.Borrador or EstadosTurnoTrabajo.Cancelado)).ToList();
        var deTurnos = await repo.asistenciasDeTurnos(turnos.Select(t => t.Id).ToList());
        var sinTurno = (await repo.listarAsistencias(sucursalId, empleadoId, AUtc(inicio), AUtc(fin))).Where(a => a.TurnoId is null);
        var asistencias = deTurnos.Concat(sinTurno).ToList();
        var descansos = await repo.listarDescansos(asistencias.Select(a => a.Id).ToList());
        var incidencias = await repo.listarIncidencias(sucursalId, empleadoId, inicio, hasta.ToDateTime(TimeOnly.MinValue));
        var ahora = AhoraLocal;

        FilaAsistenciaDto Fila(TurnoTrabajo? t, Asistencia? a)
        {
            var empleado = t?.EmpleadoId ?? a!.EmpleadoId;
            var fecha = t is not null ? DateOnly.FromDateTime(t.Fecha) : DateOnly.FromDateTime(ALocal(a!.Entrada));
            var propias = incidencias.Where(i => i.EmpleadoId == empleado && (t is not null ? i.TurnoId == t.Id || (i.TurnoId is null && DateOnly.FromDateTime(i.Fecha) == fecha) : DateOnly.FromDateTime(i.Fecha) == fecha && i.TurnoId is null))
                .Select(Incidencia).ToList();
            var susDescansos = a is null ? [] : descansos.Where(d => d.AsistenciaId == a.Id).ToList();
            var resumen = Resumen(a, t, susDescansos);
            string situacion;
            if (t is null) situacion = a!.Salida is null ? "EN_CURSO" : "SIN_TURNO";
            else if (a is null)
                situacion = ahora < t.Inicio ? "PROXIMO" : propias.Any(i => TiposIncidencia.EsAusencia(i.Tipo)) ? "AUSENCIA" : "SIN_REGISTRO";
            else if (a.Salida is null)
                situacion = susDescansos.Any(d => d.Fin is null) ? "EN_DESCANSO" : ahora > t.Fin.AddHours(1) ? "SIN_SALIDA" : "EN_CURSO";
            else situacion = "CUMPLIDO";
            return new FilaAsistenciaDto(
                t?.Id, a?.Id, empleado, t?.Empleado ?? a?.Empleado ?? "", t?.Puesto, fecha,
                t?.Inicio, t?.Fin, resumen?.Entrada, resumen?.Salida,
                t is null ? null : resumen?.DiferenciaEntrada, resumen?.DiferenciaSalida,
                t is null ? 0 : ReglasTurnos.MinutosTrabajo(t.Inicio, t.Fin, t.DescansoMinutos), resumen?.MinutosTrabajados,
                susDescansos.Select(d => new DescansoDto(ALocal(d.Inicio), d.Fin is { } f ? ALocal(f) : null)).ToList(),
                a?.ExtraMinutos ?? 0, a?.ExtraEstado, situacion, a?.Origen, a?.Observaciones ?? t?.Observaciones, propias);
        }

        var filas = turnos.Select(t => Fila(t, deTurnos.FirstOrDefault(a => a.TurnoId == t.Id)))
            .Concat(sinTurno.Select(a => Fila(null, a)))
            .OrderBy(f => f.Fecha).ThenBy(f => f.InicioProgramado ?? f.Entrada).ThenBy(f => f.Empleado)
            .ToList();
        return filas;
    }
}
