using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using MySql.Data.MySqlClient;

namespace BonBun.Modelo;

/*
 * LECTOR DE FILAS
 * <<Responsabilidades>>
 * Convierte cada fila del MySqlDataReader en un objeto: lee las columnas con reader.GetValue(i)
 * y las asigna a las propiedades (o al constructor) que tienen el mismo nombre.
 * La columna "usuario_id" se asigna a la propiedad "UsuarioId" (se ignoran guiones bajos y mayúsculas).
 * Las fechas que vienen de la base se marcan en UTC.
 */
public static class LectorFilas
{
    private static readonly ConcurrentDictionary<string, Delegate> Cache = new();

    // Consultas

    /// <summary>Devuelve una función que arma un T a partir de la fila actual del reader.</summary>
    public static Func<MySqlDataReader, T> para<T>(MySqlDataReader reader)
    {
        string[] columnas = new string[reader.FieldCount];
        for (int i = 0; i < reader.FieldCount; i++)
            columnas[i] = reader.GetName(i);
        string clave = typeof(T).FullName + "|" + string.Join(",", columnas);
        return (Func<MySqlDataReader, T>)Cache.GetOrAdd(clave, _ => crearLector<T>(columnas));
    }

    /// <summary>Convierte un valor leído de MySQL al tipo de la propiedad.</summary>
    public static object? convertir(object? valor, Type destino)
    {
        Type? subyacente = Nullable.GetUnderlyingType(destino);
        bool admiteNulo = subyacente is not null || !destino.IsValueType;
        Type tipo = subyacente ?? destino;

        if (valor is null || valor is DBNull)
            return admiteNulo ? null : Activator.CreateInstance(tipo);

        if (tipo == typeof(object)) return valor;
        if (tipo.IsInstanceOfType(valor))
            return valor is DateTime fechaHora && tipo == typeof(DateTime) ? DateTime.SpecifyKind(fechaHora, DateTimeKind.Utc) : valor;

        if (tipo == typeof(string))
            return valor is byte[] bytes ? Encoding.UTF8.GetString(bytes) : Convert.ToString(valor, CultureInfo.InvariantCulture);
        if (tipo == typeof(bool))
            return valor switch
            {
                string texto => texto == "1" || texto.Equals("true", StringComparison.OrdinalIgnoreCase),
                _ => Convert.ToInt64(valor, CultureInfo.InvariantCulture) != 0,
            };
        if (tipo == typeof(DateTime))
            return DateTime.SpecifyKind(Convert.ToDateTime(valor, CultureInfo.InvariantCulture), DateTimeKind.Utc);
        if (tipo == typeof(DateOnly))
            return DateOnly.FromDateTime(Convert.ToDateTime(valor, CultureInfo.InvariantCulture));
        if (tipo == typeof(TimeOnly))
            return valor is TimeSpan lapso ? TimeOnly.FromTimeSpan(lapso) : TimeOnly.FromDateTime(Convert.ToDateTime(valor, CultureInfo.InvariantCulture));
        if (tipo == typeof(TimeSpan))
            return valor is DateTime d ? d.TimeOfDay : TimeSpan.Parse(Convert.ToString(valor, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture);
        if (tipo == typeof(Guid))
            return valor is byte[] g && g.Length == 16 ? new Guid(g) : Guid.Parse(Convert.ToString(valor, CultureInfo.InvariantCulture)!);
        if (tipo == typeof(char))
            return Convert.ToString(valor, CultureInfo.InvariantCulture) is { Length: > 0 } c ? c[0] : '\0';
        if (tipo.IsEnum)
            return valor is string nombre ? Enum.Parse(tipo, nombre, ignoreCase: true) : Enum.ToObject(tipo, Convert.ToInt64(valor, CultureInfo.InvariantCulture));
        if (tipo == typeof(byte[]) && valor is string s)
            return Encoding.UTF8.GetBytes(s);
        return Convert.ChangeType(valor, tipo, CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ Internos

    private static string normalizar(string nombre) => nombre.Replace("_", "").ToLowerInvariant();

    private static bool esSimple(Type tipo)
    {
        Type t = Nullable.GetUnderlyingType(tipo) ?? tipo;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime)
               || t == typeof(DateOnly) || t == typeof(TimeOnly) || t == typeof(TimeSpan) || t == typeof(Guid)
               || t == typeof(byte[]) || t == typeof(object);
    }

    private static Func<MySqlDataReader, T> crearLector<T>(string[] columnas)
    {
        Type tipo = typeof(T);

        // Un solo valor por fila (SELECT id FROM ...).
        if (esSimple(tipo))
            return r => (T)convertir(r.GetValue(0), tipo)!;

        // Tuplas: (long Id, string Nombre) se completan por posición.
        if (tipo.IsGenericType && tipo.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        {
            Type[] tipos = tipo.GetGenericArguments();
            ConstructorInfo constructor = tipo.GetConstructor(tipos)!;
            return r =>
            {
                object?[] valores = new object?[tipos.Length];
                for (int i = 0; i < tipos.Length; i++)
                    valores[i] = i < r.FieldCount ? convertir(r.GetValue(i), tipos[i]) : null;
                return (T)constructor.Invoke(valores);
            };
        }

        Dictionary<string, int> indices = new Dictionary<string, int>();
        for (int i = 0; i < columnas.Length; i++)
            indices.TryAdd(normalizar(columnas[i]), i);

        // Constructor: el sin parámetros, o el que más parámetros pueda completar con las columnas (records).
        ConstructorInfo[] constructores = tipo.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        ConstructorInfo? sinParametros = constructores.FirstOrDefault(c => c.GetParameters().Length == 0);
        ConstructorInfo? elegido = sinParametros ?? constructores
            .Where(c => c.GetParameters().All(p => indices.ContainsKey(normalizar(p.Name!)) || p.HasDefaultValue || admiteNulo(p.ParameterType)))
            .OrderByDescending(c => c.GetParameters().Count(p => indices.ContainsKey(normalizar(p.Name!))))
            .FirstOrDefault();
        if (elegido is null && !tipo.IsValueType)
            throw new InvalidOperationException($"No se puede armar un {tipo.Name} con las columnas: {string.Join(", ", columnas)}");

        ParameterInfo[] parametros = elegido?.GetParameters() ?? [];
        int[] indiceParametro = parametros.Select(p => indices.TryGetValue(normalizar(p.Name!), out int i) ? i : -1).ToArray();
        HashSet<string> enConstructor = parametros.Select(p => normalizar(p.Name!)).ToHashSet();

        // Propiedades que quedan por completar (también las "init").
        List<(PropertyInfo Propiedad, int Indice)> propiedades = tipo
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0 && !enConstructor.Contains(normalizar(p.Name)))
            .Select(p => (p, indices.TryGetValue(normalizar(p.Name), out int i) ? i : -1))
            .Where(x => x.Item2 >= 0)
            .ToList();

        return r =>
        {
            object?[] argumentos = new object?[parametros.Length];
            for (int i = 0; i < parametros.Length; i++)
            {
                argumentos[i] = indiceParametro[i] >= 0
                    ? convertir(r.GetValue(indiceParametro[i]), parametros[i].ParameterType)
                    : parametros[i].HasDefaultValue ? parametros[i].DefaultValue : null;
            }
            object objeto = elegido is null ? RuntimeHelpers.GetUninitializedObject(tipo) : elegido.Invoke(argumentos);
            foreach ((PropertyInfo propiedad, int indice) in propiedades)
                propiedad.SetValue(objeto, convertir(r.GetValue(indice), propiedad.PropertyType));
            return (T)objeto;
        };
    }

    private static bool admiteNulo(Type tipo) => !tipo.IsValueType || Nullable.GetUnderlyingType(tipo) is not null;
}
