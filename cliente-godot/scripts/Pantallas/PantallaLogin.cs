using BonBunCoffee.Componentes;
using BonBunCoffee.Nucleo;
using BonBunCoffee.Modelos;
using Godot;

namespace BonBunCoffee.Pantallas;

/// <summary>
/// Inicio de sesión. La mascota (Bon &amp; Bun) se muestra quieta a la izquierda
/// (o arriba del formulario en pantallas angostas).
/// </summary>
public partial class PantallaLogin : Control
{
    private const float AnchoCompacto = 860;

    private PanelContainer _panelMarca = null!;
    private PanelContainer _tarjeta = null!;
    private Control _conejoChico = null!;
    private LineEdit _email = null!;
    private LineEdit _password = null!;
    private Button _verPassword = null!;
    private Button _ingresar = null!;
    private Label _etiquetaServidor = null!;
    private Formulario _formulario = null!;
    private bool _enviando;

    public override void _Ready()
    {
        _panelMarca = GetNode<PanelContainer>("%PanelMarca");
        _tarjeta = GetNode<PanelContainer>("%Tarjeta");
        _tarjeta.GetChild<Container>(0).AddChild(InterruptorTema.FilaArriba());
        _tarjeta.GetChild<Container>(0).MoveChild(_tarjeta.GetChild<Container>(0).GetChild(-1), 0);
        _conejoChico = GetNode<Control>("%ConejoChico");
        _email = GetNode<LineEdit>("%Email");
        _password = GetNode<LineEdit>("%Password");
        _verPassword = GetNode<Button>("%VerPassword");
        _ingresar = GetNode<Button>("%BotonIngresar");
        _etiquetaServidor = GetNode<Label>("%EtiquetaServidor");

        _formulario = new Formulario(GetNode<Label>("%TextoError"), GetNode<Control>("%AvisoError"))
            .Agregar("email", _email, GetNode<Label>("%ErrorEmail"))
            .Agregar("password", _password, GetNode<Label>("%ErrorPassword"));

        _ingresar.Pressed += Ingresar;
        _email.TextSubmitted += _ => _password.GrabFocus();
        _password.TextSubmitted += _ => Ingresar();
        _verPassword.Pressed += AlternarPassword;
        GetNode<Button>("%BotonRegistro").Pressed += () => Navegacion.Instancia.IrA(Rutas.Registro);
        GetNode<Button>("%BotonOlvido").Pressed += MostrarAyudaPassword;
        GetNode<Button>("%BotonServidor").Pressed += AbrirConfiguracionServidor;

        // Muestra sin conexión: la carta viaja dentro de la app (ver Muestra).
        if (Muestra.Disponible)
        {
            var filaRegistro = GetNode<Control>("%BotonRegistro").GetParent<Control>();
            var botonMuestra = Ui.Boton("Ver la carta sin conexión", EntrarAMuestra, "BotonSecundario");
            botonMuestra.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            botonMuestra.TooltipText = "Una copia de la carta que viene con la app, para mirarla sin conexión con la base de datos.";
            filaRegistro.GetParent().AddChild(botonMuestra);
            filaRegistro.GetParent().MoveChild(botonMuestra, filaRegistro.GetIndex() + 1);
        }

        ActualizarServidor();
        // Textos que en un celular angosto deben recortarse o bajar de renglón.
        _etiquetaServidor.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _etiquetaServidor.ClipText = true;
        _etiquetaServidor.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var lado = GetNode<Control>("Division/LadoFormulario");
        lado.CustomMinimumSize = new Vector2(0, lado.CustomMinimumSize.Y);
        Ui.AjustarAlAncho(this, AjustarDisposicion);
        if (Configuracion.EsEscritorio) _email.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void AjustarDisposicion(float ancho)
    {
        var compacto = ancho < AnchoCompacto;
        _panelMarca.Visible = !compacto;
        _conejoChico.Visible = compacto;
        _tarjeta.CustomMinimumSize = new Vector2(Mathf.Clamp(ancho - 44, 260, 420), 0);
    }

    private async void Ingresar()
    {
        if (_enviando) return;
        _formulario.Limpiar();
        var email = _email.Text.Trim();
        var password = _password.Text;
        var faltan = false;
        if (email.Length == 0) { _formulario.MarcarCampo("email", "Ingresá tu email."); faltan = true; }
        if (password.Length == 0) { _formulario.MarcarCampo("password", "Ingresá tu contraseña."); faltan = true; }
        if (faltan)
        {
            Animaciones.Sacudir(_tarjeta);
            return;
        }

        _enviando = true;
        _ingresar.Disabled = true;
        _ingresar.Text = "Ingresando…";
        var resultado = await Sesion.Instancia.IniciarAsync(email, password);
        if (!IsInsideTree()) return;
        _enviando = false;
        _ingresar.Disabled = false;
        _ingresar.Text = "Iniciar sesión";

        if (!resultado.Exito)
        {
            if (resultado.Error!.SinConexion && Muestra.Disponible)
                resultado = Resultado<RespuestaSesion>.Falla(new ErrorControl(TipoError.SinConexion,
                    resultado.Error.Mensaje + " Mientras tanto podés tocar \"Ver la carta sin conexión\"."));
            _formulario.Mostrar(resultado.Error!);
            Animaciones.Sacudir(_tarjeta);
            _password.SelectAll();
            _password.GrabFocus();
            return;
        }

        var perfil = resultado.Valor!.Usuario;
        if (perfil.DebeCambiarPassword)
        {
            Navegacion.Instancia.IrA(Rutas.CambioPassword);
            Navegacion.Instancia.MostrarAviso("Tu contraseña es temporal: elegí una nueva para continuar.");
        }
        else
        {
            Navegacion.Instancia.IrA(Rutas.Inicio);
        }
    }

    private void EntrarAMuestra()
    {
        if (!Sesion.Instancia.IniciarMuestra())
        {
            Navegacion.Instancia.MostrarAviso("La muestra sin conexión de esta app no se pudo abrir.", TipoAviso.Error);
            return;
        }
        Navegacion.Instancia.IrA(Rutas.Inicio);
        var fecha = Muestra.Generada is { } g ? $" (carta del {g.ToLocalTime():dd/MM/yyyy})" : "";
        Navegacion.Instancia.MostrarAviso($"Estás mirando la muestra sin conexión{fecha}. Para hacer pedidos, usá la app en la computadora del local.");
    }

    private void AlternarPassword()
    {
        _password.Secret = !_password.Secret;
        _verPassword.Text = _password.Secret ? "Mostrar" : "Ocultar";
    }

    private void ActualizarServidor() =>
        _etiquetaServidor.Text = "Base de datos: MySQL 127.0.0.1:3306";

    private void MostrarAyudaPassword()
    {
        var modal = Modal.Abrir("¿Olvidaste tu contraseña?", Ui.Columna(10,
            Ui.Texto("Si sos parte del equipo, pedile a tu encargado o a un administrador que la restablezca desde " +
                     "Administración > Usuarios. Vas a recibir una contraseña temporal para elegir una nueva.", "", true),
            Ui.Texto("La recuperación por email para clientes todavía no está disponible: se incorpora cuando se " +
                     "configure un servicio de correo.", "TextoSecundario", true)), 480);
        modal.AgregarBoton("Entendido", modal.Cerrar);
    }

    /// <summary>Comprueba la conexión con MySQL (clase controlSalud) y muestra el resultado.</summary>
    private void AbrirConfiguracionServidor()
    {
        var estado = Ui.Texto("", "TextoSecundario", true);
        var ayuda = Ui.Texto("La app se conecta directamente a MySQL en esta computadora (127.0.0.1, puerto 3306), " +
                             "base de datos bonbuncoffee, usuario root. La contraseña se toma del archivo conexion.txt que está al lado " +
                             "del programa (versión portable) o, si no está, de la clase Conexion (logica/BonBun.Logica/Modelo/Conexion.cs).",
                             "TextoSecundario", true);
        var modal = Modal.Abrir("Base de datos", Ui.Columna(12, ayuda, estado), 500);
        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Probar conexión", async () =>
        {
            estado.ThemeTypeVariation = "TextoSecundario";
            estado.Text = "Probando…";
            var r = await new controlSalud().probarConexion();
            if (!GodotObject.IsInstanceValid(estado)) return;
            estado.Text = r.Exito ? r.Valor! : r.Error!.Mensaje;
            estado.ThemeTypeVariation = r.Exito ? "TextoExito" : "TextoError";
        });
    }
}
