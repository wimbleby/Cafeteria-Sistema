
namespace BonBun.Modelo;

/// <summary>"Trae a un amigo" (V015).</summary>
public sealed class modeloInvitaciones : modeloBase
{
    public Task<string?> codigoDe(long usuarioId) =>
        consultarUno<string?>("SELECT codigo_invitacion FROM cuenta_fidelizacion WHERE usuario_id = @usuarioId", new { usuarioId });

    public Task asignarCodigo(long usuarioId, string codigo) => ejecutar(
        "UPDATE cuenta_fidelizacion SET codigo_invitacion = @codigo WHERE usuario_id = @usuarioId AND codigo_invitacion IS NULL",
        new { usuarioId, codigo });

    public Task<long?> invitadorPorCodigo(string codigo) =>
        consultarUno<long?>("SELECT usuario_id FROM cuenta_fidelizacion WHERE codigo_invitacion = @codigo", new { codigo });

    public Task<string?> invitadoPor(long invitadoUsuarioId) => consultarUno<string?>(
        "SELECT u.nombre FROM invitacion i JOIN usuario u ON u.id = i.invitador_usuario_id WHERE i.invitado_usuario_id = @invitadoUsuarioId",
        new { invitadoUsuarioId });

    public Task insertar(long invitadoUsuarioId, long invitadorUsuarioId, string codigo, DateTime ahora) => ejecutar(
        "INSERT INTO invitacion (invitado_usuario_id, invitador_usuario_id, codigo, creado_en) VALUES (@invitadoUsuarioId, @invitadorUsuarioId, @codigo, @ahora)",
        new { invitadoUsuarioId, invitadorUsuarioId, codigo, ahora });

    public async Task<int> invitados(long invitadorUsuarioId) =>
        (int)await escalar<long>("SELECT COUNT(*) FROM invitacion WHERE invitador_usuario_id = @invitadorUsuarioId", new { invitadorUsuarioId });

    public async Task<int> completadas(long invitadorUsuarioId) => (int)await escalar<long>(
        """
        SELECT COUNT(*) FROM invitacion i
        WHERE i.invitador_usuario_id = @invitadorUsuarioId
          AND EXISTS (SELECT 1 FROM pedido p WHERE p.cliente_usuario_id = i.invitado_usuario_id AND p.estado IN ('ENTREGADO', 'CERRADO'))
        """, new { invitadorUsuarioId });

    public async Task<int> beneficiosUsados(long usuarioId) => (int)await escalar<long>(
        """
        SELECT COUNT(*) FROM pedido_promocion pp
        JOIN promocion pr ON pr.id = pp.promocion_id
        JOIN pedido pe ON pe.id = pp.pedido_id
        WHERE pr.segmento = 'INVITADORES' AND pp.cliente_usuario_id = @usuarioId AND pp.descuento > 0
          AND pe.estado NOT IN ('CANCELADO', 'RECHAZADO')
        """, new { usuarioId });

    public async Task<bool> hayBeneficioActivo() =>
        await escalar<long>("SELECT COUNT(*) FROM promocion WHERE segmento IN ('INVITADOS', 'INVITADORES') AND activa = 1") > 0;

    public async Task<int> compras(long usuarioId) => (int)await escalar<long>(
        "SELECT COUNT(*) FROM pedido WHERE cliente_usuario_id = @usuarioId AND estado IN ('ENTREGADO', 'CERRADO')", new { usuarioId });
}
