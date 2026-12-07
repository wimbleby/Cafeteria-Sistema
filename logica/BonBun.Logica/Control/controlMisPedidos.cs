
namespace BonBun.Control;

/*
 * CONTROL MISPEDIDOS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre pedidos del cliente desde la app,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlMisPedidos : controlBase
{
    // Atributos de instancia
    private readonly ServicioPedidos servicio;

    // Constructores
    public controlMisPedidos()
    {
        servicio = fabrica.ServicioPedidos;
    }

    // Comandos y consultas
    public async Task<Resultado<CotizacionPedidoDto>> cotizar(PeticionPedidoCliente peticion)
    {
        if (await exigir(Permisos.PedidosPropios) is { } error) return error;
        return await intentar(() => servicio.cotizarCliente(peticion));
    }

    public async Task<Resultado<PedidoDto>> crear(PeticionPedidoCliente peticion)
    {
        if (await exigir(Permisos.PedidosPropios) is { } error) return error;
        return await intentar(() => servicio.crearCliente(peticion));
    }

    public async Task<Resultado<Paginado<PedidoResumenDto>>> listar(int? pagina, int? tamano)
    {
        if (await exigir(Permisos.PedidosPropios) is { } error) return error;
        return await intentar(() => servicio.listarMisPedidos(pagina, tamano));
    }

    public async Task<Resultado<PedidoDto>> cancelar(long id)
    {
        if (await exigir(Permisos.PedidosPropios) is { } error) return error;
        return await intentar(() => servicio.cancelarMio(id));
    }
}
