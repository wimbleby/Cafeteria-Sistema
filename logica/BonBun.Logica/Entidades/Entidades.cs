namespace BonBun.Entidades;

// Entidades que reflejan las tablas de la migración V001.
// Las propiedades usan PascalCase; el acceso a datos traduce snake_case
// (por ejemplo, "email_normalizado" -> EmailNormalizado).

public sealed class Usuario
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string EmailNormalizado { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Apellido { get; set; } = "";
    public string? Telefono { get; set; }
    public string TipoCuenta { get; set; } = "";
    public bool Activo { get; set; }
    public bool DebeCambiarPassword { get; set; }
    public int IntentosFallidos { get; set; }
    public DateTime? BloqueadoHasta { get; set; }
    public string SelloSeguridad { get; set; } = "";
    public DateTime? PasswordCambiadaEn { get; set; }
    public DateTime? UltimoAccesoEn { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
    public long? CreadoPorId { get; set; }

    public string NombreCompleto => $"{Nombre} {Apellido}".Trim();

    public bool EstaBloqueado(DateTime ahoraUtc) => BloqueadoHasta is { } hasta && hasta > ahoraUtc;
}

public sealed class Cliente
{
    public long Id { get; set; }
    public long UsuarioId { get; set; }
    public string? Apodo { get; set; }
    public DateTime? FechaNacimiento { get; set; }
    public bool AceptaComunicaciones { get; set; }
    public DateTime? ConsentimientoComunicacionesEn { get; set; }
    public DateTime TerminosAceptadosEn { get; set; }
    public long? SucursalPreferidaId { get; set; }
    public string? NotasPreferencias { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

public sealed class Empleado
{
    public long Id { get; set; }
    public long UsuarioId { get; set; }
    public string Legajo { get; set; } = "";
    public DateTime? FechaIngreso { get; set; }
    public string EstadoLaboral { get; set; } = "";
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

public sealed class Sucursal
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string? Direccion { get; set; }
    public string? Ciudad { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string ZonaHoraria { get; set; } = "";
    public bool Activa { get; set; }
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
    public bool RetiroActivo { get; set; } = true;
    public bool DeliveryActivo { get; set; }
    public decimal DeliveryRadioKm { get; set; } = 4m;
    public decimal DeliveryCosto { get; set; }
    public decimal? DeliveryGratisDesde { get; set; }
}

public sealed class Rol
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string TipoCuenta { get; set; } = "";
    public bool EsSistema { get; set; }
    public bool Activo { get; set; }
}

public sealed class Permiso
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    public string Modulo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public int Orden { get; set; }
}

public sealed class Sesion
{
    public long Id { get; set; }
    public long UsuarioId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreadaEn { get; set; }
    public DateTime ExpiraEn { get; set; }
    public DateTime? UltimoUsoEn { get; set; }
    public DateTime? RevocadaEn { get; set; }
    public string? MotivoRevocacion { get; set; }
    public long? ReemplazadaPorId { get; set; }
    public string? Ip { get; set; }
    public string? Dispositivo { get; set; }

    public bool EstaVigente(DateTime ahoraUtc) => RevocadaEn is null && ExpiraEn > ahoraUtc;
}

public sealed class RegistroAuditoria
{
    public long Id { get; set; }
    public DateTime OcurridoEn { get; set; }
    public long? UsuarioId { get; set; }
    public long? SucursalId { get; set; }
    public string Accion { get; set; } = "";
    public string? Entidad { get; set; }
    public string? EntidadId { get; set; }
    public string Resultado { get; set; } = "";
    public string? Motivo { get; set; }
    public string? Detalle { get; set; }
    public string? Ip { get; set; }
}
