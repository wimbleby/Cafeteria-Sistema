
namespace BonBun.Control;

/*
 * CONTROL COMANDAS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre comandas de cocina y barra,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlComandas : controlBase
{
    // Atributos de instancia
    private readonly ServicioComandas servicio;

    // Constructores
    public controlComandas()
    {
        servicio = fabrica.ServicioComandas;
    }

    // Comandos y consultas
    /// <summary>Lo que hay que preparar en el sector (BARRA o COCINA), del más viejo al más nuevo, más lo listo de los últimos minutos.</summary>
    public async Task<Resultado<IReadOnlyList<ComandaDto>>> listar(long sucursalId, string? sector)
    {
        if (await exigir(Permisos.ComandasBarra, Permisos.ComandasCocina) is { } error) return error;
        return await intentar(() => servicio.listar(sucursalId, sector));
    }

    public async Task<Resultado> cambiarEstado(long itemId, PeticionEstadoItem peticion)
    {
        if (await exigir(Permisos.ComandasBarra, Permisos.ComandasCocina) is { } error) return error;
        return await intentar(() => servicio.cambiarEstadoItem(itemId, peticion));
    }

    /// <summary>Se tiró un producto (salió mal): merma de sus insumos y vuelve a "por preparar".</summary>
    public async Task<Resultado> desechar(long itemId, PeticionDesechar peticion)
    {
        if (await exigir(Permisos.ComandasBarra, Permisos.ComandasCocina) is { } error) return error;
        return await intentar(() => servicio.desechar(itemId, peticion));
    }

    /// <summary>Marca listo todo lo del sector en ese pedido.</summary>
    public async Task<Resultado> marcarListo(long pedidoId, string? sector)
    {
        if (await exigir(Permisos.ComandasBarra, Permisos.ComandasCocina) is { } error) return error;
        return await intentar(() => servicio.marcarListo(pedidoId, sector));
    }
}
