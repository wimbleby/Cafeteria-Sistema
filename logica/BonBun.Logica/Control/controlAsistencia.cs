
namespace BonBun.Control;

/*
 * CONTROL ASISTENCIA
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre asistencia, solicitudes y horas,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlAsistencia : controlBase
{
    // Atributos de instancia
    private readonly ServicioAsistencia servicio;

    // Constructores
    public controlAsistencia()
    {
        servicio = fabrica.ServicioAsistencia;
    }

    // Comandos y consultas
    public async Task<Resultado<AsistenciaPeriodoDto>> periodo(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.periodo(sucursalId, desde, hasta));
    }

    public async Task<Resultado<FilaAsistenciaDto>> manual(PeticionAsistenciaManual peticion)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.registrarManual(peticion));
    }

    public async Task<Resultado<FilaAsistenciaDto>> corregir(long id, PeticionCorreccion peticion)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.corregir(id, peticion));
    }

    public async Task<Resultado<FilaAsistenciaDto>> extra(long id, PeticionResolver peticion)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.resolverExtra(id, peticion));
    }

    public async Task<Resultado<IReadOnlyList<HistorialDto>>> historial(long id)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.historialAsistencia(id));
    }

    public async Task<Resultado<IncidenciaDto>> incidencia(PeticionIncidencia peticion)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.registrarIncidencia(peticion));
    }

    public async Task<Resultado<IReadOnlyList<SolicitudDto>>> solicitudes(long? sucursalId, string? estado)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.solicitudes(sucursalId, estado));
    }

    public async Task<Resultado<SolicitudDto>> resolver(long id, PeticionResolver peticion)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.resolverSolicitud(id, peticion));
    }

    public async Task<Resultado<HorasPeriodoDto>> horas(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        if (await exigir(Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.horas(sucursalId, desde, hasta));
    }
}
