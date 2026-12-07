
namespace BonBun.Control;

/*
 * CONTROL PROMOCIONES
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre promociones,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlPromociones : controlBase
{
    // Atributos de instancia
    private readonly ServicioPromociones servicio;

    // Constructores
    public controlPromociones()
    {
        servicio = fabrica.ServicioPromociones;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<PromocionDto>>> listar()
    {
        if (await exigir(Permisos.PromocionesGestionar) is { } error) return error;
        return await intentar(() => servicio.listar());
    }

    public async Task<Resultado<PromocionDto>> obtener(long id)
    {
        if (await exigir(Permisos.PromocionesGestionar) is { } error) return error;
        return await intentar(() => servicio.obtener(id));
    }

    public async Task<Resultado<PromocionDto>> crear(PeticionPromocion peticion)
    {
        if (await exigir(Permisos.PromocionesGestionar) is { } error) return error;
        return await intentar(() => servicio.crear(peticion));
    }

    public async Task<Resultado<PromocionDto>> actualizar(long id, PeticionPromocion peticion)
    {
        if (await exigir(Permisos.PromocionesGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizar(id, peticion));
    }

    public async Task<Resultado<PromocionDto>> activar(long id)
    {
        if (await exigir(Permisos.PromocionesGestionar) is { } error) return error;
        return await intentar(() => servicio.cambiarEstado(id, true));
    }

    public async Task<Resultado<PromocionDto>> pausar(long id)
    {
        if (await exigir(Permisos.PromocionesGestionar) is { } error) return error;
        return await intentar(() => servicio.cambiarEstado(id, false));
    }
}
