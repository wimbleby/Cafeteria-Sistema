
namespace BonBun.Control;

/*
 * CONTROL FIDELIZACION
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre programa de fidelización (atención en el local),
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlFidelizacion : controlBase
{
    // Atributos de instancia
    private readonly ServicioFidelizacion servicio;

    // Constructores
    public controlFidelizacion()
    {
        servicio = fabrica.ServicioFidelizacion;
    }

    // Comandos y consultas
    public async Task<Resultado<ProgramaFidelizacionDto>> programa()
    {
        if (await exigir(Permisos.FidelizacionGestionar, Permisos.FidelizacionAtender, Permisos.FidelizacionPremium) is { } error) return error;
        return await intentar(() => servicio.programa());
    }

    public async Task<Resultado<ProgramaFidelizacionDto>> guardarPrograma(PeticionProgramaFidelizacion peticion)
    {
        if (await exigir(Permisos.FidelizacionGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarPrograma(peticion));
    }

    public async Task<Resultado<IReadOnlyList<RecompensaDto>>> recompensas()
    {
        if (await exigir(Permisos.FidelizacionGestionar, Permisos.FidelizacionAtender, Permisos.FidelizacionPremium) is { } error) return error;
        return await intentar(() => servicio.recompensas());
    }

    public async Task<Resultado<RecompensaDto>> crearRecompensa(PeticionRecompensa peticion)
    {
        if (await exigir(Permisos.FidelizacionGestionar) is { } error) return error;
        return await intentar(() => servicio.crearRecompensa(peticion));
    }

    public async Task<Resultado<RecompensaDto>> actualizarRecompensa(long id, PeticionRecompensa peticion)
    {
        if (await exigir(Permisos.FidelizacionGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarRecompensa(id, peticion));
    }

    /// <summary>Busca clientes por nombre, apodo, email o código de tarjeta.</summary>
    public async Task<Resultado<IReadOnlyList<ClienteProgramaDto>>> buscar(string? texto)
    {
        if (await exigir(Permisos.FidelizacionGestionar, Permisos.FidelizacionAtender, Permisos.FidelizacionPremium) is { } error) return error;
        return await intentar(() => servicio.buscarClientes(texto));
    }

    public async Task<Resultado<ClienteProgramaDetalleDto>> cliente(long usuarioId)
    {
        if (await exigir(Permisos.FidelizacionGestionar, Permisos.FidelizacionAtender, Permisos.FidelizacionPremium) is { } error) return error;
        return await intentar(() => servicio.cliente(usuarioId));
    }

    /// <summary>Da o quita el premium (tarjeta de cliente recurrente).</summary>
    public async Task<Resultado<ClienteProgramaDetalleDto>> premium(long usuarioId, PeticionPremium peticion)
    {
        if (await exigir(Permisos.FidelizacionPremium) is { } error) return error;
        return await intentar(() => servicio.premium(usuarioId, peticion));
    }

    public async Task<Resultado<ClienteProgramaDetalleDto>> ajustar(long usuarioId, PeticionAjustePuntos peticion)
    {
        if (await exigir(Permisos.FidelizacionGestionar) is { } error) return error;
        return await intentar(() => servicio.ajustarPuntos(usuarioId, peticion));
    }

    public async Task<Resultado<CuponDto>> cupon(string codigo)
    {
        if (await exigir(Permisos.FidelizacionGestionar, Permisos.FidelizacionAtender) is { } error) return error;
        return await intentar(() => servicio.cuponPorCodigo(codigo));
    }

    /// <summary>Entrega en mano un objeto canjeado (sticker, libreta, peluche…).</summary>
    public async Task<Resultado<CuponDto>> entregar(PeticionCodigo peticion)
    {
        if (await exigir(Permisos.FidelizacionAtender) is { } error) return error;
        return await intentar(() => servicio.entregarObjeto(peticion));
    }

    public async Task<Resultado<ClienteProgramaDetalleDto>> anular(long id, PeticionMotivo peticion)
    {
        if (await exigir(Permisos.FidelizacionGestionar) is { } error) return error;
        return await intentar(() => servicio.anularCupon(id, peticion));
    }
}
