
namespace BonBun.Control;

/*
 * CONTROL MESAS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre mesas del salón,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlMesas : controlBase
{
    // Atributos de instancia
    private readonly ServicioMesas servicio;

    // Constructores
    public controlMesas()
    {
        servicio = fabrica.ServicioMesas;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<MesaDto>>> listar(long sucursalId)
    {
        if (await exigir(Permisos.MesasVer, Permisos.PedidosCrear) is { } error) return error;
        return await intentar(() => servicio.listar(sucursalId));
    }

    public async Task<Resultado<MesaDto>> crear(PeticionMesa peticion)
    {
        if (await exigir(Permisos.MesasGestionar) is { } error) return error;
        return await intentar(() => servicio.crear(peticion));
    }

    /// <summary>Crea varias mesas de una vez (las que ya existen se saltean).</summary>
    public async Task<Resultado<IReadOnlyList<MesaDto>>> crearLote(PeticionMesasLote peticion)
    {
        if (await exigir(Permisos.MesasGestionar) is { } error) return error;
        return await intentar(() => servicio.crearLote(peticion));
    }

    public async Task<Resultado<MesaDto>> actualizar(long id, PeticionMesa peticion)
    {
        if (await exigir(Permisos.MesasGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizar(id, peticion));
    }
}
