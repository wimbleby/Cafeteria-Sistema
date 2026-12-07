using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace BonBun.Modelo;

/*
 * MODELO BASE
 * <<Responsabilidades>>
 * Clase base de todas las clases modelo (modeloUsuarios, modeloPedidos, ...).
 * Cada consulta sigue los pasos vistos en clase:
 *   1) conectar = miConexion.getConexion();  conectar.Open();
 *   2) comando = new MySqlCommand(sql, conectar);  comando.Parameters.AddWithValue("@dato", valor);
 *   3) reader = comando.ExecuteReader()  /  comando.ExecuteNonQuery()  /  comando.ExecuteScalar()
 *   4) conectar.Close();
 * Si hay una transacción en curso (ver UnidadDeTrabajo) se usa su conexión abierta.
 * Las clases hijas heredan estos servicios y solo escriben su SQL.
 */
public abstract class modeloBase
{
    // Atributos de instancia
    protected Conexion miConexion;

    // Constructores
    protected modeloBase()
    {
        miConexion = new Conexion();
    }

    // Consultas

    /// <summary>SELECT que devuelve varias filas. Cada fila se convierte en un objeto de tipo T.</summary>
    protected Task<IReadOnlyList<T>> consultar<T>(string sql, object? parametros = null) =>
        usarConexion<IReadOnlyList<T>>((conectar, transaccion) =>
        {
            using MySqlCommand comando = armarComando(sql, parametros, conectar, transaccion);
            using MySqlDataReader reader = comando.ExecuteReader();
            List<T> lista = new List<T>();
            Func<MySqlDataReader, T> leerFila = LectorFilas.para<T>(reader);
            while (reader.Read())
                lista.Add(leerFila(reader));
            reader.Close();
            return lista;
        });

    /// <summary>SELECT que devuelve una sola fila (o null si no hay).</summary>
    protected Task<T?> consultarUno<T>(string sql, object? parametros = null) =>
        usarConexion<T?>((conectar, transaccion) =>
        {
            using MySqlCommand comando = armarComando(sql, parametros, conectar, transaccion);
            using MySqlDataReader reader = comando.ExecuteReader();
            T? resultado = default;
            if (reader.Read())
                resultado = LectorFilas.para<T>(reader)(reader);
            reader.Close();
            return resultado;
        });

    /// <summary>SELECT que devuelve un único valor (COUNT, SUM, un id...).</summary>
    protected Task<T> escalar<T>(string sql, object? parametros = null) =>
        usarConexion<T>((conectar, transaccion) =>
        {
            using MySqlCommand comando = armarComando(sql, parametros, conectar, transaccion);
            object? valor = comando.ExecuteScalar();
            return (T)LectorFilas.convertir(valor, typeof(T))!;
        });

    // Comandos

    /// <summary>INSERT, UPDATE o DELETE. Devuelve la cantidad de filas afectadas.</summary>
    protected Task<int> ejecutar(string sql, object? parametros = null) =>
        usarConexion((conectar, transaccion) =>
        {
            using MySqlCommand comando = armarComando(sql, parametros, conectar, transaccion);
            return comando.ExecuteNonQuery();
        });

    /// <summary>INSERT que devuelve el id (AUTO_INCREMENT) generado.</summary>
    protected Task<long> insertar(string sql, object parametros) =>
        usarConexion((conectar, transaccion) =>
        {
            using MySqlCommand comando = armarComando(sql, parametros, conectar, transaccion);
            comando.ExecuteNonQuery();
            return comando.LastInsertedId;
        });

    /// <summary>Escapa comodines de LIKE para buscar el texto literal.</summary>
    protected static string patronContiene(string texto) =>
        "%" + texto.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    // ------------------------------------------------------------------ Internos

    /// <summary>
    /// Abre la conexión, ejecuta el trabajo y la cierra. Si hay una transacción en curso usa la suya.
    /// Corre fuera del hilo de la pantalla para que la app no se congele mientras espera a MySQL.
    /// </summary>
    private Task<T> usarConexion<T>(Func<MySqlConnection, MySqlTransaction?, T> trabajo)
    {
        Transaccion? enCurso = Transaccion.actual;
        return Task.Run(() =>
        {
            try
            {
                if (enCurso is not null)
                    return trabajo(enCurso.conectar, enCurso.transaccion);

                MySqlConnection conectar = miConexion.getConexion();
                try
                {
                    conectar.Open();
                    return trabajo(conectar, null);
                }
                finally
                {
                    conectar.Close();
                }
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                throw new ExcepcionDuplicado("Ya existe un registro con esos datos únicos.", ex);
            }
        });
    }

    private static readonly Regex Nombres = new(@"@(\w+)", RegexOptions.Compiled);

    /// <summary>Crea el MySqlCommand y le agrega los parámetros con AddWithValue (las listas se expanden para IN).</summary>
    private static MySqlCommand armarComando(string sql, object? parametros, MySqlConnection conectar, MySqlTransaction? transaccion)
    {
        IEnumerable<KeyValuePair<string, object?>> valores = Parametros.desde(parametros);
        MySqlCommand comando = new MySqlCommand();
        comando.Connection = conectar;
        comando.Transaction = transaccion;
        HashSet<string> usados = Nombres.Matches(sql).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, object?> par in valores)
        {
            if (!usados.Contains(par.Key)) continue;
            if (par.Value is IEnumerable lista and not string and not byte[])
            {
                // "IN @ids" -> "IN (@ids0, @ids1, ...)"
                List<string> nombres = new List<string>();
                int i = 0;
                foreach (object? elemento in lista)
                {
                    string nombre = "@" + par.Key + "_" + i++;
                    nombres.Add(nombre);
                    comando.Parameters.AddWithValue(nombre, Parametros.valorParaMySql(elemento));
                }
                string reemplazo = nombres.Count == 0 ? "(SELECT NULL FROM DUAL WHERE 1 = 0)" : "(" + string.Join(", ", nombres) + ")";
                sql = Regex.Replace(sql, "@" + Regex.Escape(par.Key) + @"\b", reemplazo, RegexOptions.IgnoreCase);
            }
            else
            {
                comando.Parameters.AddWithValue("@" + par.Key, Parametros.valorParaMySql(par.Value));
            }
        }
        comando.CommandText = sql;
        return comando;
    }
}

/// <summary>Parámetros armados de a uno: p.Add("nombre", valor).</summary>
public sealed class Parametros : Dictionary<string, object?>
{
    public Parametros() : base(StringComparer.OrdinalIgnoreCase) { }

    /// <summary>Convierte un objeto anónimo (new { id, nombre }) o una entidad en pares nombre/valor.</summary>
    internal static IEnumerable<KeyValuePair<string, object?>> desde(object? parametros)
    {
        if (parametros is null) yield break;
        if (parametros is IEnumerable<KeyValuePair<string, object?>> pares)
        {
            foreach (KeyValuePair<string, object?> par in pares) yield return par;
            yield break;
        }
        foreach (PropertyInfo propiedad in parametros.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (propiedad.GetIndexParameters().Length > 0) continue;
            yield return new KeyValuePair<string, object?>(propiedad.Name, propiedad.GetValue(parametros));
        }
    }

    /// <summary>Tipos de .NET que MySql.Data no conoce se pasan a uno equivalente.</summary>
    internal static object valorParaMySql(object? valor) => valor switch
    {
        null => DBNull.Value,
        DateOnly fecha => fecha.ToDateTime(TimeOnly.MinValue),
        TimeOnly hora => hora.ToTimeSpan(),
        Guid guid => guid.ToString("D"),
        Enum enumerado => Convert.ToInt32(enumerado),
        _ => valor,
    };
}
