namespace BonBun.Entidades;

// Entidades de la migración V013 (ficha del empleado).

public sealed class FichaEmpleado
{
    public long EmpleadoId { get; set; }
    public string? Dni { get; set; }
    public string? Cuil { get; set; }
    public DateTime? FechaNacimiento { get; set; }
    public string? Nacionalidad { get; set; }
    public string? Domicilio { get; set; }
    public string? Localidad { get; set; }
    public string? EmergenciaNombre { get; set; }
    public string? EmergenciaVinculo { get; set; }
    public string? EmergenciaTelefono { get; set; }
    public string? GrupoSanguineo { get; set; }
    public string? ObraSocial { get; set; }
    public string? ObraSocialNumero { get; set; }
    public string? SaludObservaciones { get; set; }
    public DateTime? AptoMedicoVence { get; set; }
    public DateTime ActualizadoEn { get; set; }
    public long? ActualizadoPorId { get; set; }
}

public sealed class DocumentoEmpleado
{
    public long Id { get; set; }
    public long EmpleadoId { get; set; }
    public string Tipo { get; set; } = "";
    public string NombreArchivo { get; set; } = "";
    public string TipoMime { get; set; } = "";
    public int TamanoBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public byte[] Contenido { get; set; } = [];
    public string? Descripcion { get; set; }
    public DateTime SubidoEn { get; set; }
    public long? SubidoPorId { get; set; }
    /// <summary>Nombre de quien lo subió (solo al listar).</summary>
    public string? SubidoPor { get; set; }
}
