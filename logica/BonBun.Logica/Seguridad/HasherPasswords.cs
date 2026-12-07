using System.Security.Cryptography;
using System.Text;

namespace BonBun.Seguridad;

public enum ResultadoVerificacionPassword
{
    Fallida,
    Exitosa,
    ExitosaRequiereRehash,
}

/*
 * HASHER DE CONTRASEÑAS
 * <<Responsabilidades>>
 * Las contraseñas nunca se guardan tal cual: se guarda su SHA1 en hexadecimal
 * (40 caracteres en minúscula), igual que el método generarSHA1 visto en clase.
 * Si una cuenta todavía tiene una contraseña guardada con el formato del sistema
 * anterior (con API), se acepta una vez y se vuelve a guardar en SHA1.
 */
public sealed class HasherPasswords
{
    // Consultas

    /// <summary>Devuelve el SHA1 de la cadena en hexadecimal (como en el apunte "registrandoEnLaBaseDeDatos").</summary>
    public static string generarSHA1(string cadena)
    {
        UTF8Encoding enc = new UTF8Encoding();
        byte[] data = enc.GetBytes(cadena);
        byte[] result;
        using (SHA1 sha = SHA1.Create())
        {
            result = sha.ComputeHash(data);
        }
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < result.Length; i++)
        {
            // Cada byte en hexadecimal con dos dígitos (por ejemplo 0a, ff).
            sb.Append(result[i].ToString("x2"));
        }
        return sb.ToString();
    }

    public string Hashear(string password)
    {
        return generarSHA1(password);
    }

    public ResultadoVerificacionPassword Verificar(string hash, string password)
    {
        if (string.IsNullOrEmpty(hash))
            return ResultadoVerificacionPassword.Fallida;
        if (hash.Length == 40)
            return string.Equals(hash, generarSHA1(password), StringComparison.OrdinalIgnoreCase)
                ? ResultadoVerificacionPassword.Exitosa
                : ResultadoVerificacionPassword.Fallida;
        // Formato del sistema anterior: si coincide, se vuelve a guardar en SHA1.
        return VerificarFormatoAnterior(hash, password)
            ? ResultadoVerificacionPassword.ExitosaRequiereRehash
            : ResultadoVerificacionPassword.Fallida;
    }

    /// <summary>Contraseñas guardadas por la versión con API (PBKDF2 de ASP.NET Core Identity, versión 3).</summary>
    private static bool VerificarFormatoAnterior(string hash, string password)
    {
        try
        {
            byte[] datos = Convert.FromBase64String(hash);
            if (datos.Length < 13 || datos[0] != 0x01) return false;
            int prf = LeerEntero(datos, 1);
            int iteraciones = LeerEntero(datos, 5);
            int largoSal = LeerEntero(datos, 9);
            if (largoSal < 16 || 13 + largoSal >= datos.Length) return false;
            byte[] sal = datos.AsSpan(13, largoSal).ToArray();
            byte[] esperado = datos.AsSpan(13 + largoSal).ToArray();
            HashAlgorithmName algoritmo = prf switch
            {
                0 => HashAlgorithmName.SHA1,
                1 => HashAlgorithmName.SHA256,
                _ => HashAlgorithmName.SHA512,
            };
            byte[] calculado = Rfc2898DeriveBytes.Pbkdf2(password, sal, iteraciones, algoritmo, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static int LeerEntero(byte[] datos, int posicion) =>
        (datos[posicion] << 24) | (datos[posicion + 1] << 16) | (datos[posicion + 2] << 8) | datos[posicion + 3];
}
