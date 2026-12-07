using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// Copia de la carta (y de una cuenta de cliente de ejemplo) que viaja dentro de la app,
/// para mirarla en el celular sin conexión con la base de datos. Se genera al exportar
/// en res://muestra/: indice.json dice qué archivo tiene cada dato. Es solo lectura:
/// no se pueden hacer pedidos ni cambios.
/// </summary>
public static class Muestra
{
    private const string Carpeta = "res://muestra/";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Indice(DateTime Generada, string? Servidor, Dictionary<string, string> Rutas);

    private static Indice? _indice;
    private static bool _leido;

    private static Indice? Datos
    {
        get
        {
            if (_leido) return _indice;
            _leido = true;
            try
            {
                if (FileAccess.FileExists(Carpeta + "indice.json"))
                    _indice = JsonSerializer.Deserialize<Indice>(FileAccess.GetFileAsString(Carpeta + "indice.json"), Json);
            }
            catch (JsonException ex)
            {
                GD.PushWarning($"La muestra sin conexión está dañada: {ex.Message}");
            }
            return _indice;
        }
    }

    /// <summary>true si esta copia de la app trae la muestra.</summary>
    public static bool Disponible => Datos is { Rutas.Count: > 0 } d && d.Rutas.ContainsKey("/api/v1/auth/yo");

    /// <summary>Fecha en que se copiaron los datos.</summary>
    public static DateTime? Generada => Datos?.Generada;

    /// <summary>Bytes guardados con esa clave (texto JSON o una imagen), o null si no está.</summary>
    public static byte[]? Bytes(string clave)
    {
        if (Datos is not { } d || !d.Rutas.TryGetValue(clave, out var nombre)) return null;
        var bytes = FileAccess.GetFileAsBytes(Carpeta + nombre);
        return bytes.Length > 0 ? bytes : null;
    }

    /// <summary>Dato guardado con esa clave, o null si no está.</summary>
    public static T? Leer<T>(string clave) where T : class
    {
        var datos = Bytes(clave);
        if (datos is null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(datos, Json);
        }
        catch (JsonException ex)
        {
            GD.PushError($"Muestra: no se pudo leer {clave}: {ex.Message}");
            return null;
        }
    }

    public const string MensajeSoloLectura =
        "Esto no está disponible en la muestra sin conexión. Para pedir o hacer cambios, usá la app en la computadora del local.";

    /// <summary>
    /// En la muestra sin conexión devuelve el dato guardado con esa clave; si no, llama a la clase control.
    /// </summary>
    public static async Task<Resultado<T>> O<T>(string clave, Func<Task<Resultado<T>>> llamada)
    {
        if (!Sesion.Instancia.EnMuestra) return await llamada();
        var datos = Bytes(clave);
        if (datos is null)
            return Resultado<T>.Falla(new ErrorControl(TipoError.NoEncontrado, "Esta parte no está incluida en la muestra sin conexión."));
        try
        {
            return Resultado<T>.Ok(JsonSerializer.Deserialize<T>(datos, Json)!);
        }
        catch (JsonException ex)
        {
            GD.PushError($"Muestra: no se pudo leer {clave}: {ex.Message}");
            return Resultado<T>.Falla(new ErrorControl(TipoError.Interno, "La muestra sin conexión de esta app está desactualizada."));
        }
    }
}
