using System;
using System.Collections.Generic;
using System.Linq;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Gráficos simples para los reportes, dibujados a mano con los colores de la
/// marca (sin librerías). Barras horizontales para rankings, columnas para
/// series en el tiempo y una dona para repartos (medios de pago).
/// </summary>
public static class Graficos
{
    // Siguen el modo claro / oscuro (ver Apariencia).
    public static Color Carbon => Apariencia.Oscuro ? new Color("#CFC3CC") : new Color("#373536");
    public static readonly Color Rosa = new("#C075A2");
    public static Color Lila => Apariencia.Borde;
    public static Color Gris => Apariencia.TextoSuave;

    /// <summary>Paleta para repartos: se alternan tonos para que dos vecinos no se confundan.</summary>
    public static Color[] Paleta => Apariencia.Oscuro
        ? [new("#C075A2"), new("#EFE7ED"), new("#E0A9C9"), new("#8A7A86"), new("#B5ACB2"), new("#9E4F80"), new("#F3D3E6"), new("#5E5459")]
        : [new("#C075A2"), new("#373536"), new("#9E4F80"), new("#B9A7B5"), new("#6E6A6C"), new("#E0A9C9"), new("#5A2E4B"), new("#D3C6D0")];

    /// <summary>Una barra por fila: etiqueta, barra proporcional al mayor valor y el valor ya formateado.</summary>
    public static VBoxContainer Barras(IEnumerable<(string Etiqueta, decimal Valor, string Texto)> datos, float anchoEtiqueta = 220, Color? color = null)
    {
        var lista = datos.ToList();
        var maximo = lista.Count == 0 ? 0 : lista.Max(d => d.Valor);
        var caja = new VBoxContainer();
        caja.AddThemeConstantOverride("separation", 6);
        if (lista.Count == 0)
        {
            caja.AddChild(Ui.Texto("Sin datos en este período.", "TextoSecundario"));
            return caja;
        }
        foreach (var (etiqueta, valor, texto) in lista)
        {
            var nombre = Ui.Texto(etiqueta);
            nombre.CustomMinimumSize = new Vector2(anchoEtiqueta, 0);
            nombre.ClipText = true;
            nombre.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            nombre.TooltipText = etiqueta;
            nombre.MouseFilter = Control.MouseFilterEnum.Pass;
            var barra = new BarraProporcion
            {
                Fraccion = maximo <= 0 ? 0 : (float)(valor / maximo),
                Relleno = color ?? Rosa,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(80, 22),
            };
            var cifra = Ui.Texto(texto, "Subtitulo");
            cifra.CustomMinimumSize = new Vector2(130, 0);
            cifra.HorizontalAlignment = HorizontalAlignment.Right;
            caja.AddChild(Ui.Fila(10, nombre, barra, cifra));
        }
        return caja;
    }

    /// <summary>Una tarjeta con título y contenido, para agrupar cada bloque del reporte.</summary>
    public static PanelContainer Bloque(string titulo, Control contenido, string? nota = null)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Tarjeta", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var col = Ui.Columna(10, Ui.Texto(titulo, "Titulo"));
        if (nota is not null) col.AddChild(Ui.Texto(nota, "TextoSecundario", true));
        col.AddChild(contenido);
        panel.AddChild(col);
        return panel;
    }

    /// <summary>Indicador grande: nombre, valor y (opcional) la variación contra el período anterior.</summary>
    public static PanelContainer Indicador(string nombre, string valor, decimal? actual = null, decimal? anterior = null, string? ayuda = null, bool menosEsMejor = false)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "TarjetaPlana", CustomMinimumSize = new Vector2(200, 0) };
        var col = Ui.Columna(4, Ui.Texto(nombre, "TextoSecundario"), Ui.Texto(valor, "TituloGrande"));
        if (actual is { } a && anterior is { } b)
        {
            if (b == 0)
                col.AddChild(Ui.Insignia(a == 0 ? "Igual que antes" : "Sin datos antes", "InsigniaApagada"));
            else
            {
                var cambio = (a - b) / Math.Abs(b) * 100;
                var texto = cambio == 0 ? "Igual que antes" : $"{(cambio > 0 ? "▲" : "▼")} {Math.Abs(cambio):0.#}% vs. anterior";
                var bueno = menosEsMejor ? cambio < 0 : cambio > 0;
                col.AddChild(Ui.Insignia(texto, cambio == 0 ? "InsigniaApagada" : bueno ? "InsigniaRosa" : "InsigniaError"));
            }
        }
        if (ayuda is not null) col.AddChild(Ui.Texto(ayuda, "TextoSecundario", true));
        if (ayuda is not null) panel.TooltipText = ayuda;
        panel.AddChild(col);
        return panel;
    }

    /// <summary>Dona con leyenda al costado.</summary>
    public static HFlowContainer Dona(IEnumerable<(string Etiqueta, decimal Valor, string Texto)> datos)
    {
        var lista = datos.Where(d => d.Valor > 0).ToList();
        var fila = new HFlowContainer();
        fila.AddThemeConstantOverride("h_separation", 24);
        fila.AddThemeConstantOverride("v_separation", 12);
        if (lista.Count == 0)
        {
            fila.AddChild(Ui.Texto("Sin datos en este período.", "TextoSecundario"));
            return fila;
        }
        var total = lista.Sum(d => d.Valor);
        fila.AddChild(new DonaGrafico { Valores = lista.Select(d => (float)d.Valor).ToArray(), CustomMinimumSize = new Vector2(170, 170) });
        var leyenda = Ui.Columna(8);
        leyenda.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        for (var i = 0; i < lista.Count; i++)
        {
            var muestra = new ColorRect { Color = Paleta[i % Paleta.Length], CustomMinimumSize = new Vector2(14, 14), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            leyenda.AddChild(Ui.Fila(8, muestra, Ui.Texto(lista[i].Etiqueta, "Subtitulo"),
                Ui.Texto($"{lista[i].Texto} · {lista[i].Valor / total * 100:0.#}%", "TextoSecundario")));
        }
        fila.AddChild(leyenda);
        return fila;
    }
}

/// <summary>Barra horizontal que llena una fracción de su ancho.</summary>
public partial class BarraProporcion : Control
{
    public float Fraccion { get; set; }
    public Color Relleno { get; set; } = Graficos.Rosa;

    public override void _Ready() => Resized += QueueRedraw;

    public override void _Draw()
    {
        var alto = Size.Y * 0.7f;
        var y = (Size.Y - alto) / 2;
        DrawRect(new Rect2(0, y, Size.X, alto), new Color(Graficos.Lila, 0.55f));
        var ancho = Math.Max(Fraccion > 0 ? 3 : 0, Size.X * Math.Clamp(Fraccion, 0, 1));
        if (ancho > 0) DrawRect(new Rect2(0, y, ancho, alto), Relleno);
    }
}

/// <summary>
/// Columnas verticales con su etiqueta abajo (por hora del día o por fecha).
/// Al pasar el mouse sobre una columna se ve el valor exacto.
/// </summary>
public partial class Columnas : Control
{
    private (string Etiqueta, float Valor, string Texto)[] _datos = [];
    private int _resaltada = -1;

    public Columnas() => CustomMinimumSize = new Vector2(0, 220);

    public void Mostrar(IEnumerable<(string Etiqueta, decimal Valor, string Texto)> datos)
    {
        _datos = datos.Select(d => (d.Etiqueta, (float)d.Valor, d.Texto)).ToArray();
        QueueRedraw();
    }

    public override void _Ready()
    {
        Resized += QueueRedraw;
        MouseExited += () => { _resaltada = -1; TooltipText = ""; QueueRedraw(); };
    }

    public override void _GuiInput(InputEvent evento)
    {
        if (evento is not InputEventMouseMotion m || _datos.Length == 0) return;
        var i = Math.Clamp((int)(m.Position.X / (Size.X / _datos.Length)), 0, _datos.Length - 1);
        if (i == _resaltada) return;
        _resaltada = i;
        TooltipText = $"{_datos[i].Etiqueta}: {_datos[i].Texto}";
        QueueRedraw();
    }

    public override void _Draw()
    {
        var fuente = GetThemeDefaultFont();
        const int tam = 13;
        var abajo = Size.Y - 22;
        DrawLine(new Vector2(0, abajo), new Vector2(Size.X, abajo), Graficos.Lila, 1);
        if (_datos.Length == 0)
        {
            DrawString(fuente, new Vector2(0, abajo / 2), "Sin datos en este período.", HorizontalAlignment.Left, -1, tam, Graficos.Gris);
            return;
        }
        var maximo = Math.Max(_datos.Max(d => d.Valor), 0.0001f);
        var paso = Size.X / _datos.Length;
        var ancho = Math.Max(2, paso * 0.68f);
        // Etiquetas salteadas si no entran.
        var cada = Math.Max(1, (int)Math.Ceiling(46 / paso));
        for (var i = 0; i < _datos.Length; i++)
        {
            var alto = (abajo - 18) * (_datos[i].Valor / maximo);
            var x = i * paso + (paso - ancho) / 2;
            DrawRect(new Rect2(x, abajo - alto, ancho, alto), i == _resaltada ? Graficos.Carbon : Graficos.Rosa);
            if (i % cada == 0)
                DrawString(fuente, new Vector2(i * paso, Size.Y - 4), _datos[i].Etiqueta, HorizontalAlignment.Center, paso * cada, tam, Graficos.Gris);
        }
        if (_resaltada >= 0)
        {
            var d = _datos[_resaltada];
            DrawString(fuente, new Vector2(0, 14), $"{d.Etiqueta}: {d.Texto}", HorizontalAlignment.Left, -1, 14, Graficos.Carbon);
        }
    }
}

/// <summary>Dona de repartos; los colores siguen el orden de <see cref="Graficos.Paleta"/>.</summary>
public partial class DonaGrafico : Control
{
    public float[] Valores { get; set; } = [];

    public override void _Ready() => Resized += QueueRedraw;

    public override void _Draw()
    {
        var total = Valores.Sum();
        if (total <= 0) return;
        var centro = Size / 2;
        var radio = Math.Min(Size.X, Size.Y) / 2 - 2;
        var interno = radio * 0.58f;
        var inicio = -Mathf.Pi / 2;
        for (var i = 0; i < Valores.Length; i++)
        {
            var barrido = Mathf.Tau * Valores[i] / total;
            var pasos = Math.Max(2, (int)(barrido / 0.05f));
            var color = Graficos.Paleta[i % Graficos.Paleta.Length];
            // En trapecios chicos (siempre convexos) para que el relleno no falle con porciones grandes.
            for (var p = 0; p < pasos; p++)
            {
                var a = Vector2.FromAngle(inicio + barrido * p / pasos);
                var b = Vector2.FromAngle(inicio + barrido * (p + 1) / pasos);
                DrawColoredPolygon([centro + a * radio, centro + b * radio, centro + b * interno, centro + a * interno], color);
            }
            inicio += barrido;
        }
    }
}
