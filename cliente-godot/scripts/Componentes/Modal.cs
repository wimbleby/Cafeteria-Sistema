using System;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Diálogo modal propio (en lugar de las ventanas del sistema): fondo
/// oscurecido, tarjeta centrada, título, contenido, mensaje de error y
/// botones. Esc cierra si el diálogo es "cerrable".
/// </summary>
public partial class Modal : Control
{
    private PanelContainer _tarjeta = null!;
    private ScrollContainer _desplazable = null!;
    private VBoxContainer _columna = null!;
    private HBoxContainer _botones = null!;
    private Label _error = null!;
    private PanelContainer _avisoError = null!;
    private TaskCompletionSource<bool>? _confirmacion;

    public bool Cerrable { get; set; } = true;
    public event Action? AlCerrar;

    public Label ErrorGeneral => _error;
    public Control ContenedorError => _avisoError;

    public static Modal Abrir(string titulo, Control contenido, float ancho = 520)
    {
        var modal = new Modal();
        modal.Construir(titulo, contenido, ancho);
        Navegacion.Instancia.RaizModal.AddChild(modal);
        return modal;
    }

    /// <summary>Pregunta de confirmación. Devuelve true si se eligió la acción.</summary>
    public static Task<bool> ConfirmarAsync(string titulo, string mensaje, string accion, bool peligrosa = false)
    {
        var modal = Abrir(titulo, Ui.Texto(mensaje, "", ajustar: true), 460);
        modal._confirmacion = new TaskCompletionSource<bool>();
        modal.AgregarBoton("Cancelar", () => modal.Cerrar(), "BotonSecundario");
        modal.AgregarBoton(accion, () =>
        {
            modal._confirmacion.TrySetResult(true);
            modal.Cerrar();
        }, peligrosa ? "BotonPeligro" : "");
        return modal._confirmacion.Task;
    }

    /// <summary>Cierra todos los diálogos abiertos (por ejemplo, al ir a otra sección).</summary>
    public static void CerrarTodos()
    {
        foreach (var m in Navegacion.Instancia.RaizModal.GetChildren().OfType<Modal>().ToList())
            if (!m.IsQueuedForDeletion()) m.Cerrar();
    }

    /// <summary>Pide un texto (por ejemplo un motivo). Devuelve null si se canceló.</summary>
    public static Task<string?> PedirTextoAsync(string titulo, string mensaje, string etiqueta, string accion,
        bool obligatorio = true, bool peligrosa = false, string placeholder = "")
    {
        var (cCampo, campo, error) = Ui.Campo(etiqueta, placeholder);
        campo.MaxLength = 200;
        var modal = Abrir(titulo, Ui.Columna(12, Ui.Texto(mensaje, "", ajustar: true), cCampo), 480);
        var resultado = new TaskCompletionSource<string?>();
        modal.AlCerrar += () => resultado.TrySetResult(null);
        void Aceptar()
        {
            var texto = campo.Text.Trim();
            if (obligatorio && texto.Length == 0)
            {
                error.Text = "Completá este dato.";
                error.Visible = true;
                campo.GrabFocus();
                return;
            }
            resultado.TrySetResult(texto);
            modal.Cerrar();
        }
        campo.TextSubmitted += _ => Aceptar();
        modal.AgregarBoton("Volver", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(accion, Aceptar, peligrosa ? "BotonPeligro" : "");
        return resultado.Task;
    }

    private void Construir(string titulo, Control contenido, float ancho)
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        var fondo = new ColorRect { Color = new Color(0.215686f, 0.207843f, 0.211765f, 0.55f) };
        fondo.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(fondo);

        var margen = new MarginContainer();
        margen.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var lado in new[] { "left", "right", "top", "bottom" })
            margen.AddThemeConstantOverride("margin_" + lado, 16);
        AddChild(margen);

        var centro = new CenterContainer();
        margen.AddChild(centro);

        _tarjeta = new PanelContainer { ThemeTypeVariation = "Tarjeta" };
        centro.AddChild(_tarjeta);

        var desplazable = _desplazable = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Mathf.Min(ancho, GetViewportAnchoSeguro() - 32 - 56), 0),
        };
        _tarjeta.AddChild(desplazable);

        var columna = _columna = Ui.Columna(16);
        columna.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        desplazable.AddChild(columna);

        columna.AddChild(Ui.Texto(titulo, "Titulo", ajustar: true));
        contenido.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columna.AddChild(contenido);

        _avisoError = new PanelContainer { ThemeTypeVariation = "AvisoError", Visible = false };
        _error = Ui.Texto("", "TextoError", ajustar: true);
        _avisoError.AddChild(_error);
        columna.AddChild(_avisoError);

        _botones = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        _botones.AddThemeConstantOverride("separation", 12);
        columna.AddChild(_botones);

        // La tarjeta toma la altura del contenido, hasta el alto de la pantalla;
        // si no entra, el contenido se desplaza.
        Resized += AjustarAltura;
        columna.Resized += AjustarAltura;
        columna.MinimumSizeChanged += AjustarAltura;
    }

    public override void _Ready()
    {
        AjustarAltura();
        Animaciones.EntradaModal(_tarjeta);
        // Foco en el primer campo editable, si hay.
        var primero = BuscarPrimero<LineEdit>(_tarjeta);
        if (primero is not null) primero.CallDeferred(Control.MethodName.GrabFocus);
        else if (_botones.GetChildCount() > 0) _botones.GetChild<Button>(_botones.GetChildCount() - 1).CallDeferred(Control.MethodName.GrabFocus);
    }

    public Button AgregarBoton(string texto, Action alPresionar, string variacion = "")
    {
        var boton = Ui.Boton(texto, alPresionar, variacion);
        _botones.AddChild(boton);
        return boton;
    }

    public void MostrarError(string mensaje)
    {
        _error.Text = mensaje;
        _avisoError.Visible = true;
    }

    public void OcultarError() => _avisoError.Visible = false;

    public void Cerrar()
    {
        _confirmacion?.TrySetResult(false);
        AlCerrar?.Invoke();
        QueueFree();
    }

    public override void _UnhandledInput(InputEvent evento)
    {
        if (Cerrable && evento.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            Cerrar();
        }
    }

    private void AjustarAltura()
    {
        var alto = GetViewportRect().Size.Y - 32 - 48;
        if (_columna.Size.X <= 0) return;
        var deseado = Mathf.Min(_columna.GetCombinedMinimumSize().Y, alto);
        if (!Mathf.IsEqualApprox(_desplazable.CustomMinimumSize.Y, deseado))
            _desplazable.CustomMinimumSize = new Vector2(_desplazable.CustomMinimumSize.X, deseado);
    }

    private float GetViewportAnchoSeguro()
    {
        var vp = Navegacion.Instancia.GetViewport();
        return vp?.GetVisibleRect().Size.X ?? 1280;
    }

    private static T? BuscarPrimero<T>(Node raiz) where T : Control
    {
        foreach (var hijo in raiz.GetChildren())
        {
            if (hijo is T t && t.Visible && t.IsVisibleInTree()) return t;
            var interno = BuscarPrimero<T>(hijo);
            if (interno is not null) return interno;
        }
        return null;
    }
}
