
namespace BonBun.Control;

/*
 * CONTROL AUDITORIA
 * <<Responsabilidades>>
 * Recibe lo que piden las pantallas sobre registro de auditoría,
 * controla que el usuario tenga permiso y llama a la lógica del negocio.
 */
public sealed class controlAuditoria : controlBase
{
    // Atributos de instancia
    private readonly ServicioAuditoria servicio;

    // Constructores
    public controlAuditoria()
    {
        servicio = fabrica.ServicioAuditoria;
    }

    // Comandos y consultas
    public async Task<Resultado<Paginado<RegistroAuditoriaDto>>> listar(string? accion, string? resultado, long? usuarioId, DateTime? desde, DateTime? hasta, int? pagina, int? tamano)
    {
        if (await exigir(Permisos.AuditoriaVer) is { } error) return error;
        return await intentar(() => servicio.listar(new FiltroAuditoria(accion, resultado?.ToUpperInvariant(), usuarioId, desde, hasta, pagina, tamano)));
    }
}
