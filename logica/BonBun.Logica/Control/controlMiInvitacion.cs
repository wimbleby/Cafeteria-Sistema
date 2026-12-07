
namespace BonBun.Control;

/*
 * CONTROL MIINVITACION
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre invitaciones a amigos,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlMiInvitacion : controlBase
{
    // Atributos de instancia
    private readonly ServicioInvitaciones servicio;

    // Constructores
    public controlMiInvitacion()
    {
        servicio = fabrica.ServicioInvitaciones;
    }

    // Comandos y consultas
    public async Task<Resultado<MiInvitacionDto>> obtener()
    {
        if (await exigir(Permisos.FidelizacionPropia) is { } error) return error;
        return await intentar(() => servicio.miInvitacion());
    }

    /// <summary>Carga el código de quien lo invitó (solo antes de la primera compra, una vez).</summary>
    public async Task<Resultado<MiInvitacionDto>> usarCodigo(PeticionCodigoInvitacion peticion)
    {
        if (await exigir(Permisos.FidelizacionPropia) is { } error) return error;
        return await intentar(() => servicio.usarCodigo(peticion));
    }
}
