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
/// El salón: plano de mesas con su estado (libre, ocupada, cuenta pedida),
/// abrir una mesa y tomarle el pedido, sumar rondas, pedir la cuenta y
/// cerrarla. También carga pedidos de mostrador y, con permiso, configura
/// las mesas. Se actualiza solo cada 15 segundos.
/// </summary>
public partial class SeccionSalon : VBoxContainer
{
    private static readonly Color Carbon = new("#373536");
    private static readonly Color Rosa = new("#C075A2");
    private static readonly Color Lila = new("#E4D9E2");

    private OptionButton _sucursal = null!;
    private HFlowContainer _mesas = null!;
    private Label _resumen = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private int _consulta;

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _mesas = GetNode<HFlowContainer>("%Mesas");
        _resumen = GetNode<Label>("%Resumen");
        var mostrador = GetNode<Button>("%Mostrador");
        mostrador.Visible = Sesion.Instancia.Tiene("pedidos.crear");
        mostrador.Pressed += PedidoMostrador;
        var configurar = GetNode<Button>("%Configurar");
        configurar.Visible = Sesion.Instancia.Tiene("mesas.gestionar");
        configurar.Pressed += ConfigurarMesas;
        _sucursal.ItemSelected += indice =>
        {
            _sucursalId = SucursalesDeTrabajo.Ultima = _sucursales[(int)indice].Id;
            _ = CargarAsync(true);
        };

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
            Ui.Limpiar(_mesas);
            _mesas.AddChild(Ui.Texto("No tenés ninguna sucursal asignada. Pedile a un administrador que te asigne una.", "Subtitulo", true));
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
            Ui.Limpiar(_mesas);
            _mesas.AddChild(new Cargando());
        }
        var r = await new controlMesas().listar(sucursalId);
        if (consulta != _consulta || !IsInsideTree()) return;
        if (!r.Exito)
        {
            if (!mostrarCarga) return; // un fallo del refresco automático no borra lo que se ve
            Ui.Limpiar(_mesas);
            _mesas.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            return;
        }
        var mesas = r.Valor!.Where(m => m.Activa).ToList();
        Ui.Limpiar(_mesas);
        foreach (var m in mesas) _mesas.AddChild(CrearMesa(m));
        if (mesas.Count == 0)
            _mesas.AddChild(Ui.Texto(Sesion.Instancia.Tiene("mesas.gestionar")
                ? "Esta sucursal todavía no tiene mesas. Agregalas con «Configurar mesas»."
                : "Esta sucursal todavía no tiene mesas cargadas.", "Subtitulo", true));
        var libres = mesas.Count(m => m.Estado == "LIBRE");
        var cuenta = mesas.Count(m => m.Estado == "CUENTA_PEDIDA");
        _resumen.Text = $"{libres} libres · {mesas.Count - libres - cuenta} ocupadas · {cuenta} con la cuenta pedida · actualizado {DateTime.Now:HH:mm}";
    }

    private Control CrearMesa(MesaDto m)
    {
        var (fondo, borde, claro) = m.Estado switch
        {
            "OCUPADA" => (Rosa, Rosa, true),
            "CUENTA_PEDIDA" => (Carbon, Carbon, true),
            _ => (Apariencia.FondoTarjeta, Apariencia.Borde, false),
        };
        var boton = new Button { CustomMinimumSize = new Vector2(138, 124), FocusMode = FocusModeEnum.All, Name = $"Mesa{m.Numero}" };
        foreach (var (estado, factor) in new[] { ("normal", 0f), ("hover", 0.08f), ("pressed", 0.16f), ("focus", 0f) })
        {
            var sb = new StyleBoxFlat
            {
                BgColor = estado == "focus" ? Colors.Transparent : (claro ? fondo.Lightened(factor) : fondo.Darkened(factor)),
                BorderColor = estado == "focus" ? Rosa : borde,
                DrawCenter = estado != "focus",
            };
            sb.SetBorderWidthAll(estado == "focus" ? 3 : 2);
            sb.SetCornerRadiusAll(14);
            boton.AddThemeStyleboxOverride(estado, sb);
        }
        var columna = Ui.Columna(2);
        columna.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 10);
        columna.MouseFilter = MouseFilterEnum.Ignore;
        columna.Alignment = BoxContainer.AlignmentMode.Center;
        string Variacion(string normal) => claro ? (normal == "Subtitulo" ? "TituloSobreCarbon" : "TextoSobreCarbon") : normal;
        Label Linea(string texto, string variacion)
        {
            var l = Ui.Texto(texto, Variacion(variacion));
            l.HorizontalAlignment = HorizontalAlignment.Center;
            l.MouseFilter = MouseFilterEnum.Ignore;
            return l;
        }
        var titulo = Linea($"Mesa {m.Numero}", "Subtitulo");
        titulo.AddThemeFontSizeOverride("font_size", 20);
        columna.AddChild(titulo);
        if (m.Estado == "LIBRE")
        {
            columna.AddChild(Linea($"{m.Capacidad} lugares", "TextoSecundario"));
            columna.AddChild(Linea("Libre", "TextoSecundario"));
        }
        else
        {
            columna.AddChild(Linea(Ui.Precio(m.Total ?? 0), ""));
            var detalle = m.Estado == "CUENTA_PEDIDA" ? "Cuenta pedida" : m.AbiertaDesde is { } desde ? TextosPedido.Hace(desde) : "Ocupada";
            columna.AddChild(Linea(detalle, "TextoSecundario"));
            if (m.ItemsListos > 0) columna.AddChild(Linea(m.ItemsListos == 1 ? "1 listo para llevar" : $"{m.ItemsListos} listos para llevar", "Subtitulo"));
            else if (m.Pagado is > 0 && m.Pagado < m.Total) columna.AddChild(Linea($"Pagó {Ui.Precio(m.Pagado.Value)}", "TextoSecundario"));
        }
        boton.AddChild(columna);
        boton.TooltipText = m.Estado switch
        {
            "LIBRE" => $"Mesa {m.Numero} libre ({m.Capacidad} lugares). Tocá para abrirla.",
            _ => $"Mesa {m.Numero}: pedido #{m.PedidoNumero}" + (m.Comensales is { } c ? $", {c} personas" : "") + ". Tocá para ver el pedido.",
        };
        boton.Pressed += () =>
        {
            if (m.PedidoId is { } pedidoId) DetallePedido.Abrir(pedidoId, () => _ = CargarAsync(false));
            else AbrirMesa(m);
        };
        return boton;
    }

    private void AbrirMesa(MesaDto m)
    {
        if (!Sesion.Instancia.Tiene("pedidos.crear"))
        {
            Navegacion.Instancia.MostrarAviso("No tenés permiso para abrir mesas.", TipoAviso.Error);
            return;
        }
        var comensales = new SpinBox { MinValue = 1, MaxValue = 50, Value = m.Capacidad, CustomMinimumSize = new Vector2(120, 46) };
        var modal = Modal.Abrir($"Abrir la mesa {m.Numero}", Ui.Columna(12,
            Ui.Fila(12, Ui.Texto("¿Cuántas personas?", "EtiquetaCampo"), comensales),
            Ui.Texto($"La mesa tiene {m.Capacidad} lugares. Podés tomar el pedido ahora o abrirla y cargarlo después.", "TextoSecundario", true)), 480);
        var clave = Guid.NewGuid();
        var sucursalId = _sucursalId!.Value;

        async Task<Resultado<PedidoDto>> Crear(List<ItemElegido> items, int personas) =>
            await new controlPedidos().crear(new PeticionPedidoLocal(SucursalId: sucursalId, Canal: "SALON", MesaId: m.Id, Comensales: personas, NombreCliente: null, Notas: null, Items: items.Select(i => i.ParaPeticion()).ToList(), ClaveIdempotencia: clave));

        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Abrir sin productos", async () =>
        {
            var r = await Crear([], (int)comensales.Value);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"Mesa {m.Numero} abierta.", TipoAviso.Exito);
            await CargarAsync(false);
        }, "BotonSecundario");
        modal.AgregarBoton("Tomar pedido", () =>
        {
            var personas = (int)comensales.Value;
            modal.Cerrar();
            SelectorProductos.Abrir($"Mesa {m.Numero} · {personas} {(personas == 1 ? "persona" : "personas")}", sucursalId, "Abrir mesa y enviar",
                async elegidos =>
                {
                    var r = await Crear(elegidos, personas);
                    if (!r.Exito) return SelectorProductos.MensajeDe(r.Error!);
                    Navegacion.Instancia.MostrarAviso($"Mesa {m.Numero} abierta con {TextosPedido.Productos(elegidos.Sum(e => e.Cantidad))}.", TipoAviso.Exito);
                    if (IsInsideTree()) await CargarAsync(false);
                    return null;
                });
        });
    }

    private void PedidoMostrador()
    {
        if (_sucursalId is not { } sucursalId) return;
        var (cNombre, nombre, _) = Ui.Campo("Nombre del cliente (opcional)", "Para llamarlo cuando esté listo");
        nombre.MaxLength = 80;
        var (cNotas, notas, _) = Ui.Campo("Notas (opcional)");
        notas.MaxLength = 300;
        var clave = Guid.NewGuid();
        SelectorProductos.Abrir("Pedido de mostrador", sucursalId, "Cargar pedido", async elegidos =>
        {
            var r = await new controlPedidos().crear(new PeticionPedidoLocal(SucursalId: sucursalId, Canal: "MOSTRADOR", MesaId: null, Comensales: null, NombreCliente: string.IsNullOrWhiteSpace(nombre.Text) ? null : nombre.Text.Trim(), Notas: string.IsNullOrWhiteSpace(notas.Text) ? null : notas.Text.Trim(), Items: elegidos.Select(i => i.ParaPeticion()).ToList(), ClaveIdempotencia: clave));
            if (!r.Exito) return SelectorProductos.MensajeDe(r.Error!);
            Navegacion.Instancia.MostrarAviso($"Pedido de mostrador #{r.Valor!.Numero} cargado ({Ui.Precio(r.Valor.Total)}).", TipoAviso.Exito);
            return null;
        }, Ui.Fila(12, cNombre, cNotas));
    }

    // =================================================================
    // Configuración de mesas
    // =================================================================

    private void ConfigurarMesas()
    {
        if (_sucursalId is not { } sucursalId) return;
        var contenido = Ui.Columna(14);
        var modal = Modal.Abrir("Configurar mesas", contenido, 620);
        modal.AgregarBoton("Listo", modal.Cerrar);
        modal.AlCerrar += () => { if (IsInsideTree()) _ = CargarAsync(false); };

        SpinBox Numero(int valor, int min = 1, int max = 9999) =>
            new() { MinValue = min, MaxValue = max, Value = valor, CustomMinimumSize = new Vector2(110, 46) };

        var desde = Numero(1);
        var hasta = Numero(10);
        var capacidad = Numero(4, 1, 50);
        var lista = Ui.Columna(6);

        void Dibujar(IReadOnlyList<MesaDto> mesas)
        {
            Ui.Limpiar(lista);
            var siguiente = mesas.Count == 0 ? 1 : mesas.Max(x => x.Numero) + 1;
            desde.Value = siguiente;
            hasta.Value = Math.Min(9999, siguiente + 9);
            if (mesas.Count == 0) lista.AddChild(Ui.Texto("Todavía no hay mesas.", "TextoSecundario"));
            foreach (var m in mesas)
            {
                var cap = Numero(m.Capacidad, 1, 50);
                var activa = new CheckBox { Text = "En uso", ButtonPressed = m.Activa };
                var guardar = Ui.Boton("Guardar", () => { }, "BotonSecundario");
                guardar.Disabled = true;
                var mesa = m;
                void Marcar() => guardar.Disabled = (int)cap.Value == mesa.Capacidad && activa.ButtonPressed == mesa.Activa;
                cap.ValueChanged += _ => Marcar();
                activa.Toggled += _ => Marcar();
                guardar.Pressed += async () =>
                {
                    guardar.Disabled = true;
                    var r = await new controlMesas().actualizar(mesa.Id, new PeticionMesa(SucursalId: null, Numero: mesa.Numero, Capacidad: (int)cap.Value, Activa: activa.ButtonPressed));
                    if (!IsInstanceValid(modal)) return;
                    if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); Marcar(); return; }
                    modal.OcultarError();
                    mesa = r.Valor!;
                    Navegacion.Instancia.MostrarAviso($"Mesa {mesa.Numero} guardada.", TipoAviso.Exito);
                };
                var etiqueta = Ui.Texto($"Mesa {m.Numero}", "Subtitulo");
                etiqueta.CustomMinimumSize = new Vector2(110, 0);
                var fila = Ui.Fila(12, etiqueta, Ui.Texto("Lugares", "EtiquetaCampo"), cap, activa, Ui.Espaciador(), guardar);
                foreach (var hijo in fila.GetChildren().OfType<Control>()) hijo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                if (m.Estado != "LIBRE") fila.AddChild(Ui.Insignia("Ocupada", "InsigniaRosa"));
                var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                panel.AddChild(fila);
                lista.AddChild(panel);
            }
        }

        async Task Recargar()
        {
            var r = await new controlMesas().listar(sucursalId);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(r.Error!.Mensaje); return; }
            Dibujar(r.Valor!);
        }

        var agregar = Ui.Boton("Agregar mesas", async () =>
        {
            var r = await new controlMesas().crearLote(new PeticionMesasLote(SucursalId: sucursalId, Desde: (int)desde.Value, Hasta: (int)hasta.Value, Capacidad: (int)capacidad.Value));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); return; }
            modal.OcultarError();
            Navegacion.Instancia.MostrarAviso("Mesas agregadas (las que ya existían quedaron como estaban).", TipoAviso.Exito);
            Dibujar(r.Valor!);
        });

        var alta = new HFlowContainer();
        alta.AddThemeConstantOverride("h_separation", 12);
        alta.AddThemeConstantOverride("v_separation", 8);
        alta.AddChild(Ui.Fila(8, Ui.Texto("De la", "EtiquetaCampo"), desde));
        alta.AddChild(Ui.Fila(8, Ui.Texto("a la", "EtiquetaCampo"), hasta));
        alta.AddChild(Ui.Fila(8, Ui.Texto("de", "EtiquetaCampo"), capacidad, Ui.Texto("lugares", "EtiquetaCampo")));
        alta.AddChild(agregar);
        contenido.AddChild(Ui.Columna(8, Ui.Texto("Agregar mesas", "Subtitulo"), alta,
            Ui.Texto("Una mesa que no se usa más se desmarca «En uso» (no se borra, para no perder su historia).", "TextoSecundario", true)));
        contenido.AddChild(new HSeparator());
        contenido.AddChild(Ui.Texto("Mesas de la sucursal", "Subtitulo"));
        contenido.AddChild(lista);
        lista.AddChild(new Cargando());
        _ = Recargar();
    }
}
