
namespace BonBun.Control;

/*
 * CONTROL SUCURSALES
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre sucursales,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlSucursales : controlBase
{
    // Atributos de instancia
    private readonly ServicioSucursales servicio;

    // Constructores
    public controlSucursales()
    {
        servicio = fabrica.ServicioSucursales;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<SucursalDetalleDto>>> listar()
    {
        if (await exigir(Permisos.SucursalesVer) is { } error) return error;
        return await intentar(async () => Resultado<IReadOnlyList<SucursalDetalleDto>>.Ok(await servicio.listar()));
    }

    public async Task<Resultado<SucursalDetalleDto>> crear(PeticionSucursal peticion)
    {
        if (await exigir(Permisos.SucursalesGestionar) is { } error) return error;
        return await intentar(() => servicio.crear(peticion));
    }

    public async Task<Resultado<SucursalDetalleDto>> actualizar(long id, PeticionSucursal peticion)
    {
        if (await exigir(Permisos.SucursalesGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizar(id, peticion));
    }

    /// <summary>Retiro y delivery: radio, envío fijo, envío gratis desde un monto y ubicación.</summary>
    public async Task<Resultado<SucursalDetalleDto>> delivery(long id, PeticionDeliverySucursal peticion)
    {
        if (await exigir(Permisos.PreciosGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarDelivery(id, peticion));
    }
}
