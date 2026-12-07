namespace BonBun.Contratos;

// ---------------------------------------------------------------------
// Ficha del empleado (datos reales, salud y documentos).
// Copias en cliente-godot/scripts/Modelos/ContratosPersonal.cs.
// ---------------------------------------------------------------------

/// <summary>
/// Datos de la ficha. Los de salud (grupo sanguíneo, obra social, observaciones
/// y apto médico) solo se guardan si quien envía tiene "personal.datos_sensibles";
/// si no, se conservan los que había.
/// </summary>
public sealed record PeticionFichaEmpleado(
    string? Dni, string? Cuil, DateOnly? FechaNacimiento, string? Nacionalidad, string? Domicilio, string? Localidad,
    string? EmergenciaNombre, string? EmergenciaVinculo, string? EmergenciaTelefono,
    string? GrupoSanguineo, string? ObraSocial, string? ObraSocialNumero, string? SaludObservaciones, DateOnly? AptoMedicoVence);

public sealed record DocumentoEmpleadoDto(
    long Id, string Tipo, string NombreArchivo, string TipoMime, int TamanoBytes, string? Descripcion, DateTime SubidoEn, string? SubidoPor);

/// <summary>
/// La ficha como la ve quien la consulta. Si no tiene el permiso de datos
/// sensibles, los campos de salud vienen vacíos y <see cref="VeSalud"/> es false
/// (y no aparecen las fichas médicas entre los documentos).
/// </summary>
public sealed record FichaEmpleadoDto(
    long UsuarioId, string NombreCompleto, string Email, string? Telefono, string Legajo, DateOnly? FechaIngreso, string EstadoLaboral,
    string? Dni, string? Cuil, DateOnly? FechaNacimiento, int? Edad, string? Nacionalidad, string? Domicilio, string? Localidad,
    string? EmergenciaNombre, string? EmergenciaVinculo, string? EmergenciaTelefono,
    bool VeSalud, string? GrupoSanguineo, string? ObraSocial, string? ObraSocialNumero, string? SaludObservaciones,
    DateOnly? AptoMedicoVence, bool AptoVencido,
    IReadOnlyList<DocumentoEmpleadoDto> Documentos, IReadOnlyList<string> Faltantes, DateTime? ActualizadoEn, bool PuedeEditar);

/// <summary>Archivo para descargar.</summary>
public sealed record ArchivoDocumento(string NombreArchivo, string TipoMime, byte[] Contenido);
