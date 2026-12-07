using System.Globalization;

namespace BonBun.Control.Servicios;

/// <summary>Parámetros de seguridad vigentes (tabla "configuracion").</summary>
public sealed record PoliticaSeguridad(
    int MaxIntentosLogin,
    int MinutosBloqueo,
    int LongitudMinimaPassword,
    int LongitudPasswordTemporal,
    int MinutosTokenAcceso,
    int DiasTokenRefresco)
{
    public static PoliticaSeguridad PorDefecto { get; } = new(5, 15, 8, 12, 15, 14);
}

/// <summary>
/// Lee la política de seguridad de la base. Si un valor falta o es inválido
/// usa el valor por defecto y lo limita a un rango seguro: un error de
/// carga en la configuración nunca debe dejar el sistema sin protección.
/// </summary>
public sealed class ServicioPoliticas
{
    // Atributos de instancia
    private readonly modeloConfiguracion configuracion;

    // Constructores
    public ServicioPoliticas(
        modeloConfiguracion configuracion)
    {
        this.configuracion = configuracion;
    }

    public async Task<PoliticaSeguridad> obtener()
    {
        var valores = await configuracion.obtenerTodo();
        var d = PoliticaSeguridad.PorDefecto;
        return new PoliticaSeguridad(
            Entero(valores, ClavesConfiguracion.MaxIntentosLogin, d.MaxIntentosLogin, 3, 20),
            Entero(valores, ClavesConfiguracion.MinutosBloqueo, d.MinutosBloqueo, 1, 1440),
            Entero(valores, ClavesConfiguracion.LongitudMinimaPassword, d.LongitudMinimaPassword, 8, 64),
            Entero(valores, ClavesConfiguracion.LongitudPasswordTemporal, d.LongitudPasswordTemporal, 10, 32),
            Entero(valores, ClavesConfiguracion.MinutosTokenAcceso, d.MinutosTokenAcceso, 5, 120),
            Entero(valores, ClavesConfiguracion.DiasTokenRefresco, d.DiasTokenRefresco, 1, 90));
    }

    private static int Entero(IReadOnlyDictionary<string, string> valores, string clave, int porDefecto, int minimo, int maximo)
    {
        if (!valores.TryGetValue(clave, out var texto)
            || !int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var valor))
            valor = porDefecto;
        return Math.Clamp(valor, minimo, maximo);
    }
}
