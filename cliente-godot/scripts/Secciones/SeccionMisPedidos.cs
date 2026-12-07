using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using BonBunCoffee.Pantallas;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Los pedidos del cliente: el que está armando (si tiene productos), los
/// que están en curso con su estado y los anteriores. Mientras haya alguno
/// en curso, se actualiza solo cada 20 segundos.
/// </summary>
public partial class SeccionMisPedidos : VBoxContainer
{
    private VBoxContainer _filas = null!;
    private Button _verCarrito = null!;
    private Timer _reloj = null!;
    private Dictionary<long, string> _estados = [];
    private IReadOnlyList<SucursalCartaDto> _sucursales = [];
    private int _consulta;

    public override void _Ready()
    {
        _filas = GetNode<VBoxContainer>("%Filas");
        _verCarrito = GetNode<Button>("%VerCarrito");
        _verCarrito.Pressed += VentanaCarrito.Abrir;
        GetNode<Button>("%IrACarta").Pressed += () => PantallaInicio.Actual?.Abrir("carta");
        Carrito.Cambio += ActualizarCarrito;
        ActualizarCarrito();
        _reloj = new Timer { WaitTime = 20 };
        _reloj.Timeout += () => _ = CargarAsync(false);
        AddChild(_reloj);
        _ = IniciarAsync();
    }

    public override void _ExitTree() => Carrito.Cambio -= ActualizarCarrito;

    private void ActualizarCarrito()
    {
        if (!IsInstanceValid(_verCarrito)) return;
        _verCarrito.Visible = Carrito.Cantidad > 0;
        _verCarrito.Text = $"Ver mi pedido sin enviar ({Carrito.Cantidad})";
    }

    private async Task IniciarAsync()
    {
        var r = await Muestra.O("/api/v1/carta/sucursales", () => new controlCarta().sucursales());
        _sucursales = r.Valor ?? [];
        if (IsInsideTree()) await CargarAsync(true);
    }

    private async Task CargarAsync(bool mostrarCarga)
    {
        var consulta = ++_consulta;
        if (mostrarCarga)
        {
            Ui.Limpiar(_filas);
            _filas.AddChild(new Cargando());
        }
        var r = await Muestra.O("/api/v1/mis-pedidos?tamano=30", () => new controlMisPedidos().listar(null, 30));
        if (consulta != _consulta || !IsInsideTree()) return;
        if (!r.Exito)
        {
            if (!mostrarCarga) return;
            Ui.Limpiar(_filas);
            _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            return;
        }
        var pedidos = r.Valor!.Elementos;
        // Avisa si alguno cambió de estado desde la última vez que se miró.
        foreach (var p in pedidos)
            if (_estados.TryGetValue(p.Id, out var antes) && antes != p.Estado)
                Navegacion.Instancia.MostrarAviso($"Tu pedido #{p.Numero}: {TextosPedido.EstadoParaCliente(p.Estado, p.Canal)}.",
                    p.Estado is "RECHAZADO" or "CANCELADO" ? TipoAviso.Error : TipoAviso.Exito);
        _estados = pedidos.ToDictionary(p => p.Id, p => p.Estado);

        Ui.Limpiar(_filas);
        var enCurso = pedidos.Where(p => !TextosPedido.EsFinal(p.Estado)).ToList();
        var anteriores = pedidos.Where(p => TextosPedido.EsFinal(p.Estado)).ToList();
        if (enCurso.Count > 0)
        {
            _filas.AddChild(Ui.Texto("En curso", "Titulo"));
            foreach (var p in enCurso) _filas.AddChild(CrearFila(p, true));
        }
        if (anteriores.Count > 0)
        {
            _filas.AddChild(Ui.Texto("Anteriores", "Titulo"));
            foreach (var p in anteriores) _filas.AddChild(CrearFila(p, false));
        }
        if (pedidos.Count == 0)
            _filas.AddChild(Ui.Texto("Todavía no hiciste ningún pedido. Elegí lo que quieras en la carta y tocá «Agregar al pedido».", "Subtitulo", true));

        if (enCurso.Count > 0) { if (_reloj.IsStopped()) _reloj.Start(); }
        else _reloj.Stop();
    }

    private Control CrearFila(PedidoResumenDto p, bool enCurso)
    {
        var sucursal = _sucursales.FirstOrDefault(s => s.Id == p.SucursalId)?.Nombre;
        var variacion = p.Estado == "PENDIENTE" ? "InsigniaRosa" : TextosPedido.Insignia(p.Estado);
        var encabezado = Ui.Fila(8, Ui.Texto($"Pedido #{p.Numero}", "Subtitulo"),
            Ui.Insignia(p.Estado == "PENDIENTE" ? "Enviado" : TextosPedido.Estado(p.Estado), variacion),
            Ui.Insignia(TextosPedido.Canal(p.Canal), "InsigniaApagada"));
        var datos = Ui.Columna(4, encabezado);
        if (enCurso) datos.AddChild(Ui.Texto(TextosPedido.EstadoParaCliente(p.Estado, p.Canal), "", true));
        datos.AddChild(Ui.Texto((sucursal is null ? "" : sucursal + " · ") + $"{TextosPedido.Productos(p.CantidadItems)} · {Ui.Precio(p.Total)} · {Ui.Fecha(p.CreadoEn)}",
            "TextoSecundario", true));
        datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var ver = Ui.Boton("Ver", () => DetallePedido.Abrir(p.Id, () => _ = CargarAsync(false)), "BotonSecundario");
        ver.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var panel = new PanelContainer { ThemeTypeVariation = enCurso ? "Tarjeta" : "FilaLista" };
        panel.AddChild(Ui.Fila(10, datos, ver));
        return panel;
    }
}
