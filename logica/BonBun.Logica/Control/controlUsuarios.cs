
namespace BonBun.Control;

/*
 * CONTROL USUARIOS
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre cuentas de clientes y empleados,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlUsuarios : controlBase
{
    // Atributos de instancia
    private readonly ServicioUsuarios servicio;

    // Constructores
    public controlUsuarios()
    {
        servicio = fabrica.ServicioUsuarios;
    }

    // Comandos y consultas
    public async Task<Resultado<Paginado<UsuarioResumen>>> listar(string? busqueda, string? tipoCuenta, bool? activo, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.UsuariosVer) is { } error) return error;
        return await intentar(() => servicio.listar(new FiltroUsuarios(busqueda, tipoCuenta?.ToUpperInvariant(), activo, pagina, tamano)));
    }

    /// <summary>Empleados. orden: NOMBRE, ANTIGUEDAD, RECIENTES, HORAS o LEGAJO; puestoId 0 = sin puesto.</summary>
    public async Task<Resultado<Paginado<EmpleadoListadoDto>>> empleados(string? busqueda, bool? activo, long? puestoId, string? rol, long? sucursalId, string? orden, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.UsuariosVer) is { } error) return error;
        return await intentar(() => servicio.listarEmpleados(new FiltroEmpleados(busqueda, activo, puestoId, rol, sucursalId, orden, pagina, tamano)));
    }

    /// <summary>Clientes. segmento: TODOS, PREMIUM, RECURRENTES, NUEVOS, INACTIVOS, SIN_COMPRAS o CUMPLEANOS.</summary>
    public async Task<Resultado<Paginado<ClienteListadoDto>>> clientes(string? busqueda, bool? activo, string? segmento, string? orden, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.UsuariosVer) is { } error) return error;
        return await intentar(() => servicio.listarClientes(new FiltroClientes(busqueda, activo, segmento, orden, pagina, tamano)));
    }

    public async Task<Resultado<DetalleUsuario>> obtener(long id)
    {
        if (await exigir(Permisos.UsuariosVer) is { } error) return error;
        return await intentar(() => servicio.obtener(id));
    }

    /// <summary>Da de alta un empleado. La respuesta incluye la contraseña temporal UNA sola vez.</summary>
    public async Task<Resultado<RespuestaCredencialTemporal>> crearEmpleado(PeticionCrearEmpleado peticion)
    {
        if (await exigir(Permisos.UsuariosCrear) is { } error) return error;
        return await intentar(() => servicio.crearEmpleado(peticion));
    }

    public async Task<Resultado<DetalleUsuario>> asignarRoles(long id, PeticionAsignarRoles peticion)
    {
        if (await exigir(Permisos.UsuariosEditar) is { } error) return error;
        return await intentar(() => servicio.asignarRoles(id, peticion));
    }

    public async Task<Resultado<DetalleUsuario>> activar(long id, PeticionCambioEstado? peticion)
    {
        if (await exigir(Permisos.UsuariosActivar) is { } error) return error;
        return await intentar(() => servicio.cambiarEstado(id, true, peticion ?? new PeticionCambioEstado(null)));
    }

    public async Task<Resultado<DetalleUsuario>> desactivar(long id, PeticionCambioEstado peticion)
    {
        if (await exigir(Permisos.UsuariosActivar) is { } error) return error;
        return await intentar(() => servicio.cambiarEstado(id, false, peticion));
    }

    /// <summary>Genera una contraseña temporal (se muestra una sola vez) y cierra las sesiones del usuario.</summary>
    public async Task<Resultado<RespuestaCredencialTemporal>> restablecerPassword(long id)
    {
        if (await exigir(Permisos.UsuariosRestablecerPassword) is { } error) return error;
        return await intentar(() => servicio.restablecerPassword(id));
    }
}
