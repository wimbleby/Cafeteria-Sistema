using System.Collections.Generic;
using System.Linq;
using BonBunCoffee.Componentes;
using BonBunCoffee.Nucleo;
using BonBunCoffee.Secciones;
using Godot;

namespace BonBunCoffee.Pantallas;

/// <summary>
/// Contenedor principal después de iniciar sesión: menú lateral según los
/// permisos del usuario y el área donde se cargan las secciones.
/// En pantallas angostas (celular) el menú se abre como panel deslizable.
/// </summary>
public partial class PantallaInicio : Control, IManejaAtras
{
    private const float AnchoCompacto = 900;

    /// <summary>Instancia visible, para que las secciones puedan pedir navegar a otra.</summary>
    public static PantallaInicio? Actual { get; private set; }

    private PanelContainer _lateral = null!;
    private PanelContainer _barraSuperior = null!;
    private MarginContainer _contenido = null!;
    private VBoxContainer _menu = null!;
    private Label _tituloMovil = null!;
    private Control? _cajonMovil;
    private readonly Dictionary<string, Button> _botones = new();
    private string _seccionActual = "inicio";

    public override void _Ready()
    {
        Actual = this;
        _lateral = GetNode<PanelContainer>("%Lateral");
        _barraSuperior = GetNode<PanelContainer>("%BarraSuperior");
        // Modo oscuro a la vista: en la barra de arriba (celulares) y en el menú lateral (computadoras).
        _barraSuperior.GetNode<HBoxContainer>("FilaBarra").AddChild(new InterruptorTema());
        var columnaLateral = _lateral.GetNode<VBoxContainer>("ColumnaLateral");
        var filaTema = InterruptorTema.FilaArriba("TextoSobreCarbon");
        filaTema.Alignment = BoxContainer.AlignmentMode.Begin;
        ((Label)filaTema.GetChild(0)).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columnaLateral.AddChild(filaTema);
        columnaLateral.MoveChild(filaTema, columnaLateral.GetNode("SeparadorUsuario").GetIndex());
        _contenido = GetNode<MarginContainer>("%Contenido");
        _menu = GetNode<VBoxContainer>("%Menu");
        _tituloMovil = GetNode<Label>("%TituloMovil");

        var cerrarSesion = GetNode<Button>("%CerrarSesion");
        cerrarSesion.Icon = Iconos.Para("salir", 40);
        ConIcono(cerrarSesion);
        cerrarSesion.Pressed += CerrarSesion;
        var salir = GetNode<Button>("%Salir");
        salir.Icon = Iconos.Para("apagar", 40);
        ConIcono(salir);
        salir.Visible = Configuracion.EsEscritorio;
        salir.Pressed += SalirDeLaApp;
        GetNode<Button>("%BotonMenuMovil").Pressed += AbrirCajonMovil;

        Sesion.Instancia.PerfilActualizado += AlActualizarPerfil;
        AlActualizarPerfil();
        Ui.AjustarAlAncho(this, AjustarDisposicion);
        Abrir("inicio");
    }

    public override void _ExitTree()
    {
        Sesion.Instancia.PerfilActualizado -= AlActualizarPerfil;
        if (Actual == this) Actual = null;
        _cajonMovil?.QueueFree();
    }

    private void AlActualizarPerfil()
    {
        var perfil = Sesion.Instancia.Perfil;
        if (perfil is null) return;
        GetNode<Label>("%NombreUsuario").Text = perfil.NombreCompleto;
        var roles = string.Join(", ", perfil.Roles.Select(r => r.Nombre));
        var sucursal = perfil.Sucursales.FirstOrDefault(s => s.EsPrincipal)?.Nombre;
        GetNode<Label>("%DetalleUsuario").Text = sucursal is null ? roles : $"{roles}\n{sucursal}";
        ConstruirMenu(_menu, cerrarCajon: false);
    }

    /// <summary>Arma el menú agrupado por espacio de trabajo, solo con lo que el usuario puede usar.</summary>
    private void ConstruirMenu(VBoxContainer destino, bool cerrarCajon)
    {
        Ui.Limpiar(destino);
        if (!cerrarCajon) _botones.Clear();
        var grupoBotones = new ButtonGroup();
        foreach (var grupo in MenuPrincipal.VisiblesPara(Sesion.Instancia))
        {
            var titulo = Ui.Texto(grupo.Key, "GrupoMenu");
            titulo.CustomMinimumSize = new Vector2(0, 30);
            titulo.VerticalAlignment = VerticalAlignment.Bottom;
            destino.AddChild(titulo);
            foreach (var item in grupo)
            {
                var boton = new Button
                {
                    Text = item.Titulo,
                    ThemeTypeVariation = "BotonMenu",
                    ToggleMode = true,
                    ButtonGroup = grupoBotones,
                    Alignment = HorizontalAlignment.Left,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    ButtonPressed = item.Id == _seccionActual,
                    TooltipText = item.Pendiente ? $"Se construye en la etapa {item.Etapa} del plan." : item.Descripcion,
                    Icon = Iconos.Para(item.Id, 40),
                };
                ConIcono(boton);
                var id = item.Id;
                boton.Pressed += () =>
                {
                    Abrir(id);
                    if (cerrarCajon) CerrarCajonMovil();
                };
                if (!cerrarCajon) _botones[id] = boton;

                if (item.Pendiente)
                {
                    var fila = Ui.Fila(6, boton, Ui.Insignia($"Etapa {item.Etapa}"));
                    destino.AddChild(fila);
                }
                else
                {
                    destino.AddChild(boton);
                }
            }
        }
    }

    /// <summary>Ícono de 20 px a la izquierda del texto, un poco más tenue que el texto salvo al pasar o elegir.</summary>
    private static void ConIcono(Button boton)
    {
        boton.AddThemeConstantOverride("icon_max_width", 20);
        boton.AddThemeConstantOverride("h_separation", 12);
        boton.AddThemeColorOverride("icon_normal_color", new Color(0.894118f, 0.850980f, 0.886275f, 0.75f));
        foreach (var estado in new[] { "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color" })
            boton.AddThemeColorOverride(estado, Colors.White);
    }

    /// <summary>Abre una sección del menú por su id (también la usan las secciones).</summary>
    public void Abrir(string id)
    {
        var item = MenuPrincipal.Buscar(id);
        if (item is null || !item.VisiblePara(Sesion.Instancia)) return;
        _seccionActual = id;
        foreach (var (idBoton, boton) in _botones) boton.SetPressedNoSignal(idBoton == id);
        _tituloMovil.Text = item.Titulo;

        Ui.Limpiar(_contenido);
        var escena = GD.Load<PackedScene>(item.Escena ?? MenuPrincipal.SeccionPendiente);
        var seccion = escena.Instantiate<Control>();
        if (seccion is SeccionPendiente pendiente) pendiente.Configurar(item);
        seccion.Modulate = new Color(1, 1, 1, 0);
        _contenido.AddChild(seccion);
        _ = Animaciones.AparecerAsync(seccion, 0.18f);
    }

    private float _ancho = 1280;

    private void AjustarDisposicion(float ancho)
    {
        _ancho = ancho;
        var compacto = ancho < AnchoCompacto;
        _lateral.Visible = !compacto;
        _barraSuperior.Visible = compacto;
        var margen = compacto ? 16 : 32;
        foreach (var lado in new[] { "left", "top", "right", "bottom" })
            _contenido.AddThemeConstantOverride("margin_" + lado, margen);
        if (!compacto) CerrarCajonMovil();
    }

    private void AbrirCajonMovil()
    {
        if (_cajonMovil is not null) return;
        var cajon = new Control { MouseFilter = MouseFilterEnum.Stop };
        cajon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var fondo = new ColorRect { Color = new Color(0.215686f, 0.207843f, 0.211765f, 0.55f) };
        fondo.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        fondo.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } || e is InputEventScreenTouch { Pressed: true }) CerrarCajonMovil();
        };
        cajon.AddChild(fondo);

        var panel = new PanelContainer { ThemeTypeVariation = "PanelCarbon" };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        panel.CustomMinimumSize = new Vector2(Mathf.Min(300, _ancho * 0.85f), 0);
        var columna = Ui.Columna(12);
        var desplazable = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        var menu = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        menu.AddThemeConstantOverride("separation", 2);
        desplazable.AddChild(menu);
        columna.AddChild(Ui.Texto("Bon&Bun", "TituloSobreCarbon"));
        columna.AddChild(desplazable);
        var cerrar = Ui.Boton("Cerrar sesión", CerrarSesion, "BotonMenu");
        cerrar.Alignment = HorizontalAlignment.Left;
        cerrar.Icon = Iconos.Para("salir", 40);
        ConIcono(cerrar);
        columna.AddChild(cerrar);
        panel.AddChild(columna);
        cajon.AddChild(panel);
        ConstruirMenu(menu, cerrarCajon: true);

        Navegacion.Instancia.RaizModal.AddChild(cajon);
        _cajonMovil = cajon;
        panel.Position = new Vector2(-panel.CustomMinimumSize.X, 0);
        panel.CreateTween().TweenProperty(panel, "position:x", 0f, Animaciones.Duracion(0.2f))
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    /// <summary>
    /// Botón "atrás" del celular: cierra el menú si está abierto; si no, vuelve a la sección de inicio.
    /// Ya en el inicio devuelve false y se pregunta si salir de la app.
    /// </summary>
    public bool Atras()
    {
        if (_cajonMovil is not null)
        {
            CerrarCajonMovil();
            return true;
        }
        if (_seccionActual != "inicio")
        {
            Abrir("inicio");
            return true;
        }
        return false;
    }

    private void CerrarCajonMovil()
    {
        _cajonMovil?.QueueFree();
        _cajonMovil = null;
    }

    /// <summary>A pantalla completa no hay botón de cerrar ventana: este es el equivalente.</summary>
    private async void SalirDeLaApp()
    {
        var confirmar = await Modal.ConfirmarAsync("Salir de Bon&Bun",
            "Se cierra la sesión y la aplicación.", "Salir");
        if (!confirmar) return;
        await Sesion.Instancia.CerrarAsync();
        GetTree().Quit();
    }

    private async void CerrarSesion()
    {
        var confirmar = await Modal.ConfirmarAsync("Cerrar sesión", "¿Querés cerrar tu sesión en este dispositivo?", "Cerrar sesión");
        if (confirmar)
        {
            CerrarCajonMovil();
            await Sesion.Instancia.CerrarAsync();
        }
    }
}
