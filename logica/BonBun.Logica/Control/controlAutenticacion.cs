
namespace BonBun.Control;

/*
 * CONTROL AUTENTICACION
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre inicio y cierre de sesión, registro de clientes y cambio de contraseña,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlAutenticacion : controlBase
{
    // Atributos de instancia
    private readonly ServicioAutenticacion autenticacion;

    // Constructores
    public controlAutenticacion()
    {
        autenticacion = fabrica.ServicioAutenticacion;
    }

    // Comandos y consultas
    /// <summary>Inicia sesión con email y contraseña.</summary>
    public async Task<Resultado<RespuestaSesion>> login(PeticionLogin peticion)
    {
        if (await identificar() is { } error) return error;
        Resultado<RespuestaSesion> resultado = await intentar(() => autenticacion.iniciarSesion(peticion));
        if (resultado.Exito) SesionActual.iniciar(resultado.Valor!.TokenAcceso);
        return resultado;
    }

    /// <summary>Cambia un token de refresco vigente por una sesión nueva (rotación).</summary>
    public async Task<Resultado<RespuestaSesion>> refrescar(PeticionRefresco peticion)
    {
        if (await identificar() is { } error) return error;
        Resultado<RespuestaSesion> resultado = await intentar(() => autenticacion.refrescar(peticion));
        if (resultado.Exito) SesionActual.iniciar(resultado.Valor!.TokenAcceso);
        return resultado;
    }

    /// <summary>Cierra la sesión asociada al token de refresco.</summary>
    public async Task<Resultado> logout(PeticionLogout peticion)
    {
        if (await identificar() is { } error) return error;
        Resultado resultado = await intentar(() => autenticacion.cerrarSesion(peticion));
        SesionActual.cerrar();
        return resultado;
    }

    /// <summary>Crea una cuenta de cliente e inicia sesión.</summary>
    public async Task<Resultado<RespuestaSesion>> registro(PeticionRegistroCliente peticion)
    {
        if (await identificar() is { } error) return error;
        Resultado<RespuestaSesion> resultado = await intentar(() => autenticacion.registrarCliente(peticion));
        if (resultado.Exito) SesionActual.iniciar(resultado.Valor!.TokenAcceso);
        return resultado;
    }

    /// <summary>Perfil, roles, permisos y sucursales del usuario autenticado.</summary>
    public async Task<Resultado<PerfilUsuario>> yo()
    {
        if (await exigir() is { } error) return error;
        return await intentar(() => autenticacion.obtenerMiPerfil(contexto.UsuarioId!.Value));
    }

    /// <summary>Cambia la contraseña propia. Cierra las demás sesiones y devuelve una nueva.</summary>
    public async Task<Resultado<RespuestaSesion>> cambiarPassword(PeticionCambioPassword peticion)
    {
        if (await exigir() is { } error) return error;
        Resultado<RespuestaSesion> resultado = await intentar(() => autenticacion.cambiarPassword(contexto.UsuarioId!.Value, peticion));
        if (resultado.Exito) SesionActual.iniciar(resultado.Valor!.TokenAcceso);
        return resultado;
    }
}
