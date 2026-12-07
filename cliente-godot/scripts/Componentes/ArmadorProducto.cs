using System;
using System.Collections.Generic;
using System.Linq;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Controles para armar un producto: tamaño (si tiene varios), complementos,
/// cantidad y, si se pide, una nota. Muestra el precio que calcula el
/// servidor con los precios de la sucursal. Lo usan la carta (cliente) y la
/// toma de pedidos del salón y el mostrador.
/// </summary>
public sealed class ArmadorProducto
{
    private readonly ProductoCartaDto _producto;
    private readonly long _sucursalId;
    private readonly OptionButton _tamano;
    private readonly List<(CheckBox Casilla, OpcionCartaDto Opcion, GrupoCartaDto Grupo)> _opciones = [];
    private readonly SpinBox _cantidad;
    private readonly LineEdit? _notas;
    private readonly Label _total;
    private readonly Label _detalle;
    private readonly Label _error;
    private readonly Label _mensajeGrupos;
    private int _secuencia;
    private CotizacionDto? _cotizacion;

    public VBoxContainer Vista { get; }

    /// <summary>True cuando el servidor confirmó que la combinación es válida (y está disponible).</summary>
    public bool Valido => _cotizacion is { Disponible: true };

    /// <summary>Se dispara cada vez que llega una cotización (válida o no).</summary>
    public event Action? Cotizado;

    public ArmadorProducto(ProductoCartaDto producto, long sucursalId, bool conNotas)
    {
        _producto = producto;
        _sucursalId = sucursalId;
        Vista = Ui.Columna(14);

        // Tamaño: un selector, solo si el producto se vende en varios tamaños (bebidas).
        _tamano = new OptionButton { CustomMinimumSize = new Vector2(240, 46), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        foreach (var v in producto.Variantes) _tamano.AddItem($"{v.Nombre}  ·  {Ui.Precio(v.Precio)}");
        _tamano.Select(0);
        if (producto.Variantes.Count > 1)
            Vista.AddChild(Ui.Columna(6, Ui.Texto("Tamaño", "EtiquetaCampo"), _tamano));

        _mensajeGrupos = Ui.Texto("", "TextoSecundario", true);
        foreach (var g in producto.Grupos)
        {
            var regla = g.Maximo == 1 ? (g.Minimo == 1 ? "elegí una" : "opcional, una") : $"hasta {g.Maximo}";
            var fila = new HFlowContainer();
            fila.AddThemeConstantOverride("h_separation", 16);
            ButtonGroup? unico = g.Maximo == 1 ? new ButtonGroup { AllowUnpress = g.Minimo == 0 } : null;
            foreach (var o in g.Opciones)
            {
                var texto = o.Precio > 0 ? $"{o.Nombre} (+{Ui.Precio(o.Precio)})" : o.Nombre;
                // La preferida del cliente; si el grupo es obligatorio y de una sola opción, la primera ya viene elegida.
                var marcada = g.PreferidaId is { } pref ? o.Id == pref : g.Minimo >= 1 && g.Maximo == 1 && o == g.Opciones[0];
                var c = new CheckBox { Text = texto, ButtonGroup = unico, ButtonPressed = marcada };
                if (o.Id == g.PreferidaId) c.TooltipText = "Tu preferida";
                _opciones.Add((c, o, g));
                fila.AddChild(c);
            }
            var columnaGrupo = Ui.Columna(6, Ui.Texto($"{g.Nombre} ({regla})", "EtiquetaCampo"));
            if (g.Descripcion is { } d) columnaGrupo.AddChild(Ui.Texto(d, "TextoSecundario", true));
            columnaGrupo.AddChild(fila);
            Vista.AddChild(columnaGrupo);
        }

        _cantidad = new SpinBox { MinValue = 1, MaxValue = 50, Value = 1, CustomMinimumSize = new Vector2(120, 46) };
        Vista.AddChild(Ui.Fila(12, Ui.Texto("Cantidad", "EtiquetaCampo"), _cantidad));

        if (conNotas)
        {
            var (cNotas, notas, _) = Ui.Campo("Aclaración (opcional)", "Bien caliente, sin canela…");
            notas.MaxLength = 200;
            _notas = notas;
            Vista.AddChild(cNotas);
        }

        _total = Ui.Texto("", "Titulo");
        _detalle = Ui.Texto("", "TextoSecundario", true);
        _error = Ui.Texto("", "TextoError", true);
        Vista.AddChild(Ui.Columna(4, _total, _detalle, _error, _mensajeGrupos));

        _tamano.ItemSelected += _ => Cotizar();
        foreach (var (c, _, g) in _opciones)
        {
            var casilla = c;
            casilla.Toggled += marcado =>
            {
                // Respeta el máximo del grupo sin esperar al servidor.
                if (marcado && g.Maximo > 1 && _opciones.Count(o => o.Grupo == g && o.Casilla.ButtonPressed) > g.Maximo)
                {
                    casilla.SetPressedNoSignal(false);
                    _mensajeGrupos.Text = $"En \"{g.Nombre}\" podés elegir hasta {g.Maximo}.";
                    return;
                }
                _mensajeGrupos.Text = "";
                Cotizar();
            };
        }
        _cantidad.ValueChanged += _ => Cotizar();
        Vista.Ready += Cotizar;
    }

    private VarianteCartaDto Variante => _producto.Variantes[Math.Max(0, _tamano.Selected)];

    private List<OpcionCartaDto> Elegidas => _opciones.Where(o => o.Casilla.ButtonPressed).Select(o => o.Opcion).ToList();

    private async void Cotizar()
    {
        var mia = ++_secuencia;
        _cotizacion = null;
        Cotizado?.Invoke();
        if (!Vista.IsInsideTree()) return;
        await Vista.ToSignal(Vista.GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        if (mia != _secuencia || !GodotObject.IsInstanceValid(Vista) || !Vista.IsInsideTree()) return;
        var r = Sesion.Instancia.EnMuestra ? CotizarSinConexion() : await new controlCarta().cotizar(new PeticionCotizacion(SucursalId: _sucursalId, ProductoId: _producto.Id, VarianteId: Variante.Id, ComplementoIds: Elegidas.Select(o => o.Id).ToArray(), Cantidad: (int)_cantidad.Value));
        if (mia != _secuencia || !GodotObject.IsInstanceValid(Vista)) return;
        if (!r.Exito)
        {
            _total.Text = "";
            _detalle.Text = "";
            _error.Text = r.Error!.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? r.Error.Mensaje;
            Cotizado?.Invoke();
            return;
        }
        var c = _cotizacion = r.Valor!;
        _error.Text = c.Disponible ? "" : "Hoy no está disponible en esta sucursal.";
        _total.Text = (c.Cantidad > 1 ? $"Total ({c.Cantidad} unidades): " : "Total: ") + Ui.Precio(c.Total);
        _detalle.Text = string.Join("\n", c.Lineas.Select(l => $"{l.Concepto}: {Ui.Precio(l.Importe)}"));
        Cotizado?.Invoke();
    }

    /// <summary>En la muestra sin conexión el precio se arma con los precios de la carta guardada.</summary>
    private Resultado<CotizacionDto> CotizarSinConexion()
    {
        var variante = Variante;
        var elegidas = Elegidas;
        var cantidad = (int)_cantidad.Value;
        var lineas = new List<LineaCotizacionDto>
        {
            new(_producto.Nombre + (_producto.Variantes.Count > 1 ? $" ({variante.Nombre})" : ""), variante.Precio),
        };
        lineas.AddRange(elegidas.Where(o => o.Precio != 0).Select(o => new LineaCotizacionDto(o.Nombre, o.Precio)));
        var unitario = variante.Precio + elegidas.Sum(o => o.Precio);
        return Resultado<CotizacionDto>.Ok(new CotizacionDto(unitario, cantidad, unitario * cantidad, _producto.Disponible, lineas));
    }

    /// <summary>El producto como quedó armado (con el total que dio el servidor).</summary>
    public ItemElegido Elegido()
    {
        var elegidas = Elegidas;
        var cantidad = (int)_cantidad.Value;
        var total = _cotizacion?.Total ?? (Variante.Precio + elegidas.Sum(o => o.Precio)) * cantidad;
        var notas = string.IsNullOrWhiteSpace(_notas?.Text) ? null : _notas!.Text.Trim();
        return new ItemElegido(_producto.Id, Variante.Id, elegidas.Select(o => o.Id).ToList(), cantidad, notas,
            Describir(_producto, _producto.Variantes.Count > 1 ? Variante.Nombre : null, elegidas.Select(o => o.Nombre), notas), total);
    }

    /// <summary>"Latte (Mediano) · Leche de almendras · «bien caliente»".</summary>
    public static string Describir(ProductoCartaDto p, string? tamano, IEnumerable<string> complementos, string? notas)
    {
        var texto = p.Nombre + (tamano is null ? "" : $" ({tamano})");
        var extras = complementos.ToList();
        if (extras.Count > 0) texto += " · " + string.Join(", ", extras);
        if (notas is not null) texto += $" · «{notas}»";
        return texto;
    }

    /// <summary>Si el producto no tiene nada para elegir, se puede sumar directo (un toque en el mostrador).</summary>
    public static bool EsSimple(ProductoCartaDto p) => p.Variantes.Count == 1 && p.Grupos.Count == 0;

    public static ItemElegido Directo(ProductoCartaDto p) =>
        new(p.Id, p.Variantes[0].Id, [], 1, null, p.Nombre, p.Variantes[0].Precio);
}
