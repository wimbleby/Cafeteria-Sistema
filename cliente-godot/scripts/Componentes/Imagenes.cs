using System.Collections.Generic;
using System.Threading.Tasks;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Imágenes de productos: se descargan de la API (con la sesión) una sola
/// vez y quedan en memoria mientras la app está abierta.
/// </summary>
public static class Imagenes
{
    private static readonly Dictionary<string, Task<Texture2D?>> Cache = new();

    public static Task<Texture2D?> ObtenerAsync(string codigo)
    {
        if (!Cache.TryGetValue(codigo, out var tarea))
        {
            tarea = DescargarAsync(codigo);
            Cache[codigo] = tarea;
        }
        return tarea;
    }

    /// <summary>Guarda una imagen recién subida (así no se vuelve a descargar).</summary>
    public static void Recordar(string codigo, byte[] datos)
    {
        var textura = Decodificar(datos);
        if (textura is not null) Cache[codigo] = Task.FromResult<Texture2D?>(textura);
    }

    public static void Olvidar() => Cache.Clear();

    private static async Task<Texture2D?> DescargarAsync(string codigo)
    {
        byte[]? datos;
        if (Sesion.Instancia.EnMuestra)
            datos = Muestra.Bytes("/api/v1/catalogo/imagenes/" + codigo);
        else
        {
            var r = await new controlCatalogo().obtenerImagen(codigo);
            datos = r.Exito ? r.Valor!.Contenido : null;
        }
        if (datos is null)
        {
            Cache.Remove(codigo); // se reintenta la próxima vez
            return null;
        }
        return Decodificar(datos);
    }

    public static Texture2D? Decodificar(byte[] datos)
    {
        var imagen = new Image();
        Godot.Error error;
        if (datos.Length > 8 && datos[0] == 0x89 && datos[1] == 0x50) error = imagen.LoadPngFromBuffer(datos);
        else if (datos.Length > 3 && datos[0] == 0xFF && datos[1] == 0xD8) error = imagen.LoadJpgFromBuffer(datos);
        else if (datos.Length > 12 && datos[8] == (byte)'W' && datos[9] == (byte)'E') error = imagen.LoadWebpFromBuffer(datos);
        else return null;
        if (error != Godot.Error.Ok) return null;
        imagen.GenerateMipmaps();
        return ImageTexture.CreateFromImage(imagen);
    }
}

/// <summary>
/// Foto del producto o, si no tiene, un cuadrado lila con su inicial.
/// </summary>
public partial class FotoProducto : PanelContainer
{
    private readonly string? _codigo;
    private readonly TextureRect _textura;
    private readonly Label _inicial;

    public FotoProducto(string nombre, string? codigo, Vector2 tamano)
    {
        _codigo = codigo;
        ThemeTypeVariation = "SuperficieLila";
        CustomMinimumSize = tamano;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        _inicial = new Label
        {
            Text = string.IsNullOrEmpty(nombre) ? "?" : nombre[..1].ToUpperInvariant(),
            ThemeTypeVariation = "TituloGrande",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _inicial.AddThemeColorOverride("font_color", Apariencia.Acento);
        AddChild(_inicial);
        _textura = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_textura);
    }

    public override async void _Ready()
    {
        if (_codigo is null) return;
        var textura = await Imagenes.ObtenerAsync(_codigo);
        if (textura is null || !IsInstanceValid(this)) return;
        _textura.Texture = textura;
        _textura.Visible = true;
        _inicial.Visible = false;
    }
}
