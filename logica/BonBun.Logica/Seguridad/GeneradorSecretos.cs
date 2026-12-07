using System.Security.Cryptography;
using System.Text;

namespace BonBun.Seguridad;

/// <summary>
/// Secretos aleatorios con el generador criptográfico del sistema
/// (RandomNumberGenerator). Nunca usar System.Random para esto.
/// </summary>
public sealed class GeneradorSecretos
{
    // Sin caracteres que se confunden al dictarlos o leerlos (0/O, 1/l/I).
    private const string Letras = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz";
    private const string Digitos = "23456789";

    public string NuevoTokenRefresco() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public string NuevoSello() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    public string NuevaPasswordTemporal(int longitud)
    {
        longitud = Math.Clamp(longitud, 10, 64);
        var todos = Letras + Digitos;
        var caracteres = new char[longitud];
        // Garantiza al menos una letra y un dígito (lo exige la política).
        caracteres[0] = Letras[RandomNumberGenerator.GetInt32(Letras.Length)];
        caracteres[1] = Digitos[RandomNumberGenerator.GetInt32(Digitos.Length)];
        for (var i = 2; i < longitud; i++)
            caracteres[i] = todos[RandomNumberGenerator.GetInt32(todos.Length)];
        RandomNumberGenerator.Shuffle(caracteres.AsSpan());
        return new string(caracteres);
    }
}
