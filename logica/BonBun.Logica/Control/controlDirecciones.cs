
namespace BonBun.Control;

/*
 * CONTROL DIRECCIONES
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre direcciones de entrega del cliente,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlDirecciones : controlBase
{
    // Atributos de instancia
    private readonly ServicioDirecciones servicio;

    // Constructores
    public controlDirecciones()
    {
        servicio = fabrica.ServicioDirecciones;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<DireccionDto>>> listar()
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.listar());
    }

    public async Task<Resultado<DireccionDto>> crear(PeticionDireccion peticion)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.crear(peticion));
    }

    public async Task<Resultado<DireccionDto>> actualizar(long id, PeticionDireccion peticion)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.actualizar(id, peticion));
    }

    public async Task<Resultado> eliminar(long id)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.eliminar(id));
    }
}
