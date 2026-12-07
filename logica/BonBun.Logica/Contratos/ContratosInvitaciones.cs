namespace BonBun.Contratos;

// "Trae a un amigo". Copia en cliente-godot/scripts/Modelos/ContratosInvitaciones.cs.

/// <summary>
/// El código del cliente para invitar y cómo le va: amigos que se registraron con su código,
/// cuántos ya hicieron su primera compra y cuántos beneficios le quedan por usar.
/// </summary>
public sealed record MiInvitacionDto(
    string Codigo, int Invitados, int Completadas, int BeneficiosDisponibles, bool BeneficioActivo,
    string? InvitadoPor, bool PuedeUsarCodigo, string Mensaje);

public sealed record PeticionCodigoInvitacion(string? Codigo);
