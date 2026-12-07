
namespace BonBun.Control;

/*
 * CONTROL PEDIDOS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre pedidos del local,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlPedidos : controlBase
{
    // Atributos de instancia
    private readonly ServicioPedidos servicio;
    private readonly ServicioCaja caja;

    // Constructores
    public controlPedidos()
    {
        servicio = fabrica.ServicioPedidos;
        caja = fabrica.ServicioCaja;
    }

    // Comandos y consultas
    public async Task<Resultado<Paginado<PedidoResumenDto>>> listar(long? sucursalId, bool? activos, string? canal, string? estado, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.PedidosVer) is { } error) return error;
        return await intentar(() => servicio.listar(new FiltroPedidos(sucursalId, activos, canal, estado, pagina, tamano)));
    }

    /// <summary>El personal ve los de sus sucursales; un cliente, los suyos.</summary>
    public async Task<Resultado<PedidoDto>> obtener(long id)
    {
        if (await exigir(Permisos.PedidosVer, Permisos.PedidosPropios) is { } error) return error;
        return await intentar(() => servicio.obtener(id));
    }

    /// <summary>Abre una mesa o carga un pedido de mostrador. Mandá una claveIdempotencia para que reintentar no lo duplique.</summary>
    public async Task<Resultado<PedidoDto>> crear(PeticionPedidoLocal peticion)
    {
        if (await exigir(Permisos.PedidosCrear) is { } error) return error;
        return await intentar(() => servicio.crearLocal(peticion));
    }

    public async Task<Resultado<PedidoDto>> agregarItems(long id, PeticionAgregarItems peticion)
    {
        if (await exigir(Permisos.PedidosCrear) is { } error) return error;
        return await intentar(() => servicio.agregarItems(id, peticion));
    }

    public async Task<Resultado<PedidoDto>> anularItem(long id, long itemId, PeticionAnularItem peticion)
    {
        if (await exigir(Permisos.PedidosCancelar) is { } error) return error;
        return await intentar(() => servicio.anularItem(id, itemId, peticion));
    }

    /// <summary>El mozo llevó a la mesa los productos listos.</summary>
    public async Task<Resultado<PedidoDto>> entregarListos(long id)
    {
        if (await exigir(Permisos.PedidosCrear) is { } error) return error;
        return await intentar(() => servicio.entregarListos(id));
    }

    /// <summary>Ticket no fiscal del pedido (el equipo de la sucursal o el cliente dueño).</summary>
    public async Task<Resultado<TicketDto>> ticket(long id)
    {
        if (await exigir(Permisos.PedidosVer, Permisos.CajaOperar, Permisos.PedidosPropios) is { } error) return error;
        return await intentar(() => caja.ticket(id));
    }

    /// <summary>Cambia el estado. Cada transición exige su permiso (ver ServicioPedidos).</summary>
    public async Task<Resultado<PedidoDto>> cambiarEstado(long id, PeticionCambioEstadoPedido peticion)
    {
        if (await exigir(Permisos.PedidosCrear, Permisos.PedidosGestionar, Permisos.PedidosCancelar) is { } error) return error;
        return await intentar(() => servicio.cambiarEstado(id, peticion));
    }

    /// <summary>Identifica al cliente con el código de su tarjeta (QR): el pedido suma sus puntos.</summary>
    public async Task<Resultado<PedidoDto>> identificarCliente(long id, PeticionCodigo peticion)
    {
        if (await exigir(Permisos.FidelizacionAtender) is { } error) return error;
        return await intentar(() => servicio.identificarCliente(id, peticion));
    }

    public async Task<Resultado<PedidoDto>> quitarCliente(long id)
    {
        if (await exigir(Permisos.FidelizacionAtender) is { } error) return error;
        return await intentar(() => servicio.quitarCliente(id));
    }

    /// <summary>Aplica un cupón (de producto o de descuento) con su código.</summary>
    public async Task<Resultado<PedidoDto>> aplicarCupon(long id, PeticionCodigo peticion)
    {
        if (await exigir(Permisos.FidelizacionAtender) is { } error) return error;
        return await intentar(() => servicio.aplicarCupon(id, peticion));
    }

    public async Task<Resultado<PedidoDto>> quitarCupon(long id, long cuponId)
    {
        if (await exigir(Permisos.FidelizacionAtender) is { } error) return error;
        return await intentar(() => servicio.quitarCupon(id, cuponId));
    }

    /// <summary>Promociones con código o manuales que se pueden cargar en este pedido.</summary>
    public async Task<Resultado<IReadOnlyList<PromocionDisponibleDto>>> promocionesDisponibles(long id)
    {
        if (await exigir(Permisos.PromocionesAplicar) is { } error) return error;
        return await intentar(() => servicio.promocionesDisponibles(id));
    }

    /// <summary>Carga una promoción: por código, o una manual (id y motivo). Si no aplica, no queda cargada y dice por qué.</summary>
    public async Task<Resultado<PedidoDto>> aplicarPromocion(long id, PeticionAplicarPromocion peticion)
    {
        if (await exigir(Permisos.PromocionesAplicar) is { } error) return error;
        return await intentar(() => servicio.aplicarPromocion(id, peticion));
    }

    public async Task<Resultado<PedidoDto>> quitarPromocion(long id, long promocionId)
    {
        if (await exigir(Permisos.PromocionesAplicar) is { } error) return error;
        return await intentar(() => servicio.quitarPromocion(id, promocionId));
    }
}
