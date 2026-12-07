using MySql.Data.MySqlClient;

namespace BonBun.Modelo;

/*
 * CONEXION
 * <<Responsabilidades>>
 * Arma la cadena de conexión al servidor MySQL de la computadora (puerto 3306)
 * y entrega objetos MySqlConnection para que las clases modelo hagan sus consultas.
 * Es la única clase del sistema que conoce los datos de acceso a la base.
 * Versión portable: si al lado del programa hay un archivo conexion.txt con una línea
 * "password=...", usa esa contraseña en lugar de la constante (se cambia sin recompilar).
 */
public class Conexion
{
    // Atributos de clase
    private const string servidor = "datasource=127.0.0.1";
    private const string puerto = "port=3306";
    private const string username = "username=root";
    private const string password = "password=root"; // <-- Escribí acá la contraseña de root de tu MySQL (por ejemplo "password=MiClave")
    private const string bd = "database=bonbuncoffee";
    private const string archivoConexion = "conexion.txt";

    // Solo para las pruebas automáticas: permite usar una base descartable sin tocar las constantes de arriba.
    private static readonly AsyncLocal<string?> cadenaDePrueba = new();

    // Atributos de instancia
    private string cadenaConexion;

    // Constructores
    public Conexion()
    {
        cadenaConexion = servidor + ";" + puerto + ";" + username + ";" + password + ";" + bd;
        string? claveDelArchivo = leerClaveDelArchivo();
        if (claveDelArchivo != null)
        {
            // El constructor de cadenas pone comillas si la contraseña tiene ; o espacios.
            MySqlConnectionStringBuilder cadena = new MySqlConnectionStringBuilder(cadenaConexion);
            cadena.Password = claveDelArchivo;
            cadenaConexion = cadena.ConnectionString;
        }
        if (cadenaDePrueba.Value != null) cadenaConexion = cadenaDePrueba.Value;
    }

    public Conexion(string cadena)
    {
        cadenaConexion = cadena;
    }

    // Consultas
    public MySqlConnection getConexion()
    {
        return new MySqlConnection(cadenaConexion);
    }

    public string obtenerBaseDeDatos()
    {
        return new MySqlConnectionStringBuilder(cadenaConexion).Database;
    }

    /// <summary>Contraseña escrita en conexion.txt (en la carpeta del programa), o null si no hay archivo.</summary>
    private static string? leerClaveDelArchivo()
    {
        string? carpeta = Path.GetDirectoryName(Environment.ProcessPath);
        if (carpeta == null) return null;
        string ruta = Path.Combine(carpeta, archivoConexion);
        if (!File.Exists(ruta)) return null;
        foreach (string linea in File.ReadAllLines(ruta))
        {
            string texto = linea.Trim();
            if (texto.StartsWith("password=")) return texto.Substring("password=".Length);
        }
        return null;
    }

    // Comandos (solo pruebas)
    internal static void usarCadenaDePrueba(string? cadena)
    {
        cadenaDePrueba.Value = cadena;
    }
}
