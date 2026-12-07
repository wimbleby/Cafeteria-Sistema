namespace BonBun.Comun;

/// <summary>Tipos de error de negocio. La API los traduce a códigos HTTP.</summary>
public enum TipoError
{
    Validacion,     // 400
    NoAutenticado,  // 401
    Prohibido,      // 403
    NoEncontrado,   // 404
    Conflicto,      // 409
    SinConexion,    // MySQL no responde o rechaza la conexión
    Interno,        // error inesperado
}

public sealed record Error(TipoError Tipo, string Mensaje, IReadOnlyDictionary<string, string[]>? Campos = null)
{
    private static readonly IReadOnlyDictionary<string, string[]> SinCampos = new Dictionary<string, string[]>();

    /// <summary>Errores por campo (nombre del campo en camelCase). Nunca es null.</summary>
    public IReadOnlyDictionary<string, string[]> Campos { get; init; } = Campos ?? SinCampos;

    public static Error Validacion(string mensaje, IReadOnlyDictionary<string, string[]>? campos = null) =>
        new(TipoError.Validacion, mensaje, campos);

    public static Error Validacion(ErroresValidacion errores) =>
        new(TipoError.Validacion, "Revisá los datos ingresados.", errores.ComoDiccionario());

    public static Error NoAutenticado(string mensaje) => new(TipoError.NoAutenticado, mensaje);
    public static Error Prohibido(string mensaje) => new(TipoError.Prohibido, mensaje);
    public static Error NoEncontrado(string mensaje) => new(TipoError.NoEncontrado, mensaje);
    public static Error Conflicto(string mensaje) => new(TipoError.Conflicto, mensaje);

    /// <summary>Código numérico del error (como los de HTTP: 400, 401, 403, 404, 409; 0 si MySQL no responde).</summary>
    public int Estado => Tipo switch
    {
        TipoError.Validacion => 400,
        TipoError.NoAutenticado => 401,
        TipoError.Prohibido => 403,
        TipoError.NoEncontrado => 404,
        TipoError.Conflicto => 409,
        TipoError.SinConexion => 0,
        _ => 500,
    };

    /// <summary>true si no se pudo conectar con MySQL.</summary>
    public bool SinConexion => Tipo == TipoError.SinConexion;
}

/// <summary>
/// Resultado de un caso de uso: éxito o un error esperado (de negocio).
/// Los errores inesperados (base caída, bugs) siguen siendo excepciones.
/// </summary>
public class Resultado
{
    protected Resultado(Error? error) => Error = error;

    public Error? Error { get; }
    public bool Exito => Error is null;

    public static Resultado Ok() => new(null);
    public static Resultado Falla(Error error) => new(error);

    public static implicit operator Resultado(Error error) => new(error);
}

public sealed class Resultado<T> : Resultado
{
    private Resultado(T? valor, Error? error) : base(error) => Valor = valor;

    public T? Valor { get; }

    public static Resultado<T> Ok(T valor) => new(valor, null);
    public static new Resultado<T> Falla(Error error) => new(default, error);

    public static implicit operator Resultado<T>(T valor) => Ok(valor);
    public static implicit operator Resultado<T>(Error error) => Falla(error);
}

/// <summary>Acumula errores por campo para devolverlos todos juntos.</summary>
public sealed class ErroresValidacion
{
    private readonly Dictionary<string, List<string>> _errores = new(StringComparer.OrdinalIgnoreCase);

    public bool HayErrores => _errores.Count > 0;

    public ErroresValidacion Agregar(string campo, string mensaje)
    {
        if (!_errores.TryGetValue(campo, out var lista))
            _errores[campo] = lista = new List<string>();
        lista.Add(mensaje);
        return this;
    }

    public ErroresValidacion AgregarSi(bool condicion, string campo, string mensaje) =>
        condicion ? Agregar(campo, mensaje) : this;

    public IReadOnlyDictionary<string, string[]> ComoDiccionario() =>
        _errores.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>Página de resultados.</summary>
public sealed record Paginado<T>(IReadOnlyList<T> Elementos, int Pagina, int Tamano, int Total)
{
    public int TotalPaginas => Tamano <= 0 ? 0 : (int)Math.Ceiling(Total / (double)Tamano);
}

public static class Paginacion
{
    public const int TamanoPorDefecto = 20;
    public const int TamanoMaximo = 100;

    public static (int Pagina, int Tamano) Normalizar(int? pagina, int? tamano)
    {
        var p = pagina is null or < 1 ? 1 : pagina.Value;
        var t = tamano is null or < 1 ? TamanoPorDefecto : Math.Min(tamano.Value, TamanoMaximo);
        return (p, t);
    }
}

/// <summary>Se lanza desde el acceso a datos cuando una restricción UNIQUE se viola.</summary>
public sealed class ExcepcionDuplicado(string mensaje, Exception? interna = null) : Exception(mensaje, interna);
