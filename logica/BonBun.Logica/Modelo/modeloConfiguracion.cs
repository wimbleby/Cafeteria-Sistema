
namespace BonBun.Modelo;

public sealed class modeloConfiguracion : modeloBase
{
    public async Task<IReadOnlyDictionary<string, string>> obtenerTodo()
    {
        var filas = await consultar<FilaConfiguracion>("SELECT clave, valor FROM configuracion");
        return filas.ToDictionary(f => f.Clave, f => f.Valor, StringComparer.Ordinal);
    }

    private sealed class FilaConfiguracion
    {
        public string Clave { get; set; } = "";
        public string Valor { get; set; } = "";
    }
}
