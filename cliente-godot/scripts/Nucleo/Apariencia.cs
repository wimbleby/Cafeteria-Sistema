using System;
using System.Collections.Generic;
using Godot;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// Modo claro / modo oscuro. El tema del proyecto (tema/bonbun_tema.tres) es
/// el claro; para el oscuro se recorren sus colores y cajas y se cambia cada
/// color de la paleta de la marca por su par oscuro, según para qué se usa
/// (fondo, borde, texto o sombra). Así no hay que mantener dos temas y todo
/// lo que usa el tema cambia en el momento, sin reabrir pantallas.
/// Lo que se dibuja a mano (gráficos, mesas, comandas) usa los colores de acá.
/// </summary>
public static class Apariencia
{
    public static bool Oscuro { get; private set; }

    /// <summary>Se dispara al cambiar de modo (para redibujar lo que no usa el tema).</summary>
    public static event Action? Cambio;

    // Colores de uso directo en el código.
    public static Color FondoPagina => Oscuro ? new Color("#171416") : new Color("#F7F1F5");
    public static Color FondoTarjeta => Oscuro ? new Color("#262224") : Colors.White;
    public static Color Tinta => Oscuro ? new Color("#EFE7ED") : new Color("#373536");
    public static Color Borde => Oscuro ? new Color("#3E373C") : new Color("#E4D9E2");
    public static Color Acento => Oscuro ? new Color("#D79BC0") : new Color("#9E4F80");
    public static Color TextoSuave => Oscuro ? new Color("#B5ACB2") : new Color("#8A8588");

    private enum Rol { Fondo, Borde, Texto, Sombra }

    private static Theme? _tema;
    private static readonly List<(StringName Tipo, StringName Nombre, Color Original)> Colores = [];
    private static readonly List<(StyleBoxFlat Caja, string Tipo, string Nombre, Color Fondo, Color Borde, Color Sombra)> Cajas = [];

    /// <summary>Par oscuro de cada color de la paleta clara, según su uso (los que no figuran quedan igual).</summary>
    private static Color Mapear(Color c, Rol rol, string tipo, string nombre)
    {
        var clave = c.ToHtml(false).ToUpperInvariant();
        string? oscuro = (clave, rol) switch
        {
            ("FFFFFF", Rol.Fondo) => "262224",
            ("EFE7ED", Rol.Fondo) => "302A2E",
            ("E4D9E2", Rol.Fondo or Rol.Borde) => "3E373C",
            ("D6CAD3", Rol.Fondo or Rol.Borde) => "4D454B",
            ("B9B0B6", Rol.Fondo) => "4D454B",
            ("B9B0B6", Rol.Texto) => "7A7277",
            ("373536", Rol.Texto) => "EFE7ED",
            ("373536", Rol.Borde) => "CFC3CC",
            ("373536", Rol.Sombra) => "000000",
            ("373536", Rol.Fondo) => tipo == "PanelCarbon" ? "100E0F" : nombre.Contains("pressed") ? "6E3459" : "3A3437",
            ("6B6669", Rol.Texto) => "B5ACB2",
            ("6B6669", Rol.Fondo) => "8A8288",
            ("9E4F80", Rol.Texto) => "D79BC0",
            ("8A4370", Rol.Texto) => "E3B3D0",
            ("B3402A", Rol.Texto) => "F08F7E",
            ("B3402A", Rol.Borde) => "E06A55",
            ("FBEDEA", Rol.Fondo) => "3A2220",
            ("2F7A57", Rol.Texto) => "7FC9A2",
            _ => null,
        };
        if (oscuro is null) return c;
        var resultado = new Color(oscuro);
        resultado.A = c.A;
        return resultado;
    }

    private static void Capturar()
    {
        if (_tema is not null) return;
        _tema = ThemeDB.GetProjectTheme();
        if (_tema is null) return;
        var vistas = new HashSet<StyleBoxFlat>();
        foreach (var tipo in _tema.GetTypeList())
        {
            foreach (var nombre in _tema.GetColorList(tipo))
                Colores.Add((tipo, nombre, _tema.GetColor(nombre, tipo)));
            foreach (var nombre in _tema.GetStyleboxList(tipo))
                if (_tema.GetStylebox(nombre, tipo) is StyleBoxFlat caja && vistas.Add(caja))
                    Cajas.Add((caja, tipo, nombre, caja.BgColor, caja.BorderColor, caja.ShadowColor));
        }
    }

    public static void Aplicar(bool oscuro)
    {
        Capturar();
        Oscuro = oscuro;
        if (_tema is not null)
        {
            foreach (var (tipo, nombre, original) in Colores)
                _tema.SetColor(nombre, tipo, oscuro ? Mapear(original, Rol.Texto, tipo, nombre) : original);
            foreach (var (caja, tipo, nombre, fondo, borde, sombra) in Cajas)
            {
                caja.BgColor = oscuro ? Mapear(fondo, Rol.Fondo, tipo, nombre) : fondo;
                caja.BorderColor = oscuro ? Mapear(borde, Rol.Borde, tipo, nombre) : borde;
                caja.ShadowColor = oscuro ? Mapear(sombra, Rol.Sombra, tipo, nombre) : sombra;
            }
        }
        RenderingServer.SetDefaultClearColor(FondoPagina);
        Cambio?.Invoke();
    }
}
