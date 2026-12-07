namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Contratos (DTO) de entrada y salida. La API los expone en JSON con
// nombres camelCase. La app de Godot tiene sus propias copias en
// cliente-godot/scripts/Modelos/Contratos.cs: si cambiás uno, cambiá el otro.
// ---------------------------------------------------------------------

// ---------- Autenticación ----------

public sealed record PeticionLogin(string? Email, string? Password, string? Dispositivo);

public sealed record PeticionRefresco(string? TokenRefresco, string? Dispositivo);

public sealed record PeticionLogout(string? TokenRefresco);

public sealed record PeticionCambioPassword(string? PasswordActual, string? PasswordNueva, string? Dispositivo);

public sealed record PeticionRegistroCliente(
    string? Nombre,
    string? Apellido,
    string? Email,
    string? Password,
    string? Telefono,
    DateOnly? FechaNacimiento,
    bool AceptaComunicaciones,
    bool AceptaTerminos,
    string? Dispositivo,
    string? Apodo = null,
    string? CodigoInvitacion = null);

public sealed record RespuestaSesion(
    string TokenAcceso,
    DateTime TokenAccesoExpiraEn,
    string TokenRefresco,
    DateTime TokenRefrescoExpiraEn,
    PerfilUsuario Usuario);

public sealed record RolResumen(string Codigo, string Nombre);

public sealed record SucursalAsignada(long Id, string Codigo, string Nombre, bool EsPrincipal);

public sealed record PerfilCliente(DateOnly? FechaNacimiento, bool AceptaComunicaciones, DateTime RegistradoEn, long? SucursalPreferidaId,
    string? Apodo);

public sealed record PerfilEmpleado(string Legajo, string EstadoLaboral, DateOnly? FechaIngreso);

public sealed record PerfilUsuario(
    long Id,
    string Email,
    string Nombre,
    string Apellido,
    string? Telefono,
    string TipoCuenta,
    bool DebeCambiarPassword,
    DateTime? UltimoAccesoEn,
    IReadOnlyList<RolResumen> Roles,
    IReadOnlyList<string> Permisos,
    IReadOnlyList<SucursalAsignada> Sucursales,
    PerfilCliente? Cliente,
    PerfilEmpleado? Empleado)
{
    public string NombreCompleto => $"{Nombre} {Apellido}".Trim();
    public bool EsEmpleado => TipoCuenta == "EMPLEADO";
}

/// <summary>Lo que el backend necesita para validar cada petición autenticada.</summary>
public sealed record ContextoSeguridad(
    long UsuarioId,
    bool Activo,
    bool DebeCambiarPassword,
    string SelloSeguridad,
    string TipoCuenta,
    IReadOnlyList<string> Permisos,
    IReadOnlyList<long> SucursalIds);

// ---------- Usuarios ----------

public sealed record FiltroUsuarios(string? Busqueda, string? TipoCuenta, bool? Activo, int? Pagina, int? Tamano);

public sealed record UsuarioResumen(
    long Id,
    string Email,
    string Nombre,
    string Apellido,
    string TipoCuenta,
    bool Activo,
    bool Bloqueado,
    bool DebeCambiarPassword,
    DateTime? UltimoAccesoEn,
    IReadOnlyList<string> Roles,
    string? Legajo,
    string? SucursalPrincipal);

public sealed record DetalleUsuario(
    PerfilUsuario Perfil,
    bool Activo,
    bool Bloqueado,
    DateTime? BloqueadoHasta,
    DateTime CreadoEn);

public sealed record PeticionCrearEmpleado(
    string? Nombre,
    string? Apellido,
    string? Email,
    string? Telefono,
    string? Legajo,
    DateOnly? FechaIngreso,
    long? SucursalId,
    IReadOnlyList<string>? Roles,
    PeticionFichaEmpleado? Ficha = null);

public sealed record RespuestaCredencialTemporal(DetalleUsuario Usuario, string PasswordTemporal);

public sealed record PeticionAsignarRoles(IReadOnlyList<string>? Roles);

public sealed record PeticionCambioEstado(string? Motivo);

// ---------- Roles y permisos ----------

public sealed record PermisoDto(string Codigo, string Modulo, string Nombre, string? Descripcion, int Orden);

public sealed record RolDto(
    long Id,
    string Codigo,
    string Nombre,
    string? Descripcion,
    string TipoCuenta,
    bool EsSistema,
    bool Activo,
    int CantidadUsuarios,
    IReadOnlyList<string> Permisos,
    bool EditablePorMi,
    bool AsignablePorMi);

public sealed record PeticionCrearRol(string? Codigo, string? Nombre, string? Descripcion, string? TipoCuenta, IReadOnlyList<string>? Permisos);

public sealed record PeticionActualizarRol(string? Nombre, string? Descripcion, bool? Activo);

public sealed record PeticionPermisosRol(IReadOnlyList<string>? Permisos);

// ---------- Auditoría ----------

public sealed record FiltroAuditoria(string? Accion, string? Resultado, long? UsuarioId, DateTime? Desde, DateTime? Hasta, int? Pagina, int? Tamano);

public sealed record RegistroAuditoriaDto(
    long Id,
    DateTime OcurridoEn,
    long? UsuarioId,
    string? UsuarioNombre,
    long? SucursalId,
    string Accion,
    string? Entidad,
    string? EntidadId,
    string Resultado,
    string? Motivo,
    string? Detalle,
    string? Ip);

// ---------- Sucursales ----------

public sealed record SucursalDto(long Id, string Codigo, string Nombre, string? Direccion, string? Telefono, bool Activa);

// ---------- Salud ----------

public sealed record EstadoSalud(string Estado, string BaseDeDatos, string Version, DateTime Hora);
