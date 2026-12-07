using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Pantalla de barra o cocina: una tarjeta por pedido, del que más espera al
/// más nuevo, con letra grande para verla de lejos. Tocar un producto lo pasa
/// a "preparando" y otra vez a "listo"; "Todo listo" cierra la comanda. Lo
/// listo se ve un rato más por si hay que volverlo atrás. Se actualiza sola
/// cada 8 segundos y avisa cuando entra una comanda nueva.
/// </summary>
public partial class SeccionComandas : VBoxContainer
{
    private static readonly Color Rosa = new("#C075A2");
    private static readonly Color Carbon = new("#373536");

    /// <summary>BARRA o COCINA.</summary>
    protected virtual string Sector => "BARRA";
    protected virtual string Titulo => "Barra";

    private OptionButton _sucursal = null!;
    private HFlowContainer _tarjetas = null!;
    private Label _resumen = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private int _consulta;
    private HashSet<long>? _vistos;
    private bool _ocupado;

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _tarjetas = GetNode<HFlowContainer>("%Tarjetas");
        _resumen = GetNode<Label>("%Resumen");
        GetNode<Label>("%Titulo").Text = Titulo;
        _sucursal.ItemSelected += indice =>
        {
            _sucursalId = SucursalesDeTrabajo.Ultima = _sucursales[(int)indice].Id;
            _vistos = null;
            _ = CargarAsync(true);
        };
        var reloj = new Timer { WaitTime = 8, Autostart = true };
        reloj.Timeout += () => { if (_sucursalId is not null && !_ocupado) _ = CargarAsync(false); };
        AddChild(reloj);
        _ = IniciarAsync();
    }

    private async Task IniciarAsync()
    {
        _sucursales = await SucursalesDeTrabajo.CargarAsync();
        if (!IsInsideTree()) return;
        _sucursalId = SucursalesDeTrabajo.Llenar(_sucursal, _sucursales);
        if (_sucursalId is null)
        {
            _tarjetas.AddChild(Ui.Texto("No tenés ninguna sucursal asignada.", "Subtitulo", true));
            return;
        }
        await CargarAsync(true);
    }

    private async Task CargarAsync(bool mostrarCarga)
    {
        if (_sucursalId is not { } sucursalId) return;
        var consulta = ++_consulta;
        if (mostrarCarga)
        {
            Ui.Limpiar(_tarjetas);
            _tarjetas.AddChild(new Cargando());
        }
        var r = await new controlComandas().listar(sucursalId, Sector);
        if (consulta != _consulta || !IsInsideTree()) return;
        if (!r.Exito)
        {
            if (!mostrarCarga) return;
            Ui.Limpiar(_tarjetas);
            _tarjetas.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            return;
        }
        var comandas = r.Valor!;
        var pendientes = comandas.Where(c => c.Items.Any(i => i.Estado != "LISTO")).ToList();
        var ids = pendientes.Select(c => c.PedidoId).ToHashSet();
        if (_vistos is not null)
        {
            var nuevas = pendientes.Count(c => !_vistos.Contains(c.PedidoId));
            if (nuevas > 0)
                Navegacion.Instancia.MostrarAviso(nuevas == 1 ? $"Entró una comanda nueva en {Titulo.ToLowerInvariant()}." : $"Entraron {nuevas} comandas nuevas.");
        }
        _vistos = ids;

        Ui.Limpiar(_tarjetas);
        foreach (var c in comandas) _tarjetas.AddChild(CrearTarjeta(c));
        if (comandas.Count == 0)
            _tarjetas.AddChild(Ui.Texto("No hay nada para preparar. ☕", "Subtitulo", true));
        var porHacer = pendientes.Sum(c => c.Items.Where(i => i.Estado != "LISTO").Sum(i => i.Cantidad));
        _resumen.Text = (pendientes.Count == 0 ? "Todo al día"
                            : $"{(pendientes.Count == 1 ? "1 comanda" : $"{pendientes.Count} comandas")} · {TextosPedido.Productos(porHacer)} por terminar")
                        + $" · actualizado {DateTime.Now:HH:mm:ss}";
    }

    private Control CrearTarjeta(ComandaDto c)
    {
        var lista = c.Items.All(i => i.Estado == "LISTO");
        var espera = (DateTime.UtcNow - c.CreadoEn).TotalMinutes;
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(300, 0), Name = $"Comanda{c.PedidoId}" };
        var estilo = (StyleBoxFlat)GetThemeStylebox("panel", "Tarjeta").Duplicate();
        // Borde según la espera: rosa a los 10 minutos, carbón grueso a los 20.
        estilo.BorderColor = lista ? Apariencia.Borde : espera >= 20 ? Apariencia.Tinta : espera >= 10 ? Rosa : Apariencia.Borde;
        estilo.SetBorderWidthAll(lista ? 2 : espera >= 20 ? 5 : espera >= 10 ? 4 : 2);
        estilo.ContentMarginLeft = estilo.ContentMarginRight = estilo.ContentMarginTop = estilo.ContentMarginBottom = 16;
        panel.AddThemeStyleboxOverride("panel", estilo);
        if (lista) panel.Modulate = new Color(1, 1, 1, 0.6f);

        var col = Ui.Columna(10);
        panel.AddChild(col);
        var quien = c.Canal == "SALON" && c.MesaNumero is { } mesa ? $"Mesa {mesa}" : c.Nombre ?? TextosPedido.Canal(c.Canal);
        var titulo = Ui.Texto($"#{c.Numero} · {quien}", "Titulo", true);
        titulo.AddThemeFontSizeOverride("font_size", 26);
        var tiempo = Ui.Texto(lista ? "Listo" : TextosPedido.Espera(c.CreadoEn), espera >= 10 && !lista ? "TextoError" : "TextoSecundario");
        tiempo.AddThemeFontSizeOverride("font_size", 20);
        col.AddChild(Ui.Fila(8, titulo, tiempo));
        col.AddChild(Ui.Fila(0, Ui.Insignia(TextosPedido.Canal(c.Canal), c.Canal is "DELIVERY" or "RETIRO" ? "InsigniaRosa" : "InsigniaApagada")));

        var rondas = c.Items.Select(i => i.Ronda).Distinct().Count() > 1;
        foreach (var grupo in c.Items.GroupBy(i => i.Ronda).OrderBy(g => g.Key))
        {
            if (rondas) col.AddChild(Ui.Texto($"Ronda {grupo.Key}", "EtiquetaCampo"));
            foreach (var i in grupo) col.AddChild(CrearItem(i));
        }

        if (!lista)
        {
            var todo = Ui.Boton("Todo listo", () => _ = MarcarTodoAsync(c), "");
            todo.CustomMinimumSize = new Vector2(0, 52);
            col.AddChild(todo);
        }
        return panel;
    }

    private Control CrearItem(ComandaItemDto i)
    {
        var siguiente = i.Estado switch { "PENDIENTE" => "EN_PREPARACION", "EN_PREPARACION" => "LISTO", _ => "EN_PREPARACION" };
        var texto = (i.Cantidad > 1 ? $"{i.Cantidad} × " : "") + i.Producto + (i.Variante is "Único" or "Unidad" or "Porción" ? "" : $" ({i.Variante})");
        var boton = new Button
        {
            ThemeTypeVariation = i.Estado == "LISTO" ? "BotonSecundario" : i.Estado == "EN_PREPARACION" ? "" : "BotonSecundario",
            CustomMinimumSize = new Vector2(0, 56),
            Alignment = HorizontalAlignment.Left,
            Text = (i.Estado == "LISTO" ? "✓ " : i.Estado == "EN_PREPARACION" ? "▶ " : "") + texto,
            TooltipText = i.Estado switch
            {
                "PENDIENTE" => "Tocá para empezar a prepararlo",
                "EN_PREPARACION" => "Tocá cuando esté listo",
                _ => "Tocá para volverlo a preparación",
            },
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        boton.AddThemeFontSizeOverride("font_size", 20);
        boton.Pressed += () => _ = CambiarAsync(i, siguiente);
        var col = Ui.Columna(2, boton);
        var detalle = Ui.Columna(2);
        detalle.AddChild(Ui.Texto(TextosPedido.EstadoItem(i.Estado) + (i.Estado == "EN_PREPARACION" && i.IniciadoEn is { } desde ? $" hace {TextosPedido.Espera(desde)}" : ""),
            "TextoSecundario"));
        foreach (var comp in i.Complementos)
        {
            var l = Ui.Texto("• " + comp, "", true);
            l.AddThemeFontSizeOverride("font_size", 18);
            detalle.AddChild(l);
        }
        if (i.Notas is { } n)
        {
            var aviso = new PanelContainer { ThemeTypeVariation = "AvisoError" };
            var nota = Ui.Texto($"«{n}»", "TextoError", true);
            nota.AddThemeFontSizeOverride("font_size", 18);
            aviso.AddChild(nota);
            detalle.AddChild(aviso);
        }
        if (i.Estado is "EN_PREPARACION" or "LISTO")
        {
            var desechar = Ui.Boton("Desechar y rehacer", () => _ = DesecharAsync(i), "BotonEnlace");
            desechar.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            desechar.TooltipText = "Si salió mal: lo que llevaba se descuenta del stock como merma y vuelve a «por preparar».";
            detalle.AddChild(desechar);
        }
        var margen = new MarginContainer();
        margen.AddThemeConstantOverride("margin_left", 12);
        margen.AddChild(detalle);
        col.AddChild(margen);
        return col;
    }

    private async Task CambiarAsync(ComandaItemDto i, string estado)
    {
        _ocupado = true;
        var r = await new controlComandas().cambiarEstado(i.Id, new PeticionEstadoItem(Estado: estado));
        _ocupado = false;
        if (!IsInsideTree()) return;
        if (!r.Exito) Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error);
        await CargarAsync(false);
    }

    private async Task DesecharAsync(ComandaItemDto i)
    {
        _ocupado = true;
        var motivo = await Modal.PedirTextoAsync($"Desechar {i.Producto}",
            "Lo que llevaba se descuenta del stock como merma y el producto vuelve a «por preparar» para hacerlo de nuevo.",
            "¿Qué pasó?", "Desechar", peligrosa: true, placeholder: "Se cortó la leche");
        if (motivo is null) { _ocupado = false; return; }
        var r = await new controlComandas().desechar(i.Id, new PeticionDesechar(Motivo: motivo));
        _ocupado = false;
        if (!IsInsideTree()) return;
        if (!r.Exito) Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error);
        else Navegacion.Instancia.MostrarAviso($"{i.Producto}: desechado. Queda para rehacer.", TipoAviso.Exito);
        await CargarAsync(false);
    }

    private async Task MarcarTodoAsync(ComandaDto c)
    {
        _ocupado = true;
        var r = await new controlComandas().marcarListo(c.PedidoId, Sector);
        _ocupado = false;
        if (!IsInsideTree()) return;
        if (!r.Exito) Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error);
        else Navegacion.Instancia.MostrarAviso($"Pedido #{c.Numero}: todo listo.", TipoAviso.Exito);
        await CargarAsync(false);
    }
}
