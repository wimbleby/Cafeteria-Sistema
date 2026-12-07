
namespace BonBun.Control;

/*
 * CONTROL TURNOS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre puestos, equipo y planificación de turnos,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlTurnos : controlBase
{
    // Atributos de instancia
    private readonly ServicioTurnos servicio;

    // Constructores
    public controlTurnos()
    {
        servicio = fabrica.ServicioTurnos;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<PuestoDto>>> puestos()
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.TurnosGestionar, Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.puestos());
    }

    public async Task<Resultado<PuestoDto>> crearPuesto(PeticionPuesto peticion)
    {
        if (await exigir(Permisos.EmpleadosGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarPuesto(null, peticion));
    }

    public async Task<Resultado<PuestoDto>> actualizarPuesto(long id, PeticionPuesto peticion)
    {
        if (await exigir(Permisos.EmpleadosGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarPuesto(id, peticion));
    }

    public async Task<Resultado<EquipoDto>> equipo(long? sucursalId)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.TurnosGestionar, Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.equipo(sucursalId));
    }

    public async Task<Resultado<EmpleadoEquipoDto>> datosLaborales(long empleadoId, PeticionDatosLaborales peticion)
    {
        if (await exigir(Permisos.EmpleadosGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarDatosLaborales(empleadoId, peticion));
    }

    public async Task<Resultado<IReadOnlyList<FranjaDto>>> disponibilidad(long empleadoId, PeticionFranjas peticion)
    {
        if (await exigir(Permisos.EmpleadosGestionar, Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarDisponibilidad(empleadoId, peticion));
    }

    public async Task<Resultado<IReadOnlyList<CoberturaDto>>> cobertura(long sucursalId, PeticionCobertura peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarCobertura(sucursalId, peticion));
    }

    /// <summary>La semana (de lunes a domingo) que contiene la fecha "desde".</summary>
    public async Task<Resultado<SemanaDto>> semana(long? sucursalId, DateOnly? desde)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.semana(sucursalId, desde));
    }

    public async Task<Resultado<ResultadoSemanaDto>> duplicar(PeticionDuplicarSemana peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.duplicarSemana(peticion));
    }

    public async Task<Resultado<ResultadoSemanaDto>> publicar(PeticionSemana peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.publicarSemana(peticion));
    }

    public async Task<Resultado<ResultadoSemanaDto>> confirmar(PeticionSemana peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.confirmarSemana(peticion));
    }

    public async Task<Resultado<TurnoTrabajoDto>> crearTurno(PeticionTurno peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.crearTurno(peticion));
    }

    public async Task<Resultado<TurnoTrabajoDto>> modificarTurno(long id, PeticionTurno peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.modificarTurno(id, peticion));
    }

    public async Task<Resultado<TurnoTrabajoDto>> cancelarTurno(long id, PeticionMotivo peticion)
    {
        if (await exigir(Permisos.TurnosGestionar) is { } error) return error;
        return await intentar(() => servicio.cancelarTurno(id, peticion.Motivo));
    }

    public async Task<Resultado<IReadOnlyList<HistorialDto>>> historialTurno(long id)
    {
        if (await exigir(Permisos.TurnosGestionar, Permisos.AsistenciaRevisar) is { } error) return error;
        return await intentar(() => servicio.historialTurno(id));
    }
}
