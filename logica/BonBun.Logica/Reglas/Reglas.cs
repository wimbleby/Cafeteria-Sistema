using System.Net.Mail;

namespace BonBun.Reglas;

/// <summary>Reglas de contraseña. Puras: fáciles de probar sin base de datos.</summary>
public static class PoliticaPassword
{
    public const int LongitudMaxima = 128;

    public static IReadOnlyList<string> Validar(string? password, int longitudMinima, string? email = null)
    {
        var errores = new List<string>();
        if (string.IsNullOrEmpty(password))
        {
            errores.Add("La contraseña es obligatoria.");
            return errores;
        }
        if (password.Length < longitudMinima)
            errores.Add($"La contraseña debe tener al menos {longitudMinima} caracteres.");
        if (password.Length > LongitudMaxima)
            errores.Add($"La contraseña no puede superar los {LongitudMaxima} caracteres.");
        if (!password.Any(char.IsLetter))
            errores.Add("La contraseña debe incluir al menos una letra.");
        if (!password.Any(char.IsDigit))
            errores.Add("La contraseña debe incluir al menos un número.");
        if (password.Trim().Length != password.Length)
            errores.Add("La contraseña no puede empezar ni terminar con espacios.");
        if (!string.IsNullOrWhiteSpace(email)
            && string.Equals(password.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase))
            errores.Add("La contraseña no puede ser igual al email.");
        return errores;
    }
}

/// <summary>
/// Bloqueo temporal por intentos fallidos. Al llegar al máximo se bloquea
/// la cuenta por N minutos y el contador vuelve a cero.
/// </summary>
public static class PoliticaBloqueo
{
    public readonly record struct EstadoBloqueo(int IntentosFallidos, DateTime? BloqueadoHasta)
    {
        public bool QuedoBloqueada => BloqueadoHasta is not null;
    }

    public static EstadoBloqueo RegistrarFallo(int intentosActuales, int maxIntentos, int minutosBloqueo, DateTime ahoraUtc)
    {
        if (maxIntentos < 1) maxIntentos = 1;
        if (minutosBloqueo < 1) minutosBloqueo = 1;
        var intentos = intentosActuales + 1;
        if (intentos >= maxIntentos)
            return new EstadoBloqueo(0, ahoraUtc.AddMinutes(minutosBloqueo));
        return new EstadoBloqueo(intentos, null);
    }
}

/// <summary>Normalización y validación de datos personales básicos.</summary>
public static class ReglasDatos
{
    public static string NormalizarEmail(string email) => email.Trim().ToLowerInvariant();

    public static bool EmailValido(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254) return false;
        var e = email.Trim();
        if (e.Contains(' ') || e.Count(c => c == '@') != 1) return false;
        try
        {
            var direccion = new MailAddress(e);
            var dominio = direccion.Host;
            return direccion.Address == e && dominio.Contains('.') && !dominio.StartsWith('.') && !dominio.EndsWith('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static bool NombreValido(string? valor) =>
        !string.IsNullOrWhiteSpace(valor) && valor.Trim().Length is >= 1 and <= 80;

    /// <summary>Teléfono opcional: dígitos, espacios, +, -, paréntesis; entre 6 y 30 caracteres.</summary>
    public static bool TelefonoValido(string? telefono)
    {
        if (string.IsNullOrWhiteSpace(telefono)) return true;
        var t = telefono.Trim();
        return t.Length is >= 6 and <= 30
            && t.All(c => char.IsDigit(c) || c is ' ' or '+' or '-' or '(' or ')')
            && t.Count(char.IsDigit) >= 6;
    }

    /// <summary>Códigos de rol: mayúsculas, números y guion bajo (ej. "BARISTA_SENIOR").</summary>
    public static bool CodigoRolValido(string? codigo) =>
        !string.IsNullOrWhiteSpace(codigo)
        && codigo.Length is >= 3 and <= 40
        && codigo.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')
        && char.IsLetter(codigo[0]);

    /// <summary>
    /// Apodo opcional: hasta 30 caracteres; letras (con acentos), números, espacios y . - _ '.
    /// Vacío es válido (no tiene apodo).
    /// </summary>
    public static bool ApodoValido(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return true;
        var t = valor.Trim();
        return t.Length <= LargoMaximoApodo && t.All(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' or '\'')
               && t.Any(char.IsLetterOrDigit);
    }

    public const int LargoMaximoApodo = 30;

    /// <summary>Apodo listo para guardar: sin espacios de más; null si quedó vacío.</summary>
    public static string? LimpiarApodo(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : string.Join(' ', valor.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static string? LimpiarOpcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
