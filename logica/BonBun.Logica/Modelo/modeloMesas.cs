
namespace BonBun.Modelo;

public sealed class modeloMesas : modeloBase
{
    private const string Columnas = "id, sucursal_id, numero, capacidad, activa";

    public Task<IReadOnlyList<Mesa>> listar(long sucursalId) =>
        consultar<Mesa>($"SELECT {Columnas} FROM mesa WHERE sucursal_id = @sucursalId ORDER BY numero", new { sucursalId });

    public Task<Mesa?> obtener(long id, bool bloquearFila = false) =>
        consultarUno<Mesa>($"SELECT {Columnas} FROM mesa WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<long> insertar(Mesa m, DateTime ahora) => insertar(
        """
        INSERT INTO mesa (sucursal_id, numero, capacidad, activa, creado_en, actualizado_en)
        VALUES (@SucursalId, @Numero, @Capacidad, @Activa, @ahora, @ahora)
        """, new { m.SucursalId, m.Numero, m.Capacidad, m.Activa, ahora });

    public Task actualizar(Mesa m, DateTime ahora) => ejecutar(
        "UPDATE mesa SET numero = @Numero, capacidad = @Capacidad, activa = @Activa, actualizado_en = @ahora WHERE id = @Id",
        new { m.Id, m.Numero, m.Capacidad, m.Activa, ahora });

    public async Task<bool> existeNumero(long sucursalId, int numero, long? excepto = null) =>
        await escalar<long>("SELECT COUNT(*) FROM mesa WHERE sucursal_id = @sucursalId AND numero = @numero AND id <> @excepto",
            new { sucursalId, numero, excepto = excepto ?? 0 }) > 0;
}
