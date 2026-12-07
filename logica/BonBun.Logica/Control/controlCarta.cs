
namespace BonBun.Control;

/*
 * CONTROL CARTA
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre carta para los clientes,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlCarta : controlBase
{
    // Atributos de instancia
    private readonly ServicioCarta servicio;

    // Constructores
    public controlCarta()
    {
        servicio = fabrica.ServicioCarta;
    }

    // Comandos y consultas
    public async Task<Resultado<CartaDto>> obtener(long? sucursalId)
    {
        if (await exigir(Permisos.CatalogoVer) is { } error) return error;
        return await intentar(() => servicio.obtener(sucursalId));
    }

    public async Task<Resultado<IReadOnlyList<SucursalCartaDto>>> sucursales()
    {
        if (await exigir(Permisos.CatalogoVer) is { } error) return error;
        return await intentar(async () => Resultado<IReadOnlyList<SucursalCartaDto>>.Ok(await servicio.listarSucursales()));
    }

    public async Task<Resultado<CotizacionDto>> cotizar(PeticionCotizacion peticion)
    {
        if (await exigir(Permisos.CatalogoVer) is { } error) return error;
        return await intentar(() => servicio.cotizar(peticion));
    }
}
