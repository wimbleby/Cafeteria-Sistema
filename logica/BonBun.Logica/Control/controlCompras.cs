
namespace BonBun.Control;

/*
 * CONTROL COMPRAS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre proveedores y órdenes de compra,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlCompras : controlBase
{
    // Atributos de instancia
    private readonly ServicioCompras servicio;

    // Constructores
    public controlCompras()
    {
        servicio = fabrica.ServicioCompras;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<ProveedorDto>>> proveedores()
    {
        if (await exigir(Permisos.ProveedoresGestionar, Permisos.ComprasGestionar, Permisos.ComprasAprobar) is { } error) return error;
        return await intentar(() => servicio.proveedores());
    }

    public async Task<Resultado<ProveedorDto>> crearProveedor(PeticionProveedor peticion)
    {
        if (await exigir(Permisos.ProveedoresGestionar) is { } error) return error;
        return await intentar(() => servicio.crearProveedor(peticion));
    }

    public async Task<Resultado<ProveedorDto>> actualizarProveedor(long id, PeticionProveedor peticion)
    {
        if (await exigir(Permisos.ProveedoresGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarProveedor(id, peticion));
    }

    public async Task<Resultado<IReadOnlyList<OrdenCompraResumenDto>>> ordenes(long sucursalId, string? estado)
    {
        if (await exigir(Permisos.ComprasGestionar, Permisos.ComprasAprobar, Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.listar(sucursalId, estado));
    }

    public async Task<Resultado<OrdenCompraDto>> orden(long id)
    {
        if (await exigir(Permisos.ComprasGestionar, Permisos.ComprasAprobar, Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.obtener(id));
    }

    public async Task<Resultado<OrdenCompraDto>> crear(PeticionOrdenCompra peticion)
    {
        if (await exigir(Permisos.ComprasGestionar) is { } error) return error;
        return await intentar(() => servicio.crear(peticion));
    }

    public async Task<Resultado<OrdenCompraDto>> actualizar(long id, PeticionOrdenCompra peticion)
    {
        if (await exigir(Permisos.ComprasGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizar(id, peticion));
    }

    /// <summary>Pasa la orden a "pendiente de aprobación".</summary>
    public async Task<Resultado<OrdenCompraDto>> enviar(long id)
    {
        if (await exigir(Permisos.ComprasGestionar) is { } error) return error;
        return await intentar(() => servicio.enviar(id));
    }

    public async Task<Resultado<OrdenCompraDto>> aprobar(long id)
    {
        if (await exigir(Permisos.ComprasAprobar) is { } error) return error;
        return await intentar(() => servicio.aprobar(id));
    }

    public async Task<Resultado<OrdenCompraDto>> rechazar(long id, PeticionMotivo peticion)
    {
        if (await exigir(Permisos.ComprasAprobar) is { } error) return error;
        return await intentar(() => servicio.rechazar(id, peticion));
    }

    public async Task<Resultado<OrdenCompraDto>> cancelar(long id, PeticionMotivo peticion)
    {
        if (await exigir(Permisos.ComprasGestionar) is { } error) return error;
        return await intentar(() => servicio.cancelar(id, peticion));
    }

    /// <summary>Registra la mercadería que llegó (entra al stock).</summary>
    public async Task<Resultado<OrdenCompraDto>> recibir(long id, PeticionRecepcion peticion)
    {
        if (await exigir(Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.recibir(id, peticion));
    }

    /// <summary>Insumos en el mínimo o por debajo, con la cantidad sugerida.</summary>
    public async Task<Resultado<IReadOnlyList<SugerenciaCompraDto>>> sugerencia(long sucursalId)
    {
        if (await exigir(Permisos.ComprasGestionar) is { } error) return error;
        return await intentar(() => servicio.sugerencia(sucursalId));
    }

    /// <summary>Último precio de cada proveedor para un insumo (para comparar).</summary>
    public async Task<Resultado<IReadOnlyList<PrecioProveedorDto>>> precios(long insumoId)
    {
        if (await exigir(Permisos.ComprasGestionar, Permisos.ComprasAprobar) is { } error) return error;
        return await intentar(() => servicio.precios(insumoId));
    }
}
