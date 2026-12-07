using System;
using Godot;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// Preferencias locales del dispositivo: accesibilidad, pantalla completa y modo oscuro.
/// Se guardan en user://configuracion.cfg. Los datos de conexión a MySQL están en la
/// clase Conexion (logica/BonBun.Logica/Modelo/Conexion.cs).
/// </summary>
public partial class Configuracion : Node
{
    private const string Archivo = "user://configuracion.cfg";

    public static Configuracion Instancia { get; private set; } = null!;

    public bool ReducirAnimaciones { get; private set; }
    /// <summary>Tamaño de la interfaz elegido por el usuario (1 = normal).</summary>
    public float EscalaInterfaz { get; private set; } = 1f;

    /// <summary>Se dispara cuando cambia el tamaño de la interfaz.</summary>
    public event System.Action? EscalaCambiada;

    /// <summary>En computadoras: abrir a pantalla completa (por defecto) o en ventana.</summary>
    public bool PantallaCompleta { get; private set; } = true;

    /// <summary>Modo oscuro elegido; null = todavía no eligió (se sigue al del sistema).</summary>
    public bool? ModoOscuro { get; private set; }

    /// <summary>Solo en computadoras tiene sentido cambiar entre ventana y pantalla completa.</summary>
    public static bool EsEscritorio => OS.HasFeature("pc");

    public override void _EnterTree()
    {
        Instancia = this;
        var cfg = new ConfigFile();
        if (cfg.Load(Archivo) == Godot.Error.Ok)
        {
            ReducirAnimaciones = cfg.GetValue("accesibilidad", "reducir_animaciones", false).AsBool();
            EscalaInterfaz = Mathf.Clamp((float)cfg.GetValue("accesibilidad", "escala_interfaz", 1.0).AsDouble(), 0.8f, 1.6f);
            PantallaCompleta = cfg.GetValue("pantalla", "completa", true).AsBool();
            if (cfg.HasSectionKey("apariencia", "oscuro")) ModoOscuro = cfg.GetValue("apariencia", "oscuro").AsBool();
        }
    }

    public override void _Ready()
    {
        AplicarModoVentana();
        Apariencia.Aplicar(ModoOscuro ?? (DisplayServer.IsDarkModeSupported() && DisplayServer.IsDarkMode()));
    }

    public void GuardarModoOscuro(bool valor)
    {
        ModoOscuro = valor;
        Guardar();
        Apariencia.Aplicar(valor);
    }

    /// <summary>Aplica la preferencia guardada: pantalla completa o ventana maximizada.</summary>
    public void AplicarModoVentana()
    {
        if (!EsEscritorio) return;
        var modo = PantallaCompleta ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Maximized;
        if (DisplayServer.WindowGetMode() != modo)
            DisplayServer.WindowSetMode(modo);
    }

    public void GuardarPantallaCompleta(bool valor)
    {
        PantallaCompleta = valor;
        Guardar();
        AplicarModoVentana();
    }

    /// <summary>F11: alterna entre pantalla completa y ventana, y lo recuerda.</summary>
    public void AlternarPantallaCompleta() => GuardarPantallaCompleta(!PantallaCompleta);

    public override void _Input(InputEvent evento)
    {
        if (EsEscritorio && evento is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 })
        {
            AlternarPantallaCompleta();
            GetViewport().SetInputAsHandled();
        }
    }

    public void GuardarReducirAnimaciones(bool valor)
    {
        ReducirAnimaciones = valor;
        Guardar();
    }

    public void GuardarEscalaInterfaz(float escala)
    {
        EscalaInterfaz = Mathf.Clamp(escala, 0.8f, 1.6f);
        Guardar();
        EscalaCambiada?.Invoke();
    }

    /// <summary>
    /// Factor de escala de la interfaz: 1 en computadoras; en celulares y
    /// tablets depende de la densidad de la pantalla (así un botón mide lo
    /// mismo con el dedo en cualquier equipo). Se multiplica por la
    /// preferencia del usuario.
    /// </summary>
    public float FactorEscala()
    {
        var baseDispositivo = 1f;
        if (OS.HasFeature("mobile"))
        {
            var dpi = DisplayServer.ScreenGetDpi();
            baseDispositivo = dpi > 0 ? Mathf.Clamp(dpi / 160f, 1f, 4f) : 2f;
        }
        else
        {
            baseDispositivo = Mathf.Clamp(DisplayServer.ScreenGetScale(), 1f, 3f);
        }
        return baseDispositivo * EscalaInterfaz;
    }

    private void Guardar()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("accesibilidad", "reducir_animaciones", ReducirAnimaciones);
        cfg.SetValue("accesibilidad", "escala_interfaz", EscalaInterfaz);
        cfg.SetValue("pantalla", "completa", PantallaCompleta);
        if (ModoOscuro is { } oscuro) cfg.SetValue("apariencia", "oscuro", oscuro);
        var error = cfg.Save(Archivo);
        if (error != Godot.Error.Ok)
            GD.PushWarning($"No se pudo guardar la configuración: {error}");
    }
}
