using System;
using System.Globalization;
using BonBunCoffee.Componentes;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Pantallas;

/// <summary>Registro de clientes. Pide solo lo necesario; teléfono y cumpleaños son opcionales.</summary>
public partial class PantallaRegistro : Control, IManejaAtras
{
    private LineEdit _codigoInvitacion = null!;
    private LineEdit _nombre = null!, _apellido = null!, _apodo = null!, _email = null!, _telefono = null!, _nacimiento = null!, _password = null!, _repetir = null!;
    private CheckBox _comunicaciones = null!, _terminos = null!;
    private Button _crear = null!;
    private PanelContainer _tarjeta = null!;
    private Formulario _formulario = null!;
    private RequisitosPassword _requisitos = null!;

    public override void _Ready()
    {
        var formulario = GetNode<PanelContainer>("%Tarjeta").GetChild<Container>(0);
        formulario.AddChild(InterruptorTema.FilaArriba());
        formulario.MoveChild(formulario.GetChild(-1), 0);
        _nombre = GetNode<LineEdit>("%Nombre");
        _apellido = GetNode<LineEdit>("%Apellido");
        _apodo = GetNode<LineEdit>("%Apodo");
        _email = GetNode<LineEdit>("%Email");
        _telefono = GetNode<LineEdit>("%Telefono");
        _nacimiento = GetNode<LineEdit>("%Nacimiento");
        _password = GetNode<LineEdit>("%Password");
        _repetir = GetNode<LineEdit>("%Repetir");
        _comunicaciones = GetNode<CheckBox>("%Comunicaciones");
        _terminos = GetNode<CheckBox>("%Terminos");
        _crear = GetNode<Button>("%Crear");
        _tarjeta = GetNode<PanelContainer>("%Tarjeta");

        // "Trae a un amigo": el código de quien lo invitó (opcional), debajo del teléfono.
        var (campoInvitacion, codigoInvitacion, errorInvitacion) = Ui.Campo("Código de invitación (opcional)", "Si te invitó un amigo: AMIGO…");
        _codigoInvitacion = codigoInvitacion;
        _codigoInvitacion.MaxLength = 20;
        var campoTelefono = _telefono.GetParent();
        campoTelefono.GetParent().AddChild(campoInvitacion);
        campoTelefono.GetParent().MoveChild(campoInvitacion, campoTelefono.GetIndex() + 1);

        _formulario = new Formulario(GetNode<Label>("%TextoError"), GetNode<Control>("%AvisoError"))
            .Agregar("codigoInvitacion", _codigoInvitacion, errorInvitacion)
            .Agregar("nombre", _nombre, GetNode<Label>("%ErrorNombre"))
            .Agregar("apellido", _apellido, GetNode<Label>("%ErrorApellido"))
            .Agregar("apodo", _apodo, GetNode<Label>("%ErrorApodo"))
            .Agregar("email", _email, GetNode<Label>("%ErrorEmail"))
            .Agregar("telefono", _telefono, GetNode<Label>("%ErrorTelefono"))
            .Agregar("fechaNacimiento", _nacimiento, GetNode<Label>("%ErrorNacimiento"))
            .Agregar("password", _password, GetNode<Label>("%ErrorPassword"))
            .Agregar("repetir", _repetir, GetNode<Label>("%ErrorRepetir"))
            .Agregar("aceptaTerminos", _terminos, GetNode<Label>("%ErrorTerminos"));

        _requisitos = new RequisitosPassword(GetNode<VBoxContainer>("%Requisitos"));
        _password.TextChanged += _requisitos.Actualizar;
        _repetir.TextSubmitted += _ => Crear();
        _crear.Pressed += Crear;
        GetNode<Button>("%Volver").Pressed += () => Navegacion.Instancia.IrA(Rutas.Login);
        GetNode<Button>("%LeerTerminos").Pressed += MostrarTerminos;

        // En celulares el texto largo baja de renglón en vez de ensanchar la pantalla.
        _terminos.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _terminos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _comunicaciones.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _comunicaciones.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Ui.AjustarAlAncho(this, ancho => _tarjeta.CustomMinimumSize = new Vector2(Mathf.Clamp(ancho - 44, 260, 540), 0));
        // En el celular no se abre el teclado apenas entrás: primero ves el formulario completo.
        if (Configuracion.EsEscritorio) _nombre.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>Botón "atrás" del celular: vuelve al inicio de sesión.</summary>
    public bool Atras()
    {
        Navegacion.Instancia.IrA(Rutas.Login);
        return true;
    }

    private async void Crear()
    {
        _formulario.Limpiar();
        var hayErrores = false;
        if (_password.Text != _repetir.Text)
        {
            _formulario.MarcarCampo("repetir", "Las contraseñas no coinciden.");
            hayErrores = true;
        }
        DateOnly? nacimiento = null;
        var textoFecha = _nacimiento.Text.Trim();
        if (textoFecha.Length > 0)
        {
            if (DateOnly.TryParseExact(textoFecha, ["d/M/yyyy", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                nacimiento = fecha;
            else
            {
                _formulario.MarcarCampo("fechaNacimiento", "Escribila como DD/MM/AAAA, por ejemplo 20/05/2001.");
                hayErrores = true;
            }
        }
        if (!_terminos.ButtonPressed)
        {
            _formulario.MarcarCampo("aceptaTerminos", "Para crear la cuenta tenés que aceptar los términos.");
            hayErrores = true;
        }
        if (hayErrores)
        {
            Animaciones.Sacudir(_tarjeta);
            return;
        }

        _crear.Disabled = true;
        _crear.Text = "Creando…";
        var resultado = await Sesion.Instancia.RegistrarClienteAsync(new PeticionRegistroCliente(Nombre: _nombre.Text.Trim(), Apellido: _apellido.Text.Trim(), Email: _email.Text.Trim(), Password: _password.Text, Telefono: string.IsNullOrWhiteSpace(_telefono.Text) ? null : _telefono.Text.Trim(), FechaNacimiento: nacimiento, AceptaComunicaciones: _comunicaciones.ButtonPressed, AceptaTerminos: _terminos.ButtonPressed, Dispositivo: $"BonBun {OS.GetName()}", Apodo: string.IsNullOrWhiteSpace(_apodo.Text) ? null : _apodo.Text.Trim(), CodigoInvitacion: string.IsNullOrWhiteSpace(_codigoInvitacion.Text) ? null : _codigoInvitacion.Text.Trim()));
        if (!IsInsideTree()) return;
        _crear.Disabled = false;
        _crear.Text = "Crear cuenta";

        if (!resultado.Exito)
        {
            (_formulario.Mostrar(resultado.Error!) as Control)?.GrabFocus();
            Animaciones.Sacudir(_tarjeta);
            return;
        }
        Navegacion.Instancia.MostrarAviso($"¡Bienvenida/o, {resultado.Valor!.Usuario.Nombre}! Tu cuenta está lista.", TipoAviso.Exito);
        await ToSignal(GetTree().CreateTimer(Animaciones.Duracion(0.6f)), SceneTreeTimer.SignalName.Timeout);
        Navegacion.Instancia.IrA(Rutas.Inicio);
    }

    private static void MostrarTerminos()
    {
        var texto = Ui.Columna(10,
            Ui.Texto("Borrador: este texto tiene que revisarlo un asesor legal antes de usar la app con clientes reales " +
                     "(Ley 25.326 de Protección de Datos Personales).", "TextoError", true),
            Ui.Texto("Qué datos guardamos: nombre, apellido, email y, si nos los das, teléfono y fecha de nacimiento. " +
                     "También tus pedidos y puntos cuando esas funciones estén disponibles.", "", true),
            Ui.Texto("Para qué: identificarte, registrar tus compras y tu programa de puntos. Solo te enviamos " +
                     "promociones si marcás la casilla de novedades, y podés cambiar esa decisión cuando quieras.", "", true),
            Ui.Texto("Tus derechos: podés pedir ver, corregir o borrar tus datos. Las contraseñas se guardan cifradas " +
                     "de forma irreversible: nadie del equipo puede verlas.", "", true));
        var modal = Modal.Abrir("Términos y privacidad", texto, 540);
        modal.AgregarBoton("Cerrar", modal.Cerrar);
    }
}
