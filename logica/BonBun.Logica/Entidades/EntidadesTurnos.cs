namespace BonBun.Entidades;

// Entidades de la migración V016 (personal, turnos y asistencia).

public sealed class Puesto
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    /// <summary>Rol de empleado asociado: quien tiene ese rol recibe este puesto.</summary>
    public string? RolCodigo { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string Color { get; set; } = "#B5838D";
    public bool Critico { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

/// <summary>Empleado con sus datos laborales, para planificar y para los reportes.</summary>
public sealed class EmpleadoLaboral
{
    public long Id { get; set; }
    public long UsuarioId { get; set; }
    public string Nombre { get; set; } = "";
    public string Legajo { get; set; } = "";
    public string EstadoLaboral { get; set; } = "";
    public bool UsuarioActivo { get; set; }
    public long? PuestoId { get; set; }
    public string? Puesto { get; set; }
    public decimal? HorasSemanales { get; set; }
    public decimal? CostoHora { get; set; }
    public string? NotasLaborales { get; set; }
    public DateTime? FechaIngreso { get; set; }
    /// <summary>Sucursal principal (o la primera asignada).</summary>
    public long? SucursalId { get; set; }
}

public sealed class Disponibilidad
{
    public long Id { get; set; }
    public long EmpleadoId { get; set; }
    public int DiaSemana { get; set; }
    public TimeSpan Desde { get; set; }
    public TimeSpan Hasta { get; set; }
}

public sealed class CoberturaPuesto
{
    public long Id { get; set; }
    public long SucursalId { get; set; }
    public long PuestoId { get; set; }
    public int? DiaSemana { get; set; }
    public TimeSpan Desde { get; set; }
    public TimeSpan Hasta { get; set; }
    public int Minimo { get; set; } = 1;
}

public sealed class TurnoTrabajo
{
    public long Id { get; set; }
    public long EmpleadoId { get; set; }
    public long SucursalId { get; set; }
    public long PuestoId { get; set; }
    public DateTime Fecha { get; set; }
    /// <summary>Hora local de la sucursal.</summary>
    public DateTime Inicio { get; set; }
    public DateTime Fin { get; set; }
    public int DescansoMinutos { get; set; }
    public string Estado { get; set; } = "";
    public string? EstadoAnterior { get; set; }
    public string? Observaciones { get; set; }
    public bool Extraordinario { get; set; }
    public DateTime CreadoEn { get; set; }
    public long? CreadoPorId { get; set; }
    public DateTime ActualizadoEn { get; set; }
    public long? ActualizadoPorId { get; set; }

    // Solo al consultar.
    public string? Empleado { get; set; }
    public string? Puesto { get; set; }
    public string? PuestoColor { get; set; }
    public string? Sucursal { get; set; }
}

public sealed class Asistencia
{
    public long Id { get; set; }
    public long? TurnoId { get; set; }
    public long EmpleadoId { get; set; }
    public long SucursalId { get; set; }
    /// <summary>UTC.</summary>
    public DateTime Entrada { get; set; }
    public DateTime? Salida { get; set; }
    public string Origen { get; set; } = "EMPLEADO";
    public string? Observaciones { get; set; }
    public int ExtraMinutos { get; set; }
    public string? ExtraEstado { get; set; }
    public long? RevisadaPorId { get; set; }
    public DateTime? RevisadaEn { get; set; }
    public DateTime CreadaEn { get; set; }

    // Solo al consultar.
    public string? Empleado { get; set; }
}

public sealed class DescansoAsistencia
{
    public long Id { get; set; }
    public long AsistenciaId { get; set; }
    /// <summary>UTC.</summary>
    public DateTime Inicio { get; set; }
    public DateTime? Fin { get; set; }
}

public sealed class IncidenciaLaboral
{
    public long Id { get; set; }
    public long EmpleadoId { get; set; }
    public long SucursalId { get; set; }
    public long? TurnoId { get; set; }
    public DateTime Fecha { get; set; }
    public string Tipo { get; set; } = "";
    public int? Minutos { get; set; }
    public string? Detalle { get; set; }
    public long? RegistradaPorId { get; set; }
    public DateTime RegistradaEn { get; set; }

    // Solo al consultar.
    public string? Empleado { get; set; }
    public string? RegistradaPor { get; set; }
}

public sealed class SolicitudPersonal
{
    public long Id { get; set; }
    public long EmpleadoId { get; set; }
    public long SucursalId { get; set; }
    public string Tipo { get; set; } = "";
    public long? TurnoId { get; set; }
    public long? AsistenciaId { get; set; }
    public DateTime? Fecha { get; set; }
    /// <summary>Hora local (cambio de horario) o UTC (corrección de asistencia).</summary>
    public DateTime? NuevoInicio { get; set; }
    public DateTime? NuevoFin { get; set; }
    public long? ReemplazoEmpleadoId { get; set; }
    public string Motivo { get; set; } = "";
    public string Estado { get; set; } = "PENDIENTE";
    public string? Respuesta { get; set; }
    public DateTime CreadaEn { get; set; }
    public long? ResueltaPorId { get; set; }
    public DateTime? ResueltaEn { get; set; }

    // Solo al consultar.
    public string? Empleado { get; set; }
    public string? Reemplazo { get; set; }
    public string? ResueltaPor { get; set; }
}

public sealed class HistorialPersonal
{
    public long Id { get; set; }
    public string Entidad { get; set; } = "";
    public long EntidadId { get; set; }
    public long EmpleadoId { get; set; }
    public string Accion { get; set; } = "";
    public string? Antes { get; set; }
    public string? Despues { get; set; }
    public string? Motivo { get; set; }
    public long? UsuarioId { get; set; }
    public DateTime OcurridoEn { get; set; }

    // Solo al consultar.
    public string? Usuario { get; set; }
}
