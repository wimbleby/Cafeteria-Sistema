using System.Threading.Tasks;
using Godot;

namespace BonBunCoffee.Nucleo;

public enum TipoAviso
{
    Informacion,
    Exito,
    Error,
}

/// <summary>Rutas de las pantallas, en un solo lugar.</summary>
public static class Rutas
{
    public const string Login = "res://escenas/pantallas/PantallaLogin.tscn";
    public const string Registro = "res://escenas/pantallas/PantallaRegistro.tscn";
    public const string CambioPassword = "res://escenas/pantallas/PantallaCambioPassword.tscn";
    public const string Inicio = "res://escenas/pantallas/PantallaInicio.tscn";
}

/// <summary>Pantallas que saben qué hacer con el botón "atrás" del celular.</summary>
public interface IManejaAtras
{
    /// <summary>true si la pantalla se ocupó (volvió a algo anterior); false para preguntar si salir.</summary>
    bool Atras();
}

/// <summary>
/// Cambia de pantalla con una transición corta y muestra avisos.
/// La escena Principal se registra acá al arrancar.
/// </summary>
public partial class Navegacion : Node
{
    public static Navegacion Instancia { get; private set; } = null!;

    private Principal? _principal;
    private Control? _actual;
    private bool _cambiando;
    private string? _pendiente;

    public override void _EnterTree() => Instancia = this;

    public void Registrar(Principal principal) => _principal = principal;

    /// <summary>Capa donde se dibujan los diálogos modales.</summary>
    public Control RaizModal => _principal!.RaizModal;

    public async void IrA(string rutaEscena)
    {
        if (_principal is null) return;
        if (_cambiando)
        {
            // Si llega otro pedido durante una transición, se atiende al terminar.
            _pendiente = rutaEscena;
            return;
        }
        _cambiando = true;
        try
        {
            var escena = GD.Load<PackedScene>(rutaEscena);
            var nueva = escena.Instantiate<Control>();
            var anterior = _actual;
            if (anterior is not null)
            {
                await Animaciones.DesvanecerAsync(anterior, 0.14f);
                anterior.QueueFree();
            }
            nueva.Modulate = new Color(1, 1, 1, 0);
            _principal.Contenedor.AddChild(nueva);
            _actual = nueva;
            await Animaciones.AparecerAsync(nueva, 0.22f);
        }
        finally
        {
            _cambiando = false;
        }
        if (_pendiente is { } siguiente)
        {
            _pendiente = null;
            IrA(siguiente);
        }
    }

    private bool _preguntandoSalir;

    /// <summary>
    /// Botón (o gesto) "atrás" de Android: cierra la ventana de arriba, después vuelve a la
    /// pantalla anterior y, si ya no hay a dónde volver, pregunta antes de cerrar la app.
    /// </summary>
    public async void Atras()
    {
        if (_principal is null || _cambiando) return;
        var raiz = _principal.RaizModal;
        if (raiz.GetChildCount() > 0 && raiz.GetChild(raiz.GetChildCount() - 1) is Componentes.Modal modal)
        {
            if (modal.Cerrable) modal.Cerrar();
            return;
        }
        if (_actual is IManejaAtras pantalla && pantalla.Atras()) return;
        if (_preguntandoSalir) return;
        _preguntandoSalir = true;
        try
        {
            if (await Componentes.Modal.ConfirmarAsync("Salir de Bon&Bun", "¿Querés cerrar la aplicación?", "Salir"))
                GetTree().Quit();
        }
        finally
        {
            _preguntandoSalir = false;
        }
    }

    public void MostrarAviso(string texto, TipoAviso tipo = TipoAviso.Informacion) =>
        _principal?.MostrarAviso(texto, tipo);
}

/// <summary>Animaciones de interfaz. Respetan "Reducir animaciones".</summary>
public static class Animaciones
{
    public static float Duracion(float segundos) =>
        Configuracion.Instancia.ReducirAnimaciones ? 0.01f : segundos;

    public static async Task AparecerAsync(CanvasItem nodo, float segundos)
    {
        if (!GodotObject.IsInstanceValid(nodo)) return;
        var tween = nodo.CreateTween();
        tween.TweenProperty(nodo, "modulate:a", 1.0f, Duracion(segundos))
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        await nodo.ToSignal(tween, Tween.SignalName.Finished);
    }

    public static async Task DesvanecerAsync(CanvasItem nodo, float segundos)
    {
        if (!GodotObject.IsInstanceValid(nodo)) return;
        var tween = nodo.CreateTween();
        tween.TweenProperty(nodo, "modulate:a", 0.0f, Duracion(segundos));
        await nodo.ToSignal(tween, Tween.SignalName.Finished);
    }

    /// <summary>Sacudida horizontal breve: el formulario "dice que no".</summary>
    public static void Sacudir(Control nodo)
    {
        if (Configuracion.Instancia.ReducirAnimaciones || !GodotObject.IsInstanceValid(nodo)) return;
        var origen = nodo.Position;
        var tween = nodo.CreateTween();
        foreach (var dx in new[] { -10f, 9f, -6f, 4f, 0f })
            tween.TweenProperty(nodo, "position:x", origen.X + dx, 0.05f);
    }

    /// <summary>Entrada de un diálogo: crece desde 96 % con un leve rebote.</summary>
    public static void EntradaModal(Control tarjeta)
    {
        tarjeta.PivotOffset = tarjeta.Size / 2;
        tarjeta.Scale = new Vector2(0.96f, 0.96f);
        var tween = tarjeta.CreateTween();
        tween.TweenProperty(tarjeta, "scale", Vector2.One, Duracion(0.2f))
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }
}
