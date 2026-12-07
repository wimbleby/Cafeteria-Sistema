using BonBunCoffee.Componentes;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Pantallas;

/// <summary>
/// Cambio de contraseña. Es obligatorio cuando la cuenta tiene una
/// contraseña temporal (alta de empleado o restablecimiento): en ese caso
/// la única salida es cerrar sesión.
/// </summary>
public partial class PantallaCambioPassword : Control, IManejaAtras
{
    private LineEdit _actual = null!, _nueva = null!, _repetir = null!;
    private Button _guardar = null!;
    private PanelContainer _tarjeta = null!;
    private Formulario _formulario = null!;
    private RequisitosPassword _requisitos = null!;
    private bool _obligatorio;

    public override void _Ready()
    {
        var formulario = GetNode<PanelContainer>("%Tarjeta").GetChild<Container>(0);
        formulario.AddChild(InterruptorTema.FilaArriba());
        formulario.MoveChild(formulario.GetChild(-1), 0);
        _actual = GetNode<LineEdit>("%Actual");
        _nueva = GetNode<LineEdit>("%Nueva");
        _repetir = GetNode<LineEdit>("%Repetir");
        _guardar = GetNode<Button>("%Guardar");
        _tarjeta = GetNode<PanelContainer>("%Tarjeta");
        _obligatorio = Sesion.Instancia.Perfil?.DebeCambiarPassword == true;

        GetNode<Label>("%Titulo").Text = _obligatorio ? "Elegí tu contraseña" : "Cambiar contraseña";
        GetNode<Label>("%Bajada").Text = _obligatorio
            ? "Entraste con una contraseña temporal. Elegí una nueva que solo vos conozcas para empezar a usar el sistema."
            : "Al cambiarla se cierran tus sesiones en otros dispositivos.";
        GetNode<Label>("%EtiquetaActual").Text = _obligatorio ? "Contraseña temporal" : "Contraseña actual";

        var secundario = GetNode<Button>("%Secundario");
        secundario.Text = _obligatorio ? "Cerrar sesión" : "Volver";
        secundario.Pressed += async () =>
        {
            if (_obligatorio) await Sesion.Instancia.CerrarAsync();
            else Navegacion.Instancia.IrA(Rutas.Inicio);
        };

        _formulario = new Formulario(GetNode<Label>("%TextoError"), GetNode<Control>("%AvisoError"))
            .Agregar("passwordActual", _actual, GetNode<Label>("%ErrorActual"))
            .Agregar("passwordNueva", _nueva, GetNode<Label>("%ErrorNueva"))
            .Agregar("repetir", _repetir, GetNode<Label>("%ErrorRepetir"));
        _requisitos = new RequisitosPassword(GetNode<VBoxContainer>("%Requisitos"));
        _nueva.TextChanged += _requisitos.Actualizar;
        _actual.TextSubmitted += _ => _nueva.GrabFocus();
        _nueva.TextSubmitted += _ => _repetir.GrabFocus();
        _repetir.TextSubmitted += _ => Guardar();
        _guardar.Pressed += Guardar;

        Ui.AjustarAlAncho(this, ancho => _tarjeta.CustomMinimumSize = new Vector2(Mathf.Clamp(ancho - 44, 260, 460), 0));
        if (Configuracion.EsEscritorio) _actual.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>Botón "atrás" del celular: vuelve al inicio (si el cambio no es obligatorio).</summary>
    public bool Atras()
    {
        if (_obligatorio) return false;
        Navegacion.Instancia.IrA(Rutas.Inicio);
        return true;
    }

    private async void Guardar()
    {
        _formulario.Limpiar();
        if (_actual.Text.Length == 0)
        {
            _formulario.MarcarCampo("passwordActual", "Ingresá tu contraseña " + (_obligatorio ? "temporal." : "actual."));
            Animaciones.Sacudir(_tarjeta);
            return;
        }
        if (_nueva.Text != _repetir.Text)
        {
            _formulario.MarcarCampo("repetir", "Las contraseñas no coinciden.");
            Animaciones.Sacudir(_tarjeta);
            return;
        }

        _guardar.Disabled = true;
        _guardar.Text = "Guardando…";
        var resultado = await Sesion.Instancia.CambiarPasswordAsync(_actual.Text, _nueva.Text);
        if (!IsInsideTree()) return;
        _guardar.Disabled = false;
        _guardar.Text = "Guardar contraseña";

        if (!resultado.Exito)
        {
            _formulario.Mostrar(resultado.Error!)?.GrabFocus();
            Animaciones.Sacudir(_tarjeta);
            return;
        }
        Navegacion.Instancia.MostrarAviso("Listo, tu contraseña se actualizó.", TipoAviso.Exito);
        Navegacion.Instancia.IrA(Rutas.Inicio);
    }
}
