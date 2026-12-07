
namespace BonBun.Modelo;

public sealed class modeloDirecciones : modeloBase
{
    private const string Columnas = "id, cliente_id, alias, calle_numero, piso_depto, ciudad, referencias, latitud, longitud, activa";

    public Task<IReadOnlyList<ClienteDireccion>> listar(long clienteId) =>
        consultar<ClienteDireccion>($"SELECT {Columnas} FROM cliente_direccion WHERE cliente_id = @clienteId ORDER BY id", new { clienteId });

    public Task<ClienteDireccion?> obtener(long id) =>
        consultarUno<ClienteDireccion>($"SELECT {Columnas} FROM cliente_direccion WHERE id = @id", new { id });

    public Task<long> insertar(ClienteDireccion d, DateTime ahora) => insertar(
        """
        INSERT INTO cliente_direccion (cliente_id, alias, calle_numero, piso_depto, ciudad, referencias, latitud, longitud, activa, creado_en, actualizado_en)
        VALUES (@ClienteId, @Alias, @CalleNumero, @PisoDepto, @Ciudad, @Referencias, @Latitud, @Longitud, @Activa, @ahora, @ahora)
        """, new { d.ClienteId, d.Alias, d.CalleNumero, d.PisoDepto, d.Ciudad, d.Referencias, d.Latitud, d.Longitud, d.Activa, ahora });

    public Task actualizar(ClienteDireccion d, DateTime ahora) => ejecutar(
        """
        UPDATE cliente_direccion SET alias = @Alias, calle_numero = @CalleNumero, piso_depto = @PisoDepto, ciudad = @Ciudad,
            referencias = @Referencias, latitud = @Latitud, longitud = @Longitud, activa = @Activa, actualizado_en = @ahora
        WHERE id = @Id
        """, new { d.Id, d.Alias, d.CalleNumero, d.PisoDepto, d.Ciudad, d.Referencias, d.Latitud, d.Longitud, d.Activa, ahora });

    /// <summary>Al eliminar una cuenta: se borran los datos de las direcciones y quedan inactivas.</summary>
    public Task desactivarTodas(long clienteId, DateTime ahora) => ejecutar(
        """
        UPDATE cliente_direccion SET alias = '-', calle_numero = '-', piso_depto = NULL, ciudad = '-', referencias = NULL,
            latitud = NULL, longitud = NULL, activa = 0, actualizado_en = @ahora
        WHERE cliente_id = @clienteId
        """, new { clienteId, ahora });
}
