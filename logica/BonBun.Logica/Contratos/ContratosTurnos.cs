namespace BonBun.Contratos;

// Personal: puestos, equipo, planificación semanal, asistencia, solicitudes y horas (V016).
// Los horarios de turnos y asistencias viajan en hora local de la sucursal (sin zona).

// ---------------------------------------------------------------- Puestos
public sealed record PuestoDto(long Id, string Codigo, string Nombre, string? Descripcion, string Color, bool Critico, bool Activo, string? RolCodigo = null);

public sealed record PeticionPuesto(string? Nombre, string? Descripcion, string? Color, bool Critico, bool Activo = true);

// ---------------------------------------------------------------- Equipo y disponibilidad
/// <summary>Franja horaria: 1 = lunes ... 7 = domingo; horas "HH:mm".</summary>
public sealed record FranjaDto(int DiaSemana, string Desde, string Hasta);

public sealed record EmpleadoEquipoDto(
    long EmpleadoId, long UsuarioId, string Nombre, string Legajo, string EstadoLaboral, bool Activo,
    long? PuestoId, string? Puesto, decimal? HorasSemanales, decimal? CostoHora, string? NotasLaborales,
    DateOnly? FechaIngreso, IReadOnlyList<FranjaDto> Disponibilidad);

public sealed record EquipoDto(
    long SucursalId, IReadOnlyList<EmpleadoEquipoDto> Empleados, IReadOnlyList<PuestoDto> Puestos,
    IReadOnlyList<CoberturaDto> Cobertura, bool VeCostos, bool PuedeEditar, bool PuedePlanificar);

public sealed record PeticionDatosLaborales(long? PuestoId, decimal? HorasSemanales, decimal? CostoHora, string? NotasLaborales);

public sealed record FranjaPeticion(int DiaSemana, string? Desde, string? Hasta);

public sealed record PeticionFranjas(IReadOnlyList<FranjaPeticion>? Franjas);

// ---------------------------------------------------------------- Cobertura de puestos
public sealed record CoberturaDto(long Id, long PuestoId, string Puesto, int? DiaSemana, string Desde, string Hasta, int Minimo);

public sealed record RequisitoPeticion(long PuestoId, int? DiaSemana, string? Desde, string? Hasta, int Minimo = 1);

public sealed record PeticionCobertura(IReadOnlyList<RequisitoPeticion>? Requisitos);

// ---------------------------------------------------------------- Turnos y semana
public sealed record AsistenciaResumenDto(long Id, DateTime Entrada, DateTime? Salida, int DiferenciaEntrada, int? DiferenciaSalida, int? MinutosTrabajados);

public sealed record TurnoTrabajoDto(
    long Id, long EmpleadoId, string Empleado, long SucursalId, string Sucursal, long PuestoId, string Puesto, string PuestoColor,
    DateOnly Fecha, DateTime Inicio, DateTime Fin, int DescansoMinutos, int MinutosTrabajo, string Estado,
    string? Observaciones, bool Extraordinario, IReadOnlyList<string> Advertencias, AsistenciaResumenDto? Asistencia);

public sealed record HuecoDto(long PuestoId, string Puesto, DateOnly Fecha, string Desde, string Hasta, int Faltan);

public sealed record EmpleadoSemanaDto(
    long EmpleadoId, string Nombre, string EstadoLaboral, long? PuestoId, string? Puesto, decimal? HorasSemanales,
    int MinutosPlanificados, IReadOnlyList<FranjaDto> Disponibilidad);

public sealed record SemanaDto(
    long SucursalId, string Sucursal, DateOnly Desde, DateOnly Hasta,
    IReadOnlyList<EmpleadoSemanaDto> Empleados, IReadOnlyList<TurnoTrabajoDto> Turnos, IReadOnlyList<HuecoDto> Huecos,
    IReadOnlyList<PuestoDto> Puestos, int Borradores, int SinConfirmar, int SolicitudesPendientes, decimal? CostoEstimado);

/// <summary>Desde y Hasta "HH:mm" (si Hasta es menor, termina al día siguiente).</summary>
public sealed record PeticionTurno(
    long EmpleadoId, long SucursalId, long? PuestoId, DateOnly? Fecha, string? Desde, string? Hasta,
    int DescansoMinutos = 0, string? Observaciones = null, bool Extraordinario = false, string? Motivo = null);


public sealed record PeticionSemana(long SucursalId, DateOnly Desde);

public sealed record PeticionDuplicarSemana(long SucursalId, DateOnly Desde, DateOnly Hacia);

public sealed record ResultadoSemanaDto(int Afectados, int Omitidos, IReadOnlyList<string> Detalle);

// ---------------------------------------------------------------- Asistencia (revisión)
public sealed record DescansoDto(DateTime Inicio, DateTime? Fin);

public sealed record IncidenciaDto(
    long Id, long EmpleadoId, string Empleado, long? TurnoId, DateOnly Fecha, string Tipo, int? Minutos,
    string? Detalle, string? RegistradaPor, DateTime RegistradaEn);

/// <summary>
/// Una fila por turno (o por asistencia sin turno). Situación: PROXIMO, EN_CURSO, EN_DESCANSO, CUMPLIDO,
/// SIN_SALIDA, SIN_REGISTRO, AUSENCIA, SIN_TURNO o CANCELADO.
/// </summary>
public sealed record FilaAsistenciaDto(
    long? TurnoId, long? AsistenciaId, long EmpleadoId, string Empleado, string? Puesto, DateOnly Fecha,
    DateTime? InicioProgramado, DateTime? FinProgramado, DateTime? Entrada, DateTime? Salida,
    int? DiferenciaEntrada, int? DiferenciaSalida, int MinutosProgramados, int? MinutosTrabajados,
    IReadOnlyList<DescansoDto> Descansos, int ExtraMinutos, string? ExtraEstado, string Situacion,
    string? Origen, string? Observaciones, IReadOnlyList<IncidenciaDto> Incidencias);

public sealed record AsistenciaPeriodoDto(
    long SucursalId, DateOnly Desde, DateOnly Hasta, IReadOnlyList<FilaAsistenciaDto> Filas,
    int SolicitudesPendientes, int ExtrasPendientes, bool PuedeRevisar);

public sealed record PeticionIncidencia(long EmpleadoId, long SucursalId, long? TurnoId, DateOnly? Fecha, string? Tipo, string? Detalle);

/// <summary>Registro hecho por el encargado (el empleado se olvidó de fichar). Horas locales.</summary>
public sealed record PeticionAsistenciaManual(long? TurnoId, long? EmpleadoId, long? SucursalId, DateTime? Entrada, DateTime? Salida, string? Motivo);

/// <summary>Corrección de una asistencia ya registrada. Horas locales; null = no cambia.</summary>
public sealed record PeticionCorreccion(DateTime? Entrada, DateTime? Salida, string? Motivo);

public sealed record PeticionResolver(bool Aprobar, string? Respuesta, long? ReemplazoEmpleadoId = null);

// ---------------------------------------------------------------- Solicitudes
public sealed record SolicitudDto(
    long Id, long EmpleadoId, string Empleado, string Tipo, string Estado, long? TurnoId, string? Turno,
    long? AsistenciaId, DateOnly? Fecha, DateTime? NuevoInicio, DateTime? NuevoFin,
    long? ReemplazoEmpleadoId, string? Reemplazo, string Motivo, string? Respuesta,
    DateTime CreadaEn, string? ResueltaPor, DateTime? ResueltaEn);

/// <summary>
/// CAMBIO_HORARIO: TurnoId, NuevoInicio, NuevoFin. DIA_LIBRE: Fecha. REEMPLAZO: TurnoId (y opcional ReemplazoEmpleadoId).
/// CORRECCION_ASISTENCIA: AsistenciaId y NuevoInicio (entrada) y/o NuevoFin (salida). Horas locales.
/// </summary>
public sealed record PeticionSolicitud(
    string? Tipo, long? TurnoId, long? AsistenciaId, DateOnly? Fecha, DateTime? NuevoInicio, DateTime? NuevoFin,
    long? ReemplazoEmpleadoId, string? Motivo);

// ---------------------------------------------------------------- Historial
public sealed record HistorialDto(string Accion, string? Antes, string? Despues, string? Motivo, string? Usuario, DateTime OcurridoEn);

// ---------------------------------------------------------------- Horas y costos
public sealed record HorasEmpleadoDto(
    long EmpleadoId, string Nombre, string? Puesto, int TurnosProgramados, int TurnosCumplidos,
    int MinutosProgramados, int MinutosTrabajados, int Tardanzas, int MinutosTarde,
    int AusenciasJustificadas, int AusenciasInjustificadas, int SalidasAnticipadas,
    int MinutosExtraAprobados, int MinutosExtraPendientes, decimal? HorasPrevistas, decimal? CostoEstimado);

public sealed record HorasPeriodoDto(
    long SucursalId, DateOnly Desde, DateOnly Hasta, IReadOnlyList<HorasEmpleadoDto> Empleados,
    int MinutosProgramados, int MinutosTrabajados, decimal? CostoEstimado, decimal? Ventas, decimal? CostoSobreVentas, bool VeCostos);

// ---------------------------------------------------------------- Mi jornada
/// <summary>Estado: EN_TURNO, EN_DESCANSO, PUEDE_ENTRAR, PROXIMO o LIBRE.</summary>
public sealed record HoyDto(
    string Estado, string Mensaje, TurnoTrabajoDto? Turno, AsistenciaResumenDto? Asistencia, DateTime? DescansoDesde,
    bool PuedeEntrar, bool EntradaSinTurno, bool PuedeSalir, bool PuedeDescanso, DateTime Ahora);

public sealed record CompaneroDto(long EmpleadoId, string Nombre, string? Puesto);

public sealed record MiJornadaDto(
    long EmpleadoId, string Nombre, string? Puesto, long? SucursalId, HoyDto Hoy,
    IReadOnlyList<TurnoTrabajoDto> Turnos, IReadOnlyList<FilaAsistenciaDto> Recientes, IReadOnlyList<SolicitudDto> Solicitudes,
    IReadOnlyList<FranjaDto> Disponibilidad, IReadOnlyList<CompaneroDto> Companeros,
    int MinutosTrabajadosMes, int MinutosProgramadosMes);

public sealed record PeticionFichaje(string? Motivo = null, long? SucursalId = null);
