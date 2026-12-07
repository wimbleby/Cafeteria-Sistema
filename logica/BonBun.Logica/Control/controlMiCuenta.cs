
namespace BonBun.Control;

/*
 * CONTROL MICUENTA
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre cuenta del cliente (perfil, favoritos, preferencias),
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlMiCuenta : controlBase
{
    // Atributos de instancia
    private readonly ServicioCuenta servicio;

    // Constructores
    public controlMiCuenta()
    {
        servicio = fabrica.ServicioCuenta;
    }

    // Comandos y consultas
    public async Task<Resultado<PerfilUsuario>> actualizarPerfil(PeticionActualizarPerfil peticion)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.actualizarPerfil(peticion));
    }

    public async Task<Resultado<IReadOnlyList<FavoritoDto>>> favoritos()
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.listarFavoritos());
    }

    public async Task<Resultado> agregarFavorito(long productoId)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.agregarFavorito(productoId));
    }

    public async Task<Resultado> quitarFavorito(long productoId)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.quitarFavorito(productoId));
    }

    public async Task<Resultado<PreferenciasDto>> preferencias()
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.obtenerPreferencias());
    }

    public async Task<Resultado<PreferenciasDto>> guardarPreferencias(PeticionPreferencias peticion)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.guardarPreferencias(peticion));
    }

    /// <summary>Descarga de todos los datos personales (derecho de acceso).</summary>
    public async Task<Resultado<DatosPersonalesDto>> datos()
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.exportarDatos());
    }

    /// <summary>Elimina la cuenta de cliente (derecho de supresión). Pide la contraseña.</summary>
    public async Task<Resultado> eliminar(PeticionEliminarCuenta peticion)
    {
        if (await exigir(Permisos.PerfilPropio) is { } error) return error;
        return await intentar(() => servicio.eliminarCuenta(peticion));
    }
}
