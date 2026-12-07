
namespace BonBun.Seguridad;

/*
 * CONTEXTO DEL USUARIO
 * <<Responsabilidades>>
 * Datos del usuario que pide la operación: quién es, qué permisos tiene y en qué
 * sucursales trabaja. Antes de cada operación la clase control lo actualiza leyendo
 * la base, así un cambio de roles o permisos se aplica en el momento.
 */
public sealed class ContextoUsuario
{
    // Atributos de instancia
    private readonly ServicioPerfiles perfiles;
    private readonly GeneradorTokens tokens;
    private long? usuarioId;
    private bool debeCambiarPassword;
    private IReadOnlySet<string> permisos = new HashSet<string>();
    private IReadOnlyList<long> sucursalIds = [];

    // Constructores
    public ContextoUsuario(ServicioPerfiles perfiles, GeneradorTokens tokens)
    {
        this.perfiles = perfiles;
        this.tokens = tokens;
    }

    // Propiedades (consultas)
    public long? UsuarioId => usuarioId;
    public bool EstaAutenticado => usuarioId is not null;
    public bool DebeCambiarPassword => debeCambiarPassword;
    public IReadOnlySet<string> Permisos => permisos;
    public IReadOnlyList<long> SucursalIds => sucursalIds;
    /// <summary>Equipo desde donde se usa el sistema (se guarda en la auditoría).</summary>
    public string? Ip => "local";

    public bool Tiene(string permiso) => permisos.Contains(permiso);

    // Comandos

    /// <summary>
    /// Vuelve a leer de la base los datos del usuario de la sesión actual. Si la cuenta se
    /// desactivó o cambió la contraseña (cambia el sello), la sesión deja de valer.
    /// </summary>
    public async Task actualizar()
    {
        limpiar();
        GeneradorTokens.DatosToken? datos = tokens.obtener(SesionActual.token);
        if (datos is null) return;
        ContextoSeguridad? seguridad = await perfiles.obtenerContextoSeguridad(datos.UsuarioId);
        if (seguridad is null || !seguridad.Activo || !string.Equals(seguridad.SelloSeguridad, datos.Sello, StringComparison.Ordinal))
            return;
        usuarioId = seguridad.UsuarioId;
        debeCambiarPassword = seguridad.DebeCambiarPassword;
        permisos = seguridad.Permisos.ToHashSet(StringComparer.Ordinal);
        sucursalIds = seguridad.SucursalIds;
    }

    private void limpiar()
    {
        usuarioId = null;
        debeCambiarPassword = false;
        permisos = new HashSet<string>();
        sucursalIds = [];
    }
}
