using System;
using System.Collections.Generic;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Atajos para construir controles con las variaciones del tema
/// (tema/bonbun_tema.tres). Las variaciones disponibles: TituloGrande,
/// Titulo, Subtitulo, TextoSecundario, TextoError, EtiquetaCampo, Insignia,
/// InsigniaRosa, InsigniaError, InsigniaApagada, BotonSecundario,
/// BotonPeligro, BotonEnlace, BotonMenu, Tarjeta, TarjetaPlana, FilaLista...
/// </summary>
public static class Ui
{
    /// <summary>
    /// Llama a <paramref name="ajustar"/> con el ancho real disponible para la pantalla (el de su contenedor,
    /// no su propio tamaño, que nunca baja de su mínimo) ahora y cada vez que cambia: girar el celular,
    /// abrir el teclado, etc. Así una tarjeta de 540 px se angosta en un celular en vez de quedar cortada.
    /// </summary>
    public static void AjustarAlAncho(Control pantalla, Action<float> ajustar)
    {
        if (pantalla.GetParent() is not Control padre)
        {
            pantalla.Resized += () => ajustar(pantalla.Size.X);
            ajustar(pantalla.Size.X);
            return;
        }
        void Aplicar()
        {
            if (GodotObject.IsInstanceValid(pantalla) && padre.Size.X > 0) ajustar(padre.Size.X);
        }
        padre.Resized += Aplicar;
        pantalla.TreeExiting += () => padre.Resized -= Aplicar;
        Aplicar();
    }

    public static Label Texto(string texto, string variacion = "", bool ajustar = false)
    {
        var l = new Label { Text = texto, ThemeTypeVariation = variacion };
        if (ajustar)
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        return l;
    }

    public static Label Insignia(string texto, string variacion = "Insignia") =>
        new() { Text = texto, ThemeTypeVariation = variacion, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };

    public static Button Boton(string texto, Action alPresionar, string variacion = "")
    {
        var b = new Button { Text = texto, ThemeTypeVariation = variacion };
        b.Pressed += alPresionar;
        return b;
    }

    public static HBoxContainer Fila(int separacion = 12, params Control[] hijos)
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", separacion);
        foreach (var c in hijos) h.AddChild(c);
        return h;
    }

    public static VBoxContainer Columna(int separacion = 10, params Control[] hijos)
    {
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", separacion);
        foreach (var c in hijos) v.AddChild(c);
        return v;
    }

    public static Control Espaciador() => new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>Campo con etiqueta arriba y mensaje de error abajo.</summary>
    public static (VBoxContainer Contenedor, LineEdit Campo, Label Error) Campo(string etiqueta, string placeholder = "", bool secreto = false)
    {
        var campo = new LineEdit
        {
            PlaceholderText = placeholder,
            Secret = secreto,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 46),
        };
        var error = new Label { ThemeTypeVariation = "TextoError", Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        var cont = Columna(6, Texto(etiqueta, "EtiquetaCampo"), campo, error);
        cont.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return (cont, campo, error);
    }

    public static void Limpiar(Node nodo)
    {
        foreach (var hijo in nodo.GetChildren())
        {
            nodo.RemoveChild(hijo);
            hijo.QueueFree();
        }
    }

    /// <summary>Fecha UTC de la API en hora local, formato argentino.</summary>
    public static string Fecha(DateTime? utc, bool conHora = true) =>
        utc is null ? "—" : utc.Value.ToLocalTime().ToString(conHora ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy");

    public static readonly System.Globalization.CultureInfo Argentina = CrearCultura();

    private static System.Globalization.CultureInfo CrearCultura()
    {
        // Formato fijo (punto de miles, coma decimal) aunque el equipo esté en otro idioma.
        var c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        c.NumberFormat.NumberGroupSeparator = ".";
        c.NumberFormat.NumberDecimalSeparator = ",";
        return c;
    }

    /// <summary>Un número entero con separador de miles: 1.250.</summary>
    public static string Entero(int valor) => valor.ToString("#,0", Argentina);

    /// <summary>"$ 5.200" o "$ 6.000,50".</summary>
    public static string Precio(decimal valor) =>
        "$ " + (decimal.Truncate(valor) == valor ? valor.ToString("#,0", Argentina) : valor.ToString("#,0.00", Argentina));

    /// <summary>Cantidad de un insumo para leer: "6 kg", "350 g", "1,5 l", "200 ml", "12 u.".</summary>
    public static string Cantidad(decimal valor, string unidad)
    {
        string N(decimal v) => v.ToString(decimal.Truncate(v) == v ? "#,0" : "#,0.###", Argentina);
        var abs = Math.Abs(valor);
        return unidad switch
        {
            "G" when abs >= 1000 => N(decimal.Round(valor / 1000, 2)) + " kg",
            "G" => N(valor) + " g",
            "ML" when abs >= 1000 => N(decimal.Round(valor / 1000, 2)) + " l",
            "ML" => N(valor) + " ml",
            _ => N(valor) + " u.",
        };
    }

    /// <summary>Abreviatura de la unidad base para los campos: g, ml o u.</summary>
    public static string Unidad(string unidad) => unidad switch { "G" => "g", "ML" => "ml", _ => "u." };

    /// <summary>Número para editar (sin separador de miles): "18", "0,5".</summary>
    public static string NumeroEditable(decimal valor) => valor.ToString(decimal.Truncate(valor) == valor ? "0" : "0.###", Argentina);

    /// <summary>Lee "dd/mm/aaaa" (o vacío = null). Devuelve false si escribió algo que no es una fecha.</summary>
    public static bool LeerFecha(string? texto, out DateOnly? fecha)
    {
        fecha = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!DateOnly.TryParseExact(texto.Trim(), ["d/M/yyyy", "dd/MM/yyyy", "d/M/yy"], System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var f))
            return false;
        fecha = f;
        return true;
    }

    /// <summary>Distancia: "0,8 km".</summary>
    public static string Km(decimal km) => km.ToString("0.#", Argentina) + " km";

    /// <summary>Número para editar en un campo: "5200" o "6000,50".</summary>
    public static string PrecioEditable(decimal valor) =>
        decimal.Truncate(valor) == valor ? valor.ToString("0", Argentina) : valor.ToString("0.00", Argentina);

    /// <summary>
    /// Interpreta lo que escribe una persona: "5200", "5.200", "5200,50", "5.200,50" o "5200.50".
    /// Devuelve false si no es un número.
    /// </summary>
    public static bool LeerPrecio(string? texto, out decimal valor)
    {
        valor = 0;
        var t = (texto ?? "").Trim().Replace("$", "").Replace(" ", "");
        if (t.Length == 0) return false;
        if (t.Contains('.') && t.Contains(','))
            t = t.Replace(".", "").Replace(',', '.');
        else if (t.Contains(','))
            t = t.Replace(',', '.');
        else if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{1,3}(\.\d{3})+$"))
            t = t.Replace(".", "");
        return decimal.TryParse(t, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out valor);
    }

    /// <summary>Panel con un aviso de error (para listas que no se pudieron cargar).</summary>
    public static PanelContainer AvisoError(string mensaje)
    {
        var aviso = new PanelContainer { ThemeTypeVariation = "AvisoError" };
        aviso.AddChild(Texto(mensaje, "TextoError", true));
        return aviso;
    }

    public static string NombreSector(string sector) => sector switch
    {
        "BARRA" => "Barra",
        "COCINA" => "Cocina",
        "MOSTRADOR" => "Mostrador",
        _ => sector,
    };

    public static string NombreRol(string codigo) => codigo switch
    {
        "CLIENTE" => "Cliente",
        "MOZO" => "Mozo",
        "CAJERO" => "Cajero",
        "BARISTA" => "Barista",
        "COCINERO" => "Cocinero",
        "ENCARGADO" => "Encargado",
        "GERENTE" => "Gerente",
        "ADMIN" => "Administrador",
        "SUPERADMIN" => "Superadministrador",
        _ => codigo,
    };
}

/// <summary>
/// Vincula campos con sus etiquetas de error y aplica los errores que
/// devuelve la API (por campo) o uno general.
/// </summary>
public sealed class Formulario
{
    private readonly Dictionary<string, (Control Campo, Label Error)> _campos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label? _errorGeneral;
    private readonly Control? _contenedorErrorGeneral;

    public Formulario(Label? errorGeneral = null, Control? contenedorErrorGeneral = null)
    {
        _errorGeneral = errorGeneral;
        _contenedorErrorGeneral = contenedorErrorGeneral ?? errorGeneral;
    }

    public Formulario Agregar(string clave, Control campo, Label error)
    {
        _campos[clave] = (campo, error);
        return this;
    }

    public void Limpiar()
    {
        foreach (var (campo, error) in _campos.Values)
        {
            error.Visible = false;
            error.Text = "";
            if (campo is LineEdit le) le.ThemeTypeVariation = "";
        }
        if (_contenedorErrorGeneral is not null) _contenedorErrorGeneral.Visible = false;
    }

    public void MarcarCampo(string clave, string mensaje)
    {
        if (!_campos.TryGetValue(clave, out var c)) { MostrarGeneral(mensaje); return; }
        c.Error.Text = mensaje;
        c.Error.Visible = true;
        if (c.Campo is LineEdit le) le.ThemeTypeVariation = "CampoConError";
    }

    public void MostrarGeneral(string mensaje)
    {
        if (_errorGeneral is null)
        {
            Navegacion.Instancia.MostrarAviso(mensaje, TipoAviso.Error);
            return;
        }
        _errorGeneral.Text = mensaje;
        _contenedorErrorGeneral!.Visible = true;
    }

    /// <summary>Muestra los errores de la API. Devuelve el primer campo con error (para darle foco).</summary>
    public Control? Mostrar(ErrorControl error)
    {
        Limpiar();
        Control? primero = null;
        var hayCampo = false;
        foreach (var (clave, mensajes) in error.Campos)
        {
            if (!_campos.TryGetValue(clave, out var c)) continue;
            MarcarCampo(clave, string.Join(" ", mensajes));
            if (c.Campo.FocusMode != Control.FocusModeEnum.None) primero ??= c.Campo;
            hayCampo = true;
        }
        if (!hayCampo || error.Estado != 400)
            MostrarGeneral(error.Mensaje);
        return primero;
    }
}
