
namespace BonBun.Control;

/*
 * CONTROL CAJA
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre cajas, turnos de caja y cobros,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlCaja : controlBase
{
    // Atributos de instancia
    private readonly ServicioCaja servicio;

    // Constructores
    public controlCaja()
    {
        servicio = fabrica.ServicioCaja;
    }

    // Comandos y consultas
    /// <summary>Cajas de la sucursal y, si están abiertas, su turno.</summary>
    public async Task<Resultado<IReadOnlyList<CajaDto>>> listarCajas(long sucursalId)
    {
        if (await exigir(Permisos.CajaOperar, Permisos.CajaSupervisar) is { } error) return error;
        return await intentar(() => servicio.listarCajas(sucursalId));
    }

    public async Task<Resultado<CajaDto>> crearCaja(PeticionCaja peticion)
    {
        if (await exigir(Permisos.CajaSupervisar) is { } error) return error;
        return await intentar(() => servicio.crearCaja(peticion));
    }

    public async Task<Resultado<TurnoDto>> abrirTurno(PeticionAbrirTurno peticion)
    {
        if (await exigir(Permisos.CajaOperar) is { } error) return error;
        return await intentar(() => servicio.abrirTurno(peticion));
    }

    public async Task<Resultado<Paginado<TurnoResumenDto>>> listarTurnos(long sucursalId, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.CajaOperar, Permisos.CajaSupervisar) is { } error) return error;
        return await intentar(() => servicio.listarTurnos(sucursalId, pagina, tamano));
    }

    public async Task<Resultado<TurnoDto>> obtenerTurno(long id)
    {
        if (await exigir(Permisos.CajaOperar, Permisos.CajaSupervisar) is { } error) return error;
        return await intentar(() => servicio.obtenerTurno(id));
    }

    public async Task<Resultado<TurnoDto>> movimiento(long id, PeticionMovimientoCaja peticion)
    {
        if (await exigir(Permisos.CajaOperar) is { } error) return error;
        return await intentar(() => servicio.registrarMovimiento(id, peticion));
    }

    public async Task<Resultado<TurnoDto>> cerrarTurno(long id, PeticionCerrarTurno peticion)
    {
        if (await exigir(Permisos.CajaOperar) is { } error) return error;
        return await intentar(() => servicio.cerrarTurno(id, peticion));
    }

    /// <summary>Pedidos de la sucursal con saldo (las mesas con la cuenta pedida, primero).</summary>
    public async Task<Resultado<IReadOnlyList<PorCobrarDto>>> porCobrar(long sucursalId)
    {
        if (await exigir(Permisos.CajaOperar) is { } error) return error;
        return await intentar(() => servicio.porCobrar(sucursalId));
    }

    /// <summary>Cobra un pedido con uno o varios medios. Mandá una claveIdempotencia para que reintentar no cobre dos veces.</summary>
    public async Task<Resultado<PedidoDto>> cobrar(PeticionCobro peticion)
    {
        if (await exigir(Permisos.CajaOperar) is { } error) return error;
        return await intentar(() => servicio.cobrar(peticion));
    }

    public async Task<Resultado<PedidoDto>> anularPago(long id, PeticionAnularPago peticion)
    {
        if (await exigir(Permisos.CajaSupervisar) is { } error) return error;
        return await intentar(() => servicio.anularPago(id, peticion));
    }
}
