using System.Collections.Generic;
using BonBunCoffee.Componentes;
using Godot;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// Escena raíz: contiene la pantalla actual, la capa de diálogos y la de
/// avisos. Decide a dónde ir cuando la sesión empieza o termina.
/// </summary>
public partial class Principal : Control
{
    public Control Contenedor { get; private set; } = null!;
    public Control RaizModal { get; private set; } = null!;
    private VBoxContainer _avisos = null!;
    private MarginContainer _margenAvisos = null!;
    private System.Action? _pintarFondo;
    private static readonly bool EsMovil = OS.HasFeature("mobile");

    // Arrastre con el dedo para desplazar (ver _Input).
    private const float UmbralArrastre = 10f;
    private int _dedo = -1;
    private Vector2 _inicioToque;
    private bool _arrastrando;
    private ScrollContainer? _desplazable;

    // Márgenes del celular: barra de estado, barra de navegación, recortes de cámara y teclado.
    private Vector4 _margenes = new(-1, -1, -1, -1);

    public override void _Ready()
    {
        Contenedor = GetNode<Control>("%Contenedor");
        RaizModal = GetNode<Control>("%RaizModal");
        _avisos = GetNode<VBoxContainer>("%Avisos");
        _margenAvisos = GetNode<MarginContainer>("CapaAvisos/MargenAvisos");
        var fondo = GetNode<ColorRect>("Fondo");
        _pintarFondo = () => fondo.Color = Apariencia.FondoPagina;
        _pintarFondo();
        Apariencia.Cambio += _pintarFondo;

        // La interfaz se adapta al tamaño real de la ventana (no se estira una
        // pantalla de escritorio dentro de un celular): ver AplicarEscala.
        GetWindow().SizeChanged += AplicarEscala;
        Configuracion.Instancia.EscalaCambiada += AplicarEscala;
        AplicarEscala();

        Navegacion.Instancia.Registrar(this);
        Sesion.Instancia.SesionTerminada += AlTerminarSesion;
        Navegacion.Instancia.IrA(Rutas.Login);
    }

    /// <summary>Botón o gesto "atrás" de Android (la app ya no se cierra sola: ver project.godot).</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest) Navegacion.Instancia?.Atras();
    }

    public override void _ExitTree()
    {
        Sesion.Instancia.SesionTerminada -= AlTerminarSesion;
        Configuracion.Instancia.EscalaCambiada -= AplicarEscala;
        if (_pintarFondo is not null) Apariencia.Cambio -= _pintarFondo;
    }

    /// <summary>
    /// El área lógica es "tamaño de la ventana / factor de escala": en una
    /// computadora queda igual a la ventana y en un celular queda angosta, y
    /// las pantallas pasan solas a su diseño compacto.
    /// </summary>
    private void AplicarEscala()
    {
        var ventana = GetWindow();
        var factor = Configuracion.Instancia.FactorEscala();
        var tamano = ventana.Size;
        if (tamano.X <= 0 || tamano.Y <= 0) return;
        ventana.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        ventana.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        ventana.ContentScaleSize = new Vector2I(Mathf.Max(1, Mathf.RoundToInt(tamano.X / factor)), Mathf.Max(1, Mathf.RoundToInt(tamano.Y / factor)));
        // Los avisos nunca más anchos que la pantalla.
        _margenAvisos.OffsetLeft = -Mathf.Min(440, ventana.ContentScaleSize.X);
        _margenes = new Vector4(-1, -1, -1, -1);
    }

    // =================================================================
    // Celulares: zona segura y teclado
    // =================================================================

    public override void _Process(double delta)
    {
        if (!EsMovil) return;
        var ventana = GetWindow();
        var tamano = ventana.Size;
        if (tamano.X <= 0 || ventana.ContentScaleSize.X <= 0) return;
        var f = (float)tamano.X / ventana.ContentScaleSize.X;
        // Android 15 dibuja la app detrás de la barra de estado y la de navegación: se respeta la zona segura.
        var segura = DisplayServer.GetDisplaySafeArea();
        float izq = 0, arriba = 0, der = 0, abajo = 0;
        if (segura.Size.X > 0 && segura.Size.Y > 0)
        {
            izq = Mathf.Max(0, segura.Position.X);
            arriba = Mathf.Max(0, segura.Position.Y);
            der = Mathf.Max(0, tamano.X - segura.End.X);
            abajo = Mathf.Max(0, tamano.Y - segura.End.Y);
        }
        // Con el teclado abierto, el contenido se achica para que lo que escribís quede a la vista.
        var teclado = DisplayServer.VirtualKeyboardGetHeight();
        abajo = Mathf.Max(abajo, teclado);
        var nuevos = new Vector4(izq / f, arriba / f, der / f, abajo / f);
        if ((nuevos - _margenes).Length() < 0.5f) return;
        var subioTeclado = nuevos.W > _margenes.W + 1;
        _margenes = nuevos;
        foreach (var control in new[] { Contenedor, RaizModal })
        {
            control.OffsetLeft = nuevos.X;
            control.OffsetTop = nuevos.Y;
            control.OffsetRight = -nuevos.Z;
            control.OffsetBottom = -nuevos.W;
        }
        _margenAvisos.AddThemeConstantOverride("margin_bottom", 20 + (int)nuevos.W);
        _margenAvisos.AddThemeConstantOverride("margin_right", 20 + (int)nuevos.Z);
        if (subioTeclado) Callable.From(MostrarFoco).CallDeferred();
    }

    /// <summary>Desplaza la lista que contiene el campo con foco para que se vea sobre el teclado.</summary>
    private void MostrarFoco()
    {
        if (GetViewport().GuiGetFocusOwner() is not { } foco) return;
        for (Node? n = foco.GetParent(); n is not null; n = n.GetParent())
        {
            if (n is ScrollContainer sc)
            {
                sc.EnsureControlVisible(foco);
                return;
            }
        }
    }

    /// <summary>
    /// En pantallas táctiles, arrastrar el dedo desplaza la lista que está debajo aunque
    /// el arrastre empiece sobre un botón o un campo (Godot solo lo hace si se toca el fondo).
    /// </summary>
    public override void _Input(InputEvent evento)
    {
        if (!EsMovil) return;
        switch (evento)
        {
            case InputEventScreenTouch toque when toque.Pressed && _dedo < 0:
                _dedo = toque.Index;
                _inicioToque = toque.Position;
                _arrastrando = false;
                _desplazable = null;
                break;
            case InputEventScreenTouch toque when !toque.Pressed && toque.Index == _dedo:
                if (_arrastrando) GetViewport().SetInputAsHandled();
                _dedo = -1;
                _arrastrando = false;
                _desplazable = null;
                break;
            case InputEventScreenDrag arrastre when arrastre.Index == _dedo:
                if (!_arrastrando)
                {
                    if ((arrastre.Position - _inicioToque).Length() < UmbralArrastre) return;
                    _desplazable = BuscarDesplazable(arrastre.Position, arrastre.Position - _inicioToque);
                    if (_desplazable is null) return;
                    _arrastrando = true;
                    CancelarToque();
                }
                if (GodotObject.IsInstanceValid(_desplazable))
                {
                    if (_desplazable!.VerticalScrollMode != ScrollContainer.ScrollMode.Disabled)
                        _desplazable.ScrollVertical -= Mathf.RoundToInt(arrastre.Relative.Y);
                    if (_desplazable.HorizontalScrollMode != ScrollContainer.ScrollMode.Disabled)
                        _desplazable.ScrollHorizontal -= Mathf.RoundToInt(arrastre.Relative.X);
                }
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouse raton when _arrastrando && raton.Device == -1:
                // Los eventos de mouse que Godot simula a partir del dedo no llegan a los botones durante el arrastre.
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    /// <summary>Suelta el botón o campo que se tocó al empezar, sin activarlo (fue un arrastre, no un toque).</summary>
    private void CancelarToque()
    {
        var lejos = new Vector2(-10000, -10000);
        GetViewport().PushInput(new InputEventMouseMotion { Position = lejos, GlobalPosition = lejos, ButtonMask = MouseButtonMask.Left });
        GetViewport().PushInput(new InputEventMouseButton { Position = lejos, GlobalPosition = lejos, ButtonIndex = MouseButton.Left, Pressed = false });
    }

    /// <summary>La lista desplazable más interna bajo el dedo que se pueda mover en esa dirección.</summary>
    private ScrollContainer? BuscarDesplazable(Vector2 punto, Vector2 direccion)
    {
        // Si hay una ventana abierta (diálogo o menú), solo se desplaza lo de esa ventana.
        Node raiz = RaizModal.GetChildCount() > 0 ? RaizModal.GetChild(RaizModal.GetChildCount() - 1) : Contenedor;
        var candidatos = new List<(ScrollContainer Sc, int Profundidad)>();
        void Recorrer(Node nodo, int profundidad)
        {
            if (nodo is CanvasItem { Visible: false }) return;
            if (nodo is ScrollContainer sc && sc.IsVisibleInTree() && sc.GetGlobalRect().HasPoint(punto)) candidatos.Add((sc, profundidad));
            foreach (var hijo in nodo.GetChildren()) Recorrer(hijo, profundidad + 1);
        }
        Recorrer(raiz, 0);
        candidatos.Sort((a, b) => b.Profundidad.CompareTo(a.Profundidad));
        var vertical = Mathf.Abs(direccion.Y) >= Mathf.Abs(direccion.X);
        foreach (var (sc, _) in candidatos)
        {
            var barra = vertical ? (Range)sc.GetVScrollBar() : sc.GetHScrollBar();
            var modo = vertical ? sc.VerticalScrollMode : sc.HorizontalScrollMode;
            if (modo != ScrollContainer.ScrollMode.Disabled && barra.MaxValue - barra.Page > 1) return sc;
        }
        return null;
    }

    private void AlTerminarSesion(string? motivo)
    {
        foreach (var hijo in RaizModal.GetChildren())
            hijo.QueueFree();
        Navegacion.Instancia.IrA(Rutas.Login);
        Navegacion.Instancia.MostrarAviso(motivo ?? "Cerraste sesión.", motivo is null ? TipoAviso.Informacion : TipoAviso.Error);
    }

    public void MostrarAviso(string texto, TipoAviso tipo)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Notificacion", Modulate = new Color(1, 1, 1, 0) };
        panel.CustomMinimumSize = new Vector2(0, 0);
        var fila = new HBoxContainer();
        fila.AddThemeConstantOverride("separation", 12);
        var marca = new ColorRect
        {
            CustomMinimumSize = new Vector2(6, 22),
            Color = tipo switch
            {
                TipoAviso.Exito => new Color("#7FC9A2"),
                TipoAviso.Error => new Color("#F08F7E"),
                _ => new Color("#C075A2"),
            },
            SizeFlagsVertical = SizeFlags.Fill,
        };
        var etiqueta = new Label
        {
            Text = texto,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(Mathf.Min(260, GetWindow().ContentScaleSize.X - 80), 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        etiqueta.AddThemeColorOverride("font_color", Colors.White);
        fila.AddChild(marca);
        fila.AddChild(etiqueta);
        panel.AddChild(fila);
        _avisos.AddChild(panel);

        var tween = panel.CreateTween();
        tween.TweenProperty(panel, "modulate:a", 1.0f, Animaciones.Duracion(0.18f));
        tween.TweenInterval(tipo == TipoAviso.Error ? 6.0 : 4.0);
        tween.TweenProperty(panel, "modulate:a", 0.0f, Animaciones.Duracion(0.25f));
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }
}
