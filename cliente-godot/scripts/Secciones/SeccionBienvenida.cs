using System;
using System.Collections.Generic;
using System.Linq;
using BonBunCoffee.Componentes;
using BonBunCoffee.Nucleo;
using BonBunCoffee.Pantallas;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Inicio: una franja de bienvenida (saludo, fecha y datos de la cuenta) y los accesos a cada
/// sección como tarjetas con ícono, agrupadas por espacio de trabajo. La grilla se acomoda sola
/// al ancho (de 1 a 4 columnas) y los colores siguen el modo claro u oscuro.
/// </summary>
public partial class SeccionBienvenida : ScrollContainer
{
    // Nombres fijos en castellano: no dependen de la configuración regional del dispositivo.
    private static readonly string[] Dias = ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"];
    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio",
        "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    private const float AnchoTarjeta = 320;
    private const int Separacion = 14;

    private VBoxContainer _columna = null!;
    private readonly List<GridContainer> _grillas = new();
    private Control? _conejo;
    private MarginContainer? _margenFranja;
    private float _ancho = 1000;

    public override void _Ready()
    {
        _columna = GetNode<VBoxContainer>("Columna");
        Apariencia.Cambio += Construir;
        Construir();
        Ui.AjustarAlAncho(this, AlCambiarAncho);
    }

    public override void _ExitTree() => Apariencia.Cambio -= Construir;

    private void Construir()
    {
        var perfil = Sesion.Instancia.Perfil;
        if (perfil is null) return;
        Ui.Limpiar(_columna);
        _grillas.Clear();

        _columna.AddChild(Franja(perfil));

        // Accesos a lo que ya funciona, agrupados como en el menú.
        var grupos = MenuPrincipal.VisiblesPara(Sesion.Instancia)
            .Select(g => (g.Key, Items: g.Where(i => !i.Pendiente && i.Id != "inicio").ToList()))
            .Where(g => g.Items.Count > 0)
            .ToList();
        if (grupos.Count > 0)
        {
            _columna.AddChild(Ui.Texto("¿Qué querés hacer?", "Titulo"));
            foreach (var (grupo, items) in grupos)
            {
                var color = MenuPrincipal.ColorDeGrupo(grupo);
                var bloque = Ui.Columna(10, TituloGrupo(grupo, color));
                var grilla = new GridContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                grilla.AddThemeConstantOverride("h_separation", Separacion);
                grilla.AddThemeConstantOverride("v_separation", Separacion);
                foreach (var item in items) grilla.AddChild(Acceso(item, color));
                bloque.AddChild(grilla);
                _grillas.Add(grilla);
                _columna.AddChild(bloque);
            }
        }

        // Lo que todavía está planificado para sus roles (si queda algo).
        var proximos = MenuPrincipal.Items.Where(i => i.Pendiente && i.VisiblePara(Sesion.Instancia)).OrderBy(i => i.Etapa).ToList();
        if (proximos.Count > 0)
        {
            var viene = Ui.Columna(10, Ui.Texto("Lo que viene", "Subtitulo"));
            foreach (var item in proximos)
                viene.AddChild(Ui.Fila(10, Ui.Insignia($"Etapa {item.Etapa}", "InsigniaApagada"), Ui.Texto(item.Titulo, "", true)));
            _columna.AddChild(new PanelContainer { ThemeTypeVariation = "TarjetaPlana" }.Con(viene));
        }

        // Un poco de aire al final para que la última fila no quede pegada al borde.
        _columna.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        AlCambiarAncho(_ancho);
    }

    // ------------------------------------------------------------------ Franja de bienvenida

    private Control Franja(PerfilUsuario perfil)
    {
        var oscuro = Apariencia.Oscuro;
        var fondo = new Color(oscuro ? "#4A2A40" : "#9E4F80");
        var texto = new Color(oscuro ? "#FCEFF7" : "#FFFFFF");
        var suave = new Color(oscuro ? "#DDB8CF" : "#F6DDEB");

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Caja(fondo, radio: 24));

        _margenFranja = new MarginContainer();
        var fila = new HBoxContainer();
        fila.AddThemeConstantOverride("separation", 24);

        var hoy = DateTime.Now;
        var hora = hoy.Hour;
        var saludo = hora < 6 ? "Buenas noches" : hora < 13 ? "Buen día" : hora < 20 ? "Buenas tardes" : "Buenas noches";
        var dia = Dias[(int)hoy.DayOfWeek];

        var textos = Ui.Columna(6);
        textos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        textos.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var fecha = Ui.Texto($"{char.ToUpperInvariant(dia[0])}{dia[1..]} {hoy.Day} de {Meses[hoy.Month - 1]}", "EtiquetaCampo");
        fecha.AddThemeColorOverride("font_color", suave);
        var titulo = Ui.Texto($"{saludo}, {Modelos.Saludo.NombrePara(perfil)}", "TituloGrande", true);
        titulo.AddThemeColorOverride("font_color", texto);
        var bajada = Ui.Texto(perfil.EsEmpleado ? "Elegí por dónde empezar hoy." : "¿Qué se te antoja hoy?", "", true);
        bajada.AddThemeColorOverride("font_color", suave);
        textos.AddChild(fecha);
        textos.AddChild(titulo);
        textos.AddChild(bajada);

        // Datos de la cuenta como etiquetas sobre la franja.
        var datos = new HFlowContainer();
        datos.AddThemeConstantOverride("h_separation", 8);
        datos.AddThemeConstantOverride("v_separation", 8);
        foreach (var rol in perfil.Roles) datos.AddChild(Etiqueta(rol.Nombre, texto, fuerte: true));
        if (perfil.Sucursales.FirstOrDefault(s => s.EsPrincipal) is { } principal) datos.AddChild(Etiqueta("Sucursal " + principal.Nombre, texto));
        if (perfil.Empleado is { } emp) datos.AddChild(Etiqueta("Legajo " + emp.Legajo, texto));
        if (perfil.Cliente is { } cli) datos.AddChild(Etiqueta("Cliente desde el " + Ui.Fecha(cli.RegistradoEn, false), texto));
        if (datos.GetChildCount() > 0)
        {
            textos.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
            textos.AddChild(datos);
        }
        fila.AddChild(textos);

        // Bon & Bun saludando a la derecha (se esconde en pantallas angostas).
        var conejo = GD.Load<PackedScene>("res://escenas/componentes/Conejo.tscn").Instantiate<Control>();
        conejo.CustomMinimumSize = new Vector2(150, 136);
        conejo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        conejo.MouseFilter = MouseFilterEnum.Ignore;
        _conejo = conejo;
        fila.AddChild(conejo);

        _margenFranja.AddChild(fila);
        panel.AddChild(_margenFranja);
        return panel;
    }

    private static Label Etiqueta(string texto, Color color, bool fuerte = false)
    {
        var l = new Label { Text = texto, ThemeTypeVariation = "Insignia", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        l.AddThemeColorOverride("font_color", color);
        var caja = Caja(new Color(1, 1, 1, fuerte ? 0.24f : 0.13f), radio: 10);
        caja.ContentMarginLeft = caja.ContentMarginRight = 11;
        caja.ContentMarginTop = caja.ContentMarginBottom = 4;
        l.AddThemeStyleboxOverride("normal", caja);
        return l;
    }

    // ------------------------------------------------------------------ Accesos

    private static Control TituloGrupo(string grupo, Color color)
    {
        var titulo = Ui.Texto(grupo, "Subtitulo");
        titulo.AddThemeColorOverride("font_color", color);
        var linea = new HSeparator { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Modulate = new Color(1, 1, 1, 0.7f) };
        return Ui.Fila(12, titulo, linea);
    }

    /// <summary>Tarjeta clickeable con ícono, nombre y una línea de qué se hace ahí.</summary>
    private static Control Acceso(ItemMenu item, Color color)
    {
        var normal = Caja(Apariencia.FondoTarjeta, radio: 16, borde: Apariencia.Borde, sombra: true);
        var encima = Caja(Apariencia.FondoTarjeta.Lerp(color, Apariencia.Oscuro ? 0.10f : 0.06f), radio: 16, borde: color, anchoBorde: 2, sombra: true);
        var apretada = Caja(Apariencia.FondoTarjeta.Lerp(color, Apariencia.Oscuro ? 0.18f : 0.12f), radio: 16, borde: color, anchoBorde: 2);

        var tarjeta = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 84) };
        tarjeta.AddThemeStyleboxOverride("panel", normal);

        var margen = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margen.AddThemeConstantOverride("margin_left", 16);
        margen.AddThemeConstantOverride("margin_right", 14);
        margen.AddThemeConstantOverride("margin_top", 14);
        margen.AddThemeConstantOverride("margin_bottom", 14);

        var fila = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        fila.AddThemeConstantOverride("separation", 14);

        var insignia = new PanelContainer { CustomMinimumSize = new Vector2(46, 46), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        insignia.AddThemeStyleboxOverride("panel", Caja(new Color(color, Apariencia.Oscuro ? 0.20f : 0.13f), radio: 13));
        var centro = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centro.AddChild(Iconos.Vista(item.Id, 24, color));
        insignia.AddChild(centro);

        var textos = Ui.Columna(2);
        textos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        textos.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        textos.MouseFilter = MouseFilterEnum.Ignore;
        textos.AddChild(Ui.Texto(item.Titulo, "Subtitulo", true));
        if (item.Descripcion.Length > 0) textos.AddChild(Ui.Texto(item.Descripcion, "TextoSecundario", true));

        var flecha = Iconos.Vista("flecha", 18, new Color(Apariencia.TextoSuave, 0.8f));
        fila.AddChild(insignia);
        fila.AddChild(textos);
        fila.AddChild(flecha);
        margen.AddChild(fila);

        // Botón transparente encima de todo: recibe el clic, el paso del mouse y el foco del teclado.
        var boton = new Button { FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand };
        var vacia = new StyleBoxEmpty();
        foreach (var estado in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            boton.AddThemeStyleboxOverride(estado, vacia);
        var foco = Caja(Colors.Transparent, radio: 16, borde: Apariencia.Acento, anchoBorde: 2);
        foco.DrawCenter = false;
        boton.AddThemeStyleboxOverride("focus", foco);

        var id = item.Id;
        boton.MouseEntered += () => tarjeta.AddThemeStyleboxOverride("panel", encima);
        boton.MouseExited += () => tarjeta.AddThemeStyleboxOverride("panel", normal);
        boton.ButtonDown += () => tarjeta.AddThemeStyleboxOverride("panel", apretada);
        boton.ButtonUp += () => tarjeta.AddThemeStyleboxOverride("panel", boton.IsHovered() ? encima : normal);
        boton.Pressed += () => PantallaInicio.Actual?.Abrir(id);

        tarjeta.AddChild(margen);
        tarjeta.AddChild(boton);
        return tarjeta;
    }

    // ------------------------------------------------------------------ Disposición

    private void AlCambiarAncho(float ancho)
    {
        _ancho = ancho;
        var compacto = ancho < 900;
        // Lo que queda para la grilla: el ancho del área menos sus márgenes y la barra de desplazamiento.
        var util = ancho - (compacto ? 32 : 64) - 12;
        var columnas = Math.Clamp((int)((util + Separacion) / (AnchoTarjeta + Separacion)), 1, 4);
        foreach (var grilla in _grillas)
            if (IsInstanceValid(grilla)) grilla.Columns = columnas;

        if (_conejo is not null && IsInstanceValid(_conejo)) _conejo.Visible = util >= 620;
        if (_margenFranja is not null && IsInstanceValid(_margenFranja))
        {
            var (lado, arriba) = util < 520 ? (20, 20) : (34, 28);
            _margenFranja.AddThemeConstantOverride("margin_left", lado);
            _margenFranja.AddThemeConstantOverride("margin_right", lado);
            _margenFranja.AddThemeConstantOverride("margin_top", arriba);
            _margenFranja.AddThemeConstantOverride("margin_bottom", arriba);
        }
    }

    private static StyleBoxFlat Caja(Color fondo, int radio, Color? borde = null, int anchoBorde = 1, bool sombra = false)
    {
        var caja = new StyleBoxFlat { BgColor = fondo, CornerDetail = 10 };
        caja.SetCornerRadiusAll(radio);
        if (borde is { } b)
        {
            caja.BorderColor = b;
            caja.SetBorderWidthAll(anchoBorde);
        }
        if (sombra)
        {
            caja.ShadowColor = Apariencia.Oscuro ? new Color(0, 0, 0, 0.25f) : new Color(0.215686f, 0.207843f, 0.211765f, 0.06f);
            caja.ShadowSize = 10;
            caja.ShadowOffset = new Vector2(0, 3);
        }
        return caja;
    }
}

internal static class ExtensionesContenedor
{
    /// <summary>Agrega el hijo y devuelve el contenedor (para armar en una línea).</summary>
    public static T Con<T>(this T contenedor, Control hijo) where T : Container
    {
        contenedor.AddChild(hijo);
        return contenedor;
    }
}
