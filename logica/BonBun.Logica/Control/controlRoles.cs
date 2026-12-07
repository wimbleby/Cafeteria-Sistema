
namespace BonBun.Control;

/*
 * CONTROL ROLES
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre roles y permisos,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlRoles : controlBase
{
    // Atributos de instancia
    private readonly ServicioRoles servicio;

    // Constructores
    public controlRoles()
    {
        servicio = fabrica.ServicioRoles;
    }

    // Comandos y consultas
    public async Task<Resultado<IReadOnlyList<RolDto>>> listar()
    {
        if (await exigir(Permisos.RolesVer) is { } error) return error;
        return await intentar(async () => Resultado<IReadOnlyList<RolDto>>.Ok(await servicio.listarRoles()));
    }

    public async Task<Resultado<IReadOnlyList<PermisoDto>>> listarPermisos()
    {
        if (await exigir(Permisos.RolesVer) is { } error) return error;
        return await intentar(async () => Resultado<IReadOnlyList<PermisoDto>>.Ok(await servicio.listarPermisos()));
    }

    public async Task<Resultado<RolDto>> crear(PeticionCrearRol peticion)
    {
        if (await exigir(Permisos.RolesGestionar) is { } error) return error;
        return await intentar(() => servicio.crear(peticion));
    }

    public async Task<Resultado<RolDto>> actualizar(long id, PeticionActualizarRol peticion)
    {
        if (await exigir(Permisos.RolesGestionar) is { } error) return error;
        return await intentar(() => servicio.actualizar(id, peticion));
    }

    public async Task<Resultado<RolDto>> cambiarPermisos(long id, PeticionPermisosRol peticion)
    {
        if (await exigir(Permisos.RolesGestionar) is { } error) return error;
        return await intentar(() => servicio.cambiarPermisos(id, peticion));
    }
}
