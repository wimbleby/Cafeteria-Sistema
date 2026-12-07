
namespace BonBun.Control;

/*
 * CONTROL MIFIDELIZACION
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre tarjeta y puntos del cliente,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlMiFidelizacion : controlBase
{
    // Atributos de instancia
    private readonly ServicioFidelizacion servicio;

    // Constructores
    public controlMiFidelizacion()
    {
        servicio = fabrica.ServicioFidelizacion;
    }

    // Comandos y consultas
    public async Task<Resultado<MiFidelizacionDto>> obtener()
    {
        if (await exigir(Permisos.FidelizacionPropia) is { } error) return error;
        return await intentar(() => servicio.miCuenta());
    }

    /// <summary>Canjea puntos por una recompensa: devuelve el cupón con su código.</summary>
    public async Task<Resultado<CuponDto>> canjear(PeticionCanje peticion)
    {
        if (await exigir(Permisos.FidelizacionPropia) is { } error) return error;
        return await intentar(() => servicio.canjear(peticion));
    }

    public async Task<Resultado<MiFidelizacionDto>> cumpleanos(PeticionCumpleanos peticion)
    {
        if (await exigir(Permisos.FidelizacionPropia) is { } error) return error;
        return await intentar(() => servicio.elegirCumpleanos(peticion));
    }

    /// <summary>Devuelve un cupón sin usar: vuelven los puntos que no vencieron.</summary>
    public async Task<Resultado<MiFidelizacionDto>> devolver(long id)
    {
        if (await exigir(Permisos.FidelizacionPropia) is { } error) return error;
        return await intentar(() => servicio.devolverMiCupon(id));
    }
}
