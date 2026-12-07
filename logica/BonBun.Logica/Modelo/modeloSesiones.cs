
namespace BonBun.Modelo;

public sealed class modeloSesiones : modeloBase
{
    private const string Columnas =
        "id, usuario_id, token_hash, creada_en, expira_en, ultimo_uso_en, revocada_en, motivo_revocacion, reemplazada_por_id, ip, dispositivo";

    public Task<long> insertar(Sesion s) => insertar(
        """
        INSERT INTO sesion (usuario_id, token_hash, creada_en, expira_en, ultimo_uso_en, ip, dispositivo)
        VALUES (@UsuarioId, @TokenHash, @CreadaEn, @ExpiraEn, @UltimoUsoEn, @Ip, @Dispositivo)
        """, s);

    public Task<Sesion?> obtenerPorHash(string tokenHash, bool bloquearFila = false) =>
        consultarUno<Sesion>($"SELECT {Columnas} FROM sesion WHERE token_hash = @tokenHash{(bloquearFila ? " FOR UPDATE" : "")}",
            new { tokenHash });

    public Task revocar(long id, string motivo, DateTime ahora, long? reemplazadaPorId = null) => ejecutar(
        """
        UPDATE sesion SET revocada_en = @ahora, motivo_revocacion = @motivo, reemplazada_por_id = @reemplazadaPorId, ultimo_uso_en = @ahora
        WHERE id = @id AND revocada_en IS NULL
        """, new { id, motivo, ahora, reemplazadaPorId });

    public Task<int> revocarTodas(long usuarioId, string motivo, DateTime ahora) => ejecutar(
        "UPDATE sesion SET revocada_en = @ahora, motivo_revocacion = @motivo WHERE usuario_id = @usuarioId AND revocada_en IS NULL",
        new { usuarioId, motivo, ahora });
}
