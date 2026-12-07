
namespace BonBun.Control;

/*
 * CONTROL PERSONAL
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre ficha y documentos del empleado,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlPersonal : controlBase
{
    // Atributos de instancia
    private readonly ServicioPersonal servicio;

    // Constructores
    public controlPersonal()
    {
        servicio = fabrica.ServicioPersonal;
    }

    // Comandos y consultas
    public async Task<Resultado<FichaEmpleadoDto>> ficha(long usuarioId)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.UsuariosCrear) is { } error) return error;
        return await intentar(() => servicio.obtener(usuarioId));
    }

    public async Task<Resultado<FichaEmpleadoDto>> guardarFicha(long usuarioId, PeticionFichaEmpleado peticion)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.UsuariosCrear) is { } error) return error;
        return await intentar(() => servicio.guardar(usuarioId, peticion));
    }

    /// <summary>Adjunta un documento (PDF o imagen, hasta 5 MB). tipo: DNI, FICHA_MEDICA, CURRICULUM u OTRO.</summary>
    public async Task<Resultado<DocumentoEmpleadoDto>> subirDocumento(long usuarioId, string? tipo, string? descripcion, string nombreArchivo, byte[]? archivo)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.UsuariosCrear) is { } error) return error;
        if (archivo is null || archivo.Length == 0)
            return Error.Validacion(new ErroresValidacion().Agregar("archivo", "Elegí un archivo."));
        if (archivo.Length > ReglasPersonal.TamanoMaximoDocumento)
            return Error.Validacion(new ErroresValidacion().Agregar("archivo", "El archivo pesa más de 5 MB."));
        return await intentar(() => servicio.subirDocumento(usuarioId, tipo, descripcion, nombreArchivo, archivo));
    }

    /// <summary>Descarga un documento (queda registrado en la auditoría).</summary>
    public async Task<Resultado<ArchivoDocumento>> descargar(long id)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.UsuariosCrear) is { } error) return error;
        return await intentar(() => servicio.descargarDocumento(id));
    }

    public async Task<Resultado> borrarDocumento(long id)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.UsuariosCrear) is { } error) return error;
        return await intentar(() => servicio.borrarDocumento(id));
    }
}
