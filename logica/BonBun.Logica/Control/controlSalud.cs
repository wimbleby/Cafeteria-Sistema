using MySql.Data.MySqlClient;

namespace BonBun.Control;

/*
 * CONTROL SALUD
 * <<Responsabilidades>>
 * Comprueba que se pueda conectar con MySQL (127.0.0.1, puerto 3306) y que exista la base.
 * La pantalla de inicio de sesión lo usa para avisar si la base no responde.
 */
public sealed class controlSalud : controlBase
{
    // Consultas

    /// <summary>Abre una conexión y pregunta la versión de MySQL. Devuelve un mensaje para mostrar.</summary>
    public Task<Resultado<string>> probarConexion() =>
        intentar(() => Task.Run(() =>
        {
            Conexion miConexion = new Conexion();
            MySqlConnection conectar = miConexion.getConexion();
            try
            {
                conectar.Open();
                MySqlCommand comando = new MySqlCommand("SELECT VERSION()", conectar);
                string version = Convert.ToString(comando.ExecuteScalar()) ?? "?";
                return Resultado<string>.Ok($"Conectado a MySQL {version}, base de datos '{miConexion.obtenerBaseDeDatos()}' (127.0.0.1:3306).");
            }
            finally
            {
                conectar.Close();
            }
        }));
}
