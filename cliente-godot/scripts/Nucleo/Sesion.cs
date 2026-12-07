using System;
using System.Linq;
using System.Threading.Tasks;
using BonBun.Seguridad;
using Godot;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// Estado de la sesión del usuario en la pantalla: su perfil y sus permisos.
/// El inicio de sesión lo resuelve la clase controlAutenticacion (contra MySQL);
/// la sesión dura mientras la app esté abierta.
/// </summary>
public partial class Sesion : Node
{
    public static Sesion Instancia { get; private set; } = null!;

    /// <summary>Se dispara al iniciar sesión, al recargar el perfil y al cambiar la contraseña.</summary>
    public event Action? PerfilActualizado;
    /// <summary>Se dispara al cerrar sesión; el texto es el motivo (null si la cerró el usuario).</summary>
    public event Action<string?>? SesionTerminada;

    private string? _tokenRefresco;
    private DateTime _tokenAccesoExpiraEn;

    public PerfilUsuario? Perfil { get; private set; }
    public bool TieneSesion => Perfil is not null;

    /// <summary>Mirando la muestra sin conexión (ver <see cref="Muestra"/>): solo lectura.</summary>
    public bool EnMuestra { get; private set; }

    /// <summary>Entra a la muestra sin conexión con la cuenta de ejemplo que trae la app.</summary>
    public bool IniciarMuestra()
    {
        var perfil = Muestra.Leer<PerfilUsuario>("/api/v1/auth/yo");
        if (perfil is null) return false;
        Limpiar();
        EnMuestra = true;
        _tokenAccesoExpiraEn = DateTime.MaxValue;
        Perfil = perfil;
        PerfilActualizado?.Invoke();
        return true;
    }

    public override void _EnterTree() => Instancia = this;

    public override void _Ready()
    {
        // Cada minuto se renueva la sesión si está por vencer (así no se corta mientras se usa la app).
        var reloj = new Timer { WaitTime = 60, Autostart = true };
        reloj.Timeout += async () => await AsegurarTokenVigenteAsync();
        AddChild(reloj);
    }

    public bool Tiene(string permiso) => Perfil?.Permisos.Contains(permiso) == true;
    public bool TieneAlguno(params string[] permisos) => permisos.Any(Tiene);

    private static string Dispositivo => $"BonBun {OS.GetName()} {OS.GetModelName()}".Trim();

    public async Task<Resultado<RespuestaSesion>> IniciarAsync(string email, string password)
    {
        var r = await new controlAutenticacion().login(new PeticionLogin(email, password, Dispositivo));
        if (r.Exito) Aplicar(r.Valor!);
        return r;
    }

    public async Task<Resultado<RespuestaSesion>> RegistrarClienteAsync(PeticionRegistroCliente datos)
    {
        var r = await new controlAutenticacion().registro(datos);
        if (r.Exito) Aplicar(r.Valor!);
        return r;
    }

    public async Task<Resultado<RespuestaSesion>> CambiarPasswordAsync(string actual, string nueva)
    {
        var r = await new controlAutenticacion().cambiarPassword(new PeticionCambioPassword(actual, nueva, Dispositivo));
        if (r.Exito) Aplicar(r.Valor!);
        return r;
    }

    public async Task<bool> RecargarPerfilAsync()
    {
        var r = await Muestra.O("/api/v1/auth/yo", () => new controlAutenticacion().yo());
        if (!r.Exito || r.Valor is null) return false;
        Perfil = r.Valor;
        PerfilActualizado?.Invoke();
        return true;
    }

    /// <summary>Renueva la sesión si está por vencer (menos de 2 minutos).</summary>
    public async Task AsegurarTokenVigenteAsync()
    {
        if (TieneSesion && !EnMuestra && DateTime.UtcNow > _tokenAccesoExpiraEn.AddMinutes(-2))
            await RefrescarAsync();
    }

    /// <summary>Pide una sesión nueva con el código de renovación.</summary>
    public async Task<bool> RefrescarAsync()
    {
        if (_tokenRefresco is null || EnMuestra) return false;
        var r = await new controlAutenticacion().refrescar(new PeticionRefresco(_tokenRefresco, Dispositivo));
        if (!r.Exito) return false;
        Aplicar(r.Valor!, notificar: false);
        return true;
    }

    /// <summary>Cierre de sesión pedido por el usuario.</summary>
    public async Task CerrarAsync()
    {
        var token = _tokenRefresco;
        var enMuestra = EnMuestra;
        Limpiar();
        if (token is not null && !enMuestra)
            await new controlAutenticacion().logout(new PeticionLogout(token));
        SesionActual.cerrar();
        SesionTerminada?.Invoke(null);
    }

    /// <summary>La sesión dejó de ser válida (vencida, cuenta desactivada, contraseña cambiada...).</summary>
    public void Expirar(string motivo)
    {
        if (!TieneSesion) return;
        Limpiar();
        SesionActual.cerrar();
        SesionTerminada?.Invoke(motivo);
    }

    private void Aplicar(RespuestaSesion sesion, bool notificar = true)
    {
        EnMuestra = false;
        _tokenAccesoExpiraEn = sesion.TokenAccesoExpiraEn.ToUniversalTime();
        _tokenRefresco = sesion.TokenRefresco;
        Perfil = sesion.Usuario;
        if (notificar) PerfilActualizado?.Invoke();
    }

    private void Limpiar()
    {
        _tokenRefresco = null;
        Perfil = null;
        EnMuestra = false;
    }
}
