
namespace BonBun.Control.Servicios;

/// <summary>
/// Arma el perfil completo de un usuario (identidad + roles + permisos +
/// sucursales + datos de cliente o empleado). Lo usan varios servicios,
/// así la regla vive en un solo lugar.
/// </summary>
public sealed class ServicioPerfiles
{
    // Atributos de instancia
    private readonly modeloUsuarios usuarios;
    private readonly modeloPerfiles perfiles;

    // Constructores
    public ServicioPerfiles(
        modeloUsuarios usuarios,
        modeloPerfiles perfiles)
    {
        this.usuarios = usuarios;
        this.perfiles = perfiles;
    }

    public async Task<PerfilUsuario> construir(Usuario usuario)
    {
        var roles = await usuarios.obtenerRoles(usuario.Id);
        var permisos = await usuarios.obtenerPermisos(usuario.Id);

        PerfilCliente? cliente = null;
        PerfilEmpleado? empleado = null;
        IReadOnlyList<SucursalAsignada> sucursales = [];

        if (usuario.TipoCuenta == TiposCuenta.Cliente)
        {
            var c = await perfiles.obtenerCliente(usuario.Id);
            if (c is not null)
                cliente = new PerfilCliente(AFecha(c.FechaNacimiento), c.AceptaComunicaciones, c.CreadoEn, c.SucursalPreferidaId, c.Apodo);
        }
        else
        {
            var e = await perfiles.obtenerEmpleado(usuario.Id);
            if (e is not null)
                empleado = new PerfilEmpleado(e.Legajo, e.EstadoLaboral, AFecha(e.FechaIngreso));
            sucursales = await perfiles.obtenerSucursales(usuario.Id);
        }

        return new PerfilUsuario(
            usuario.Id,
            usuario.Email,
            usuario.Nombre,
            usuario.Apellido,
            usuario.Telefono,
            usuario.TipoCuenta,
            usuario.DebeCambiarPassword,
            usuario.UltimoAccesoEn,
            roles.Where(r => r.Activo).Select(r => new RolResumen(r.Codigo, r.Nombre)).ToList(),
            permisos.OrderBy(p => p, StringComparer.Ordinal).ToList(),
            sucursales,
            cliente,
            empleado);
    }

    /// <summary>Datos mínimos para validar un token en cada petición.</summary>
    public async Task<ContextoSeguridad?> obtenerContextoSeguridad(long usuarioId)
    {
        var usuario = await usuarios.obtenerPorId(usuarioId);
        if (usuario is null) return null;
        var permisos = await usuarios.obtenerPermisos(usuarioId);
        IReadOnlyList<long> sucursales = usuario.TipoCuenta == TiposCuenta.Empleado
            ? (await perfiles.obtenerSucursales(usuarioId)).Select(s => s.Id).ToList()
            : [];
        return new ContextoSeguridad(usuario.Id, usuario.Activo, usuario.DebeCambiarPassword, usuario.SelloSeguridad, usuario.TipoCuenta, permisos, sucursales);
    }

    private static DateOnly? AFecha(DateTime? fecha) => fecha is null ? null : DateOnly.FromDateTime(fecha.Value);
}
