using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace BonBun.Seguridad;

/*
 * SESION ACTUAL
 * <<Responsabilidades>>
 * Recuerda quién inició sesión en esta computadora mientras la app está abierta.
 * Al iniciar sesión se guarda un código (token) que identifica al usuario; las clases
 * control lo usan para saber quién pide cada operación y qué permisos tiene.
 */
public static class SesionActual
{
    // Atributos de clase
    private static string? tokenApp;
    // Las pruebas automáticas simulan varios usuarios a la vez: cada prueba usa su propio token.
    private static readonly AsyncLocal<CajaToken?> tokenPrueba = new();

    // Consultas
    public static string? token => tokenPrueba.Value is { } caja ? caja.Token : tokenApp;

    public static bool hayUsuario => token is not null;

    // Comandos

    /// <summary>Se llama al iniciar sesión (o al renovarla).</summary>
    public static void iniciar(string token)
    {
        if (tokenPrueba.Value is null) tokenApp = token;
    }

    /// <summary>Se llama al cerrar sesión.</summary>
    public static void cerrar()
    {
        if (tokenPrueba.Value is null) tokenApp = null;
    }

    internal static void usarEnPrueba(string? token) => tokenPrueba.Value = new CajaToken(token);

    private sealed record CajaToken(string? Token);
}

public sealed record TokenAccesoEmitido(string Token, DateTime ExpiraEn);

/*
 * GENERADOR DE TOKENS
 * <<Responsabilidades>>
 * Crea el código de acceso de una sesión y recuerda (en memoria) a qué usuario pertenece
 * y hasta cuándo vale. Reemplaza a los tokens JWT que usaba la versión con API.
 */
public sealed class GeneradorTokens
{
    // Atributos de clase
    private static readonly ConcurrentDictionary<string, DatosToken> Emitidos = new();

    // Atributos de instancia
    private readonly TimeProvider reloj;

    // Constructores
    public GeneradorTokens(TimeProvider reloj)
    {
        this.reloj = reloj;
    }

    // Comandos
    public TokenAccesoEmitido GenerarTokenAcceso(Entidades.Usuario usuario, int minutosVigencia)
    {
        DateTime expira = reloj.GetUtcNow().UtcDateTime.AddMinutes(minutosVigencia);
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        Emitidos[token] = new DatosToken(usuario.Id, usuario.SelloSeguridad, expira);
        return new TokenAccesoEmitido(token, expira);
    }

    // Consultas

    /// <summary>Datos del token si existe y no venció (con 30 segundos de tolerancia).</summary>
    public DatosToken? obtener(string? token)
    {
        if (token is null || !Emitidos.TryGetValue(token, out DatosToken? datos)) return null;
        if (datos.ExpiraEn.AddSeconds(30) < reloj.GetUtcNow().UtcDateTime)
        {
            Emitidos.TryRemove(token, out _);
            return null;
        }
        return datos;
    }

    public sealed record DatosToken(long UsuarioId, string Sello, DateTime ExpiraEn);
}
