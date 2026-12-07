
namespace BonBun.Control;

/*
 * CONTROL REPORTES
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre reportes,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlReportes : controlBase
{
    // Atributos de instancia
    private readonly ServicioReportes servicio;

    // Constructores
    public controlReportes()
    {
        servicio = fabrica.ServicioReportes;
    }

    // Comandos y consultas
    /// <summary>Panel principal: ventas, ticket promedio, cobros por medio, comparación con el período anterior.</summary>
    public async Task<Resultado<ResumenReporteDto>> resumen(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        if (await exigir(Permisos.ReportesSucursal, Permisos.ReportesGlobal) is { } error) return error;
        return await intentar(() => servicio.resumen(sucursalId, desde, hasta));
    }

    /// <summary>Ranking de productos (unidades, ingresos y margen), sin ventas, se venden juntos y por franja.</summary>
    public async Task<Resultado<ProductosReporteDto>> productos(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        if (await exigir(Permisos.ReportesSucursal, Permisos.ReportesGlobal) is { } error) return error;
        return await intentar(() => servicio.productos(sucursalId, desde, hasta));
    }

    /// <summary>Costo de cada receta con los costos actuales y su margen contra el precio (opcional: solo las que usan un insumo).</summary>
    public async Task<Resultado<IReadOnlyList<RentabilidadDto>>> rentabilidad(long? sucursalId, long? insumoId)
    {
        if (await exigir(Permisos.ReportesSucursal, Permisos.ReportesGlobal) is { } error) return error;
        return await intentar(() => servicio.rentabilidad(sucursalId, insumoId));
    }

    /// <summary>Mermas, compras por proveedor, fidelización, clientes y caja.</summary>
    public async Task<Resultado<ComplementariosDto>> complementarios(long? sucursalId, DateOnly? desde, DateOnly? hasta)
    {
        if (await exigir(Permisos.ReportesSucursal, Permisos.ReportesGlobal) is { } error) return error;
        return await intentar(() => servicio.complementarios(sucursalId, desde, hasta));
    }
}
