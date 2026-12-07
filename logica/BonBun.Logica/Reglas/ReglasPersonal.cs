namespace BonBun.Reglas;

/// <summary>Tipos de documento que se adjuntan a la ficha del empleado.</summary>
public static class TiposDocumentoEmpleado
{
    public const string Dni = "DNI";
    public const string FichaMedica = "FICHA_MEDICA";
    public const string Curriculum = "CURRICULUM";
    public const string Otro = "OTRO";

    public static readonly IReadOnlyList<string> Todos = [Dni, FichaMedica, Curriculum, Otro];

    /// <summary>Los de salud solo los ve quien tiene el permiso de datos sensibles.</summary>
    public static bool EsSensible(string tipo) => tipo == FichaMedica;
}

/// <summary>
/// Validaciones de la ficha del empleado (Argentina): DNI, CUIL con su dígito
/// verificador, edad mínima para trabajar, grupo sanguíneo y archivos adjuntos.
/// </summary>
public static class ReglasPersonal
{
    public const int EdadMinima = 16;
    public const int EdadMaxima = 100;
    public const int TamanoMaximoDocumento = 5 * 1024 * 1024; // 5 MB

    public static readonly IReadOnlyList<string> GruposSanguineos = ["0+", "0-", "A+", "A-", "B+", "B-", "AB+", "AB-"];

    /// <summary>Solo los dígitos de lo escrito (acepta "30.123.456" o "20-30123456-7").</summary>
    public static string Digitos(string? valor) => new((valor ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>DNI normalizado (7 u 8 dígitos, sin puntos) o null si no es válido.</summary>
    public static string? NormalizarDni(string? valor)
    {
        var d = Digitos(valor).TrimStart('0');
        return d.Length is >= 7 and <= 8 && (valor ?? "").All(c => char.IsAsciiDigit(c) || c is '.' or ' ') ? d : null;
    }

    /// <summary>CUIL/CUIT normalizado (11 dígitos) si el formato y el dígito verificador son correctos.</summary>
    public static string? NormalizarCuil(string? valor)
    {
        if ((valor ?? "").Any(c => !(char.IsAsciiDigit(c) || c is '-' or ' ' or '.'))) return null;
        var d = Digitos(valor);
        if (d.Length != 11 || d[..2] is not ("20" or "23" or "24" or "27")) return null;
        int[] pesos = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var suma = 0;
        for (var i = 0; i < 10; i++) suma += (d[i] - '0') * pesos[i];
        var resto = 11 - suma % 11;
        var verificador = resto switch { 11 => 0, 10 => 9, _ => resto };
        return d[10] - '0' == verificador ? d : null;
    }

    /// <summary>El CUIL lleva el DNI en el medio (completado con ceros a 8 dígitos).</summary>
    public static bool CuilCoincideConDni(string cuil, string dni) => cuil.Substring(2, 8) == dni.PadLeft(8, '0');

    public static int Edad(DateOnly nacimiento, DateOnly hoy)
    {
        var edad = hoy.Year - nacimiento.Year;
        if (hoy < nacimiento.AddYears(edad)) edad--;
        return edad;
    }

    /// <summary>"a+", "O+", "ab -" → "A+", "0+", "AB-"; null si no es un grupo válido.</summary>
    public static string? NormalizarGrupoSanguineo(string? valor)
    {
        var g = new string((valor ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant().Replace('O', '0');
        return GruposSanguineos.Contains(g) ? g : null;
    }

    /// <summary>Formato para mostrar: 20-30123456-7.</summary>
    public static string FormatearCuil(string cuil) => $"{cuil[..2]}-{cuil[2..10]}-{cuil[10]}";

    /// <summary>
    /// Tipo real del archivo según su contenido (no la extensión): PDF o imagen
    /// PNG/JPG/WebP. Devuelve el tipo MIME o un mensaje de error.
    /// </summary>
    public static (string? TipoMime, string? Error) ValidarDocumento(ReadOnlySpan<byte> datos)
    {
        if (datos.Length == 0) return (null, "El archivo está vacío.");
        if (datos.Length > TamanoMaximoDocumento) return (null, "El archivo pesa más de 5 MB. Escanealo con menos resolución o comprimilo.");
        if (datos.Length >= 5 && datos[..5].SequenceEqual("%PDF-"u8)) return ("application/pdf", null);
        if (ValidadorImagen.Analizar(datos) is { } imagen) return (imagen.TipoMime, null);
        return (null, "Solo se aceptan archivos PDF o imágenes PNG, JPG o WebP.");
    }

    /// <summary>Nombre de archivo seguro para guardar y devolver (sin rutas ni caracteres raros).</summary>
    public static string LimpiarNombreArchivo(string? nombre, string tipoMime)
    {
        var baseNombre = Path.GetFileName((nombre ?? "").Replace('\\', '/'));
        var limpio = new string(baseNombre.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ' ? c : '_').ToArray()).Trim(' ', '.');
        if (limpio.Length > 120) limpio = limpio[..120];
        var extension = tipoMime switch
        {
            "application/pdf" => ".pdf",
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => ".jpg",
        };
        if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(limpio))) limpio = "documento";
        return Path.ChangeExtension(limpio, extension);
    }
}
