
namespace BonBun.Control;

/*
 * CONTROL INVENTARIO
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre inventario e insumos,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlInventario : controlBase
{
    // Atributos de instancia
    private readonly ServicioInventario servicio;

    // Constructores
    public controlInventario()
    {
        servicio = fabrica.ServicioInventario;
    }

    // Comandos y consultas
    /// <summary>Todos los insumos con su existencia y mínimo en la sucursal.</summary>
    public async Task<Resultado<IReadOnlyList<ExistenciaDto>>> existencias(long sucursalId)
    {
        if (await exigir(Permisos.InventarioVer) is { } error) return error;
        return await intentar(() => servicio.existencias(sucursalId));
    }

    public async Task<Resultado<ExistenciaDto>> crearInsumo(long sucursalId, PeticionInsumo peticion)
    {
        if (await exigir(Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.crearInsumo(sucursalId, peticion));
    }

    public async Task<Resultado<ExistenciaDto>> actualizarInsumo(long id, long sucursalId, PeticionInsumo peticion)
    {
        if (await exigir(Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizarInsumo(sucursalId, id, peticion));
    }

    public async Task<Resultado<ExistenciaDto>> minimo(long id, PeticionMinimo peticion)
    {
        if (await exigir(Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarMinimo(id, peticion));
    }

    public async Task<Resultado<ExistenciaDto>> merma(PeticionMerma peticion)
    {
        if (await exigir(Permisos.InventarioGestionar) is { } error) return error;
        return await intentar(() => servicio.registrarMerma(peticion));
    }

    /// <summary>Conteo físico: la existencia pasa a ser lo contado.</summary>
    public async Task<Resultado<ExistenciaDto>> ajuste(PeticionAjuste peticion)
    {
        if (await exigir(Permisos.InventarioAjustar) is { } error) return error;
        return await intentar(() => servicio.ajustar(peticion));
    }

    public async Task<Resultado<Paginado<MovimientoInventarioDto>>> movimientos(long sucursalId, long? insumoId, string? tipo, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.InventarioVer) is { } error) return error;
        return await intentar(() => servicio.movimientos(sucursalId, insumoId, tipo, pagina, tamano));
    }

    public async Task<Resultado<AlertasInventarioDto>> alertas(long sucursalId)
    {
        if (await exigir(Permisos.InventarioVer) is { } error) return error;
        return await intentar(() => servicio.alertas(sucursalId));
    }

    public async Task<Resultado<RecetasDto>> recetas()
    {
        if (await exigir(Permisos.RecetasVer) is { } error) return error;
        return await intentar(() => servicio.recetas());
    }

    public async Task<Resultado<RecetasDto>> recetaVariante(long varianteId, PeticionReceta peticion)
    {
        if (await exigir(Permisos.RecetasGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarRecetaVariante(varianteId, peticion));
    }

    public async Task<Resultado<RecetasDto>> recetaComplemento(long complementoId, PeticionReceta peticion)
    {
        if (await exigir(Permisos.RecetasGestionar) is { } error) return error;
        return await intentar(() => servicio.guardarRecetaComplemento(complementoId, peticion));
    }
}
