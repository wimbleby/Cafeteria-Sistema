
namespace BonBun.Control;

/*
 * CONTROL MIJORNADA
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre jornada del empleado (fichar entrada y salida),
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlMiJornada : controlBase
{
    // Atributos de instancia
    private readonly ServicioJornada servicio;

    // Constructores
    public controlMiJornada()
    {
        servicio = fabrica.ServicioJornada;
    }

    // Comandos y consultas
    public async Task<Resultado<MiJornadaDto>> obtener()
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.obtener());
    }

    public async Task<Resultado<MiJornadaDto>> entrada(PeticionFichaje? peticion)
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.entrada(peticion ?? new PeticionFichaje()));
    }

    public async Task<Resultado<MiJornadaDto>> descanso()
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.descanso());
    }

    public async Task<Resultado<MiJornadaDto>> salida()
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.salida());
    }

    public async Task<Resultado<IReadOnlyList<FranjaDto>>> disponibilidad(PeticionFranjas peticion)
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.guardarDisponibilidad(peticion));
    }

    public async Task<Resultado<SolicitudDto>> solicitar(PeticionSolicitud peticion)
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.crearSolicitud(peticion));
    }

    public async Task<Resultado<SolicitudDto>> cancelar(long id)
    {
        if (await exigir(Permisos.JornadaPropia) is { } error) return error;
        return await intentar(() => servicio.cancelarSolicitud(id));
    }
}
