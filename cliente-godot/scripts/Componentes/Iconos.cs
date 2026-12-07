using System.Collections.Generic;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Íconos de línea para el menú y los accesos del inicio. Están escritos como SVG (grilla de 24×24)
/// y se dibujan al vuelo con Image.LoadSvgFromString: no hay archivos que importar y se ven nítidos
/// a cualquier tamaño. Son blancos; el color se pone con Modulate (o con el color de ícono del botón).
/// </summary>
public static class Iconos
{
    private static readonly Dictionary<string, string> Trazos = new()
    {
        ["inicio"] = "<path d=\"M3 11l9-7 9 7\"/><path d=\"M5 10v10h14V10\"/><path d=\"M10 20v-6h4v6\"/>",
        ["carta"] = "<path d=\"M2 5h6a4 4 0 0 1 4 4v11a3 3 0 0 0-3-3H2z\"/><path d=\"M22 5h-6a4 4 0 0 0-4 4v11a3 3 0 0 1 3-3h7z\"/>",
        ["mi-cuenta"] = "<circle cx=\"12\" cy=\"8\" r=\"4\"/><path d=\"M4 21v-1a7 7 0 0 1 16 0v1\"/>",
        ["pedidos"] = "<path d=\"M5 8h14l-1.2 11.2a2 2 0 0 1-2 1.8H8.2a2 2 0 0 1-2-1.8z\"/><path d=\"M9 10V7a3 3 0 0 1 6 0v3\"/>",
        ["puntos"] = "<path d=\"M12 3l2.8 5.7 6.2.9-4.5 4.4 1 6.2L12 17.3l-5.5 2.9 1-6.2L3 9.6l6.2-.9z\"/>",
        ["mi-jornada"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3 2\"/>",
        ["salon"] = "<path d=\"M2 14h20\"/><path d=\"M5 14v6\"/><path d=\"M19 14v6\"/><path d=\"M8 14V7.5h7V14\"/><path d=\"M15 9h1.5a2 2 0 0 1 0 4H15\"/>",
        ["tablero"] = "<path d=\"M6 3h12v18l-3-2-3 2-3-2-3 2z\"/><path d=\"M9 8h6\"/><path d=\"M9 12h6\"/><path d=\"M9 16h3\"/>",
        ["barra"] = "<path d=\"M4 10h12v4a5 5 0 0 1-5 5H9a5 5 0 0 1-5-5z\"/><path d=\"M16 11h1.5a2.5 2.5 0 0 1 0 5H16\"/><path d=\"M8 3v3\"/><path d=\"M12 3v3\"/>",
        ["cocina"] = "<path d=\"M4 11h16v5a4 4 0 0 1-4 4H8a4 4 0 0 1-4-4z\"/><path d=\"M2 11h2\"/><path d=\"M20 11h2\"/><path d=\"M8 11a4 4 0 0 1 8 0\"/><path d=\"M12 7V5\"/>",
        ["caja"] = "<rect x=\"2\" y=\"6\" width=\"20\" height=\"12\" rx=\"2\"/><circle cx=\"12\" cy=\"12\" r=\"2.5\"/><path d=\"M6 10v4\"/><path d=\"M18 10v4\"/>",
        ["catalogo"] = "<path d=\"M3 12V4a1 1 0 0 1 1-1h8l9 9-9 9z\"/><circle cx=\"8\" cy=\"8\" r=\"1.5\"/>",
        ["inventario"] = "<path d=\"M3 7.5L12 3l9 4.5v9L12 21l-9-4.5z\"/><path d=\"M3 7.5l9 4.5 9-4.5\"/><path d=\"M12 12v9\"/>",
        ["compras"] = "<path d=\"M2 3h3l2.5 12h11l2-8H6\"/><circle cx=\"9\" cy=\"20\" r=\"1.5\"/><circle cx=\"17\" cy=\"20\" r=\"1.5\"/>",
        ["fidelizacion"] = "<path d=\"M12 20s-8-4.8-8-10.5A4.5 4.5 0 0 1 12 7a4.5 4.5 0 0 1 8 2.5C20 15.2 12 20 12 20z\"/>",
        ["promociones"] = "<path d=\"M19 5L5 19\"/><circle cx=\"7\" cy=\"7\" r=\"2.5\"/><circle cx=\"17\" cy=\"17\" r=\"2.5\"/>",
        ["personal"] = "<circle cx=\"9\" cy=\"8\" r=\"3.5\"/><path d=\"M2.5 20a6.5 6.5 0 0 1 13 0\"/><path d=\"M15.5 4.6a3.5 3.5 0 0 1 0 6.8\"/><path d=\"M17.5 14.3c2.4.9 4 3 4 5.7\"/>",
        ["reportes"] = "<path d=\"M4 20h16\"/><path d=\"M7 16v-5\"/><path d=\"M12 16V6\"/><path d=\"M17 16v-8\"/>",
        ["usuarios"] = "<rect x=\"3\" y=\"5\" width=\"18\" height=\"14\" rx=\"2\"/><circle cx=\"9\" cy=\"11\" r=\"2\"/><path d=\"M6 16a3 3 0 0 1 6 0\"/><path d=\"M15 10h3\"/><path d=\"M15 14h3\"/>",
        ["sucursales"] = "<path d=\"M4 10v10h16V10\"/><path d=\"M3 10l2-6h14l2 6z\"/><path d=\"M10 20v-5h4v5\"/>",
        ["roles"] = "<path d=\"M12 3l8 3v6c0 4.5-3.4 7.8-8 9-4.6-1.2-8-4.5-8-9V6z\"/><path d=\"M9 12l2 2 4-4\"/>",
        ["auditoria"] = "<path d=\"M9 3h6v3H9z\"/><path d=\"M8 4.5H6a1 1 0 0 0-1 1V20a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V5.5a1 1 0 0 0-1-1h-2\"/><path d=\"M8.5 12h7\"/><path d=\"M8.5 16h4.5\"/>",
        ["flecha"] = "<path d=\"M9 6l6 6-6 6\"/>",
        ["salir"] = "<path d=\"M14 4h4a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-4\"/><path d=\"M10 8l-4 4 4 4\"/><path d=\"M6 12h10\"/>",
        ["apagar"] = "<path d=\"M12 3v8\"/><path d=\"M6.4 6.4a8 8 0 1 0 11.2 0\"/>",
    };

    private static readonly Dictionary<string, Texture2D> Cache = new();

    /// <summary>true si hay un ícono con ese nombre (los nombres coinciden con los ids del menú).</summary>
    public static bool Existe(string nombre) => Trazos.ContainsKey(nombre);

    /// <summary>Textura blanca del ícono, dibujada a <paramref name="px"/> píxeles; null si no existe.</summary>
    public static Texture2D? Para(string nombre, int px = 48)
    {
        if (!Trazos.TryGetValue(nombre, out var trazo)) return null;
        var clave = nombre + "@" + px;
        if (Cache.TryGetValue(clave, out var guardada)) return guardada;
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" "
                  + "stroke=\"#FFFFFF\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" + trazo + "</svg>";
        var imagen = new Image();
        if (imagen.LoadSvgFromString(svg, px / 24f) != Godot.Error.Ok) return null;
        var textura = ImageTexture.CreateFromImage(imagen);
        Cache[clave] = textura;
        return textura;
    }

    /// <summary>Un TextureRect con el ícono, del tamaño y color pedidos (no recibe clics).</summary>
    public static TextureRect Vista(string nombre, float tamano, Color color) => new()
    {
        Texture = Para(nombre, Mathf.CeilToInt(tamano * 2)),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        CustomMinimumSize = new Vector2(tamano, tamano),
        SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        Modulate = color,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
}
