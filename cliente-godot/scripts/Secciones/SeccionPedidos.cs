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
/// Tablero de pedidos de la sucursal: los que llegan de la app para aceptar
/// o rechazar, y los que están en curso (mostrador, retiro, delivery y
/// mesas), con un botón para pasarlos al siguiente estado. Se actualiza
/// cada 15 segundos y avisa cuando llega un pedido nuevo.
/// </summary>
public partial class SeccionPedidos : VBoxContainer
{
    /// <summary>Filtro de la lista: activos, canal y estado (null = sin filtrar por eso).</summary>
    private sealed record Filtro(string Nombre, bool? Activos, string? Canal, string? Estado = null);

    private static readonly Filtro[] Filtros =
    [
        new("En curso", true, null),
        new("Por aceptar", null, null, "PENDIENTE"),
        new("Mostrador", true, "MOSTRADOR"),
        new("Para retirar", true, "RETIRO"),
        new("Delivery", true, "DELIVERY"),
        new("Mesas", true, "SALON"),
        new("Todos (recientes)", false, null),
    ];

    private OptionButton _sucursal = null!;
    private HFlowContainer _filtros = null!;
    private VBoxContainer _filas = null!;
    private Label _actualizado = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private Filtro _filtro = Filtros[0];
    private int _consulta;
    private HashSet<long>? _pendientesVistos;

    private static bool Gestiona => Sesion.Instancia.Tiene("pedidos.gestionar");

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _filtros = GetNode<HFlowContainer>("%Filtros");
        _filas = GetNode<VBoxContainer>("%Filas");
        _actualizado = GetNode<Label>("%Actualizado");
        _sucursal.ItemSelected += indice =>
        {
            _sucursalId = SucursalesDeTrabajo.Ultima = _sucursales[(int)indice].Id;
            _pendientesVistos = null;
            _ = CargarAsync(true);
        };
        var grupo = new ButtonGroup();
        foreach (var f in Filtros)
        {
            var b = new Button { Text = f.Nombre, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = f == _filtro };
            var filtro = f;
            b.Pressed += () => { _filtro = filtro; _ = CargarAsync(true); };
            _filtros.AddChild(b);
        }
        var reloj = new Timer { WaitTime = 15, Autostart = true };
        reloj.Timeout += () => { if (_sucursalId is not null) _ = CargarAsync(false); };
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
            _filas.AddChild(Ui.Texto("No tenés ninguna sucursal asignada.", "Subtitulo", true));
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
            Ui.Limpiar(_filas);
            _filas.AddChild(new Cargando());
        }
        // Los pendientes se consultan siempre, para avisar aunque se esté mirando otro filtro.
        var rPendientes = await new controlPedidos().listar(sucursalId, null, null, "PENDIENTE", null, 100);
        var r = _filtro.Estado == "PENDIENTE" ? rPendientes
            : await new controlPedidos().listar(sucursalId, _filtro.Activos, _filtro.Canal, _filtro.Estado, null, 100);
        if (consulta != _consulta || !IsInsideTree()) return;
        if (!r.Exito)
        {
            if (!mostrarCarga) return;
            Ui.Limpiar(_filas);
            _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            return;
        }
        AvisarNuevos(rPendientes.Valor?.Elementos ?? []);

        Ui.Limpiar(_filas);
        // Primero lo que hay que aceptar; después, lo más viejo primero (lo que más espera).
        var pedidos = r.Valor!.Elementos
            .OrderByDescending(p => p.Estado == "PENDIENTE")
            .ThenBy(p => TextosPedido.EsFinal(p.Estado))
            .ThenBy(p => TextosPedido.EsFinal(p.Estado) ? -p.CreadoEn.Ticks : p.CreadoEn.Ticks)
            .ToList();
        foreach (var p in pedidos) _filas.AddChild(CrearFila(p));
        if (pedidos.Count == 0)
            _filas.AddChild(Ui.Texto(_filtro == Filtros[1] ? "No hay pedidos esperando que los acepten." : "No hay pedidos para mostrar.", "Subtitulo", true));
        var porAceptar = rPendientes.Valor?.Total ?? 0;
        _actualizado.Text = (porAceptar > 0 ? $"{porAceptar} por aceptar · " : "") + $"Actualizado a las {DateTime.Now:HH:mm:ss}. Se actualiza solo cada 15 segundos.";
    }

    private void AvisarNuevos(IReadOnlyList<PedidoResumenDto> pendientes)
    {
        var ids = pendientes.Select(p => p.Id).ToHashSet();
        if (_pendientesVistos is not null)
        {
            var nuevos = pendientes.Where(p => !_pendientesVistos.Contains(p.Id)).ToList();
            if (nuevos.Count == 1)
                Navegacion.Instancia.MostrarAviso($"Llegó un pedido nuevo para aceptar: #{nuevos[0].Numero} ({TextosPedido.Canal(nuevos[0].Canal).ToLowerInvariant()}).");
            else if (nuevos.Count > 1)
                Navegacion.Instancia.MostrarAviso($"Llegaron {nuevos.Count} pedidos nuevos para aceptar.");
        }
        _pendientesVistos = ids;
    }

    private Control CrearFila(PedidoResumenDto p)
    {
        var encabezado = Ui.Fila(8, Ui.Texto($"#{p.Numero}", "Subtitulo"),
            Ui.Insignia(TextosPedido.Estado(p.Estado), TextosPedido.Insignia(p.Estado)),
            Ui.Insignia(TextosPedido.Canal(p.Canal), "InsigniaApagada"));
        var quien = p.Canal == "SALON" && p.MesaNumero is { } mesa ? $"Mesa {mesa}" : p.Nombre ?? "Sin nombre";
        var datos = Ui.Columna(4, encabezado,
            Ui.Texto($"{quien} · {TextosPedido.Productos(p.CantidadItems)} · {Ui.Precio(p.Total)}"
                     + (TextosPedido.EsFinal(p.Estado) || p.Estado == "PENDIENTE" ? "" : p.Saldo <= 0 ? " · pagado" : p.Pagado > 0 ? $" · falta {Ui.Precio(p.Saldo)}" : " · sin cobrar"),
                "", true),
            Ui.Texto($"Entró {TextosPedido.Hace(p.CreadoEn)}" + (p.ActualizadoEn > p.CreadoEn.AddSeconds(5) && !TextosPedido.EsFinal(p.Estado)
                ? $" · último cambio {TextosPedido.Hace(p.ActualizadoEn)}" : ""), "TextoSecundario", true));
        datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var fila = Ui.Fila(10, datos);
        if (Gestiona && p.Estado == "PENDIENTE")
        {
            fila.AddChild(Ui.Boton("Rechazar", async () =>
            {
                var motivo = await Modal.PedirTextoAsync($"Rechazar el pedido #{p.Numero}",
                    "Le avisamos al cliente que el local no pudo tomarlo, con este motivo.", "Motivo", "Rechazar", peligrosa: true,
                    placeholder: "Nos quedamos sin stock");
                if (motivo is not null) await CambiarAsync(p, "RECHAZADO", motivo);
            }, "BotonPeligro"));
            fila.AddChild(Ui.Boton("Aceptar", () => _ = CambiarAsync(p, "CONFIRMADO", null)));
        }
        else if (Gestiona && p.Canal != "SALON" && TextosPedido.Siguiente(p.Canal, p.Estado) is { } siguiente)
        {
            // Para entregar tiene que estar cobrado: primero se cobra.
            if (siguiente == "ENTREGADO" && p.Saldo > 0)
            {
                if (Sesion.Instancia.Tiene("caja.operar"))
                    fila.AddChild(Ui.Boton($"Cobrar {Ui.Precio(p.Saldo)}", () => VentanaCobro.Abrir(p.Id, p.SucursalId, () => _ = CargarAsync(false))));
            }
            else
            {
                fila.AddChild(Ui.Boton(TextosPedido.Accion(siguiente, p.Canal), () => _ = CambiarAsync(p, siguiente, null)));
            }
        }
        fila.AddChild(Ui.Boton("Ver", () => DetallePedido.Abrir(p.Id, () => _ = CargarAsync(false)), "BotonSecundario"));
        foreach (var hijo in fila.GetChildren().OfType<Button>()) hijo.SizeFlagsVertical = SizeFlags.ShrinkCenter;

        var panel = new PanelContainer { ThemeTypeVariation = p.Estado == "PENDIENTE" ? "Tarjeta" : "FilaLista" };
        panel.AddChild(fila);
        return panel;
    }

    private async Task CambiarAsync(PedidoResumenDto p, string estado, string? motivo)
    {
        var r = await new controlPedidos().cambiarEstado(p.Id, new PeticionCambioEstadoPedido(Estado: estado, Motivo: motivo));
        if (!IsInsideTree()) return;
        if (!r.Exito) Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error);
        else Navegacion.Instancia.MostrarAviso($"Pedido #{p.Numero}: {TextosPedido.Estado(estado).ToLowerInvariant()}.", TipoAviso.Exito);
        await CargarAsync(false);
    }
}
