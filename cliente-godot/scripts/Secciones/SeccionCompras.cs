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
/// Compras y proveedores. El gerente arma la orden (puede partir de la
/// sugerencia: lo que está en el mínimo), la envía a aprobación y el
/// encargado de la sucursal la aprueba o la rechaza con motivo. Cuando llega
/// la mercadería se registra lo recibido, con precio y vencimiento, y entra
/// al stock.
/// </summary>
public partial class SeccionCompras : VBoxContainer
{
    private OptionButton _sucursal = null!;
    private HBoxContainer _pestanas = null!;
    private HFlowContainer _barra = null!;
    private Label _ayuda = null!;
    private VBoxContainer _filas = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private bool _verProveedores;
    private string? _estado;
    private int _consulta;

    private static bool Gestiona => Sesion.Instancia.Tiene("compras.gestionar");
    private static bool GestionaProveedores => Sesion.Instancia.Tiene("proveedores.gestionar");

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _pestanas = GetNode<HBoxContainer>("%Pestanas");
        _barra = GetNode<HFlowContainer>("%Barra");
        _ayuda = GetNode<Label>("%Ayuda");
        _filas = GetNode<VBoxContainer>("%Filas");
        _sucursal.ItemSelected += indice =>
        {
            _sucursalId = SucursalesDeTrabajo.Ultima = _sucursales[(int)indice].Id;
            _ = CargarAsync();
        };
        var grupo = new ButtonGroup();
        foreach (var (prov, texto) in new[] { (false, "Órdenes de compra"), (true, "Proveedores") })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = prov == _verProveedores };
            var p = prov;
            b.Pressed += () => { _verProveedores = p; _ = CargarAsync(); };
            _pestanas.AddChild(b);
        }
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
        await CargarAsync();
    }

    private async Task CargarAsync()
    {
        if (_sucursalId is not { } sucursalId) return;
        var consulta = ++_consulta;
        Ui.Limpiar(_barra);
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        if (_verProveedores)
        {
            var r = await new controlCompras().proveedores();
            if (consulta != _consulta || !IsInsideTree()) return;
            Ui.Limpiar(_filas);
            if (!r.Exito) { _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
            DibujarProveedores(r.Valor!);
            return;
        }
        var ro = await new controlCompras().ordenes(sucursalId, _estado);
        if (consulta != _consulta || !IsInsideTree()) return;
        Ui.Limpiar(_filas);
        if (!ro.Exito) { _filas.AddChild(Ui.AvisoError(ro.Error!.Mensaje)); return; }
        DibujarOrdenes(ro.Valor!);
    }

    private static PanelContainer Panel(Control contenido, string variacion = "FilaLista")
    {
        var p = new PanelContainer { ThemeTypeVariation = variacion };
        p.AddChild(contenido);
        return p;
    }

    public static string NombreEstado(string estado) => estado switch
    {
        "BORRADOR" => "Borrador",
        "PENDIENTE" => "Esperando aprobación",
        "APROBADA" => "Aprobada",
        "RECHAZADA" => "Rechazada",
        "RECIBIDA_PARCIAL" => "Recibida en parte",
        "RECIBIDA" => "Recibida",
        "CANCELADA" => "Cancelada",
        _ => estado,
    };

    private static string VariacionEstado(string estado) => estado switch
    {
        "PENDIENTE" => "InsigniaRosa",
        "RECHAZADA" or "CANCELADA" => "InsigniaError",
        "RECIBIDA" or "BORRADOR" => "InsigniaApagada",
        _ => "Insignia",
    };

    // =================================================================
    // Órdenes
    // =================================================================

    private void DibujarOrdenes(IReadOnlyList<OrdenCompraResumenDto> ordenes)
    {
        _ayuda.Text = "El gerente arma la orden y la envía a aprobación; la aprueba el encargado de la sucursal. Cuando llega la mercadería, «Recibir» la suma al stock.";
        if (Gestiona)
        {
            _barra.AddChild(Ui.Boton("Nueva orden", () => _ = EditarOrdenAsync(null)));
        }
        var grupo = new ButtonGroup();
        foreach (var (estado, texto) in new[] { ((string?)null, "Todas"), ("PENDIENTE", "Por aprobar"), ("APROBADA", "Por recibir"), ("BORRADOR", "Borradores") })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = estado == _estado };
            var e = estado;
            b.Pressed += () => { _estado = e; _ = CargarAsync(); };
            _barra.AddChild(b);
        }
        if (ordenes.Count == 0)
            _filas.AddChild(Ui.Texto(_estado is null ? "Todavía no hay órdenes de compra." : "No hay órdenes en ese estado.", "Subtitulo", true));
        foreach (var o in ordenes)
        {
            var datos = Ui.Columna(2,
                Ui.Fila(8, Ui.Texto($"Orden #{o.Id} · {o.Proveedor}", "Subtitulo"), Ui.Insignia(NombreEstado(o.Estado), VariacionEstado(o.Estado))),
                Ui.Texto($"{o.CantidadLineas} {(o.CantidadLineas == 1 ? "insumo" : "insumos")} · {Ui.Precio(o.TotalEstimado)} estimado · "
                         + $"la armó {o.CreadoPor} el {Ui.Fecha(o.CreadoEn, false)}", "TextoSecundario", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var orden = o;
            var ver = Ui.Boton("Ver", () => AbrirOrden(orden.Id), "BotonSecundario");
            ver.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _filas.AddChild(Panel(Ui.Fila(10, datos, ver), o.Estado == "PENDIENTE" ? "Tarjeta" : "FilaLista"));
        }
    }

    private void AbrirOrden(long id)
    {
        var contenido = Ui.Columna(12);
        var modal = Modal.Abrir("Orden de compra", contenido, 680);
        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        var cambio = false;
        modal.AlCerrar += () => { if (cambio && IsInsideTree()) _ = CargarAsync(); };

        async Task Cargar()
        {
            Ui.Limpiar(contenido);
            contenido.AddChild(new Cargando());
            var r = await new controlCompras().orden(id);
            if (!IsInstanceValid(modal)) return;
            Ui.Limpiar(contenido);
            if (!r.Exito) { contenido.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
            Dibujar(r.Valor!);
        }

        void Aplicar(Resultado<OrdenCompraDto> r, string aviso)
        {
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); return; }
            modal.OcultarError();
            cambio = true;
            Navegacion.Instancia.MostrarAviso(aviso, TipoAviso.Exito);
            Ui.Limpiar(contenido);
            Dibujar(r.Valor!);
        }

        void Dibujar(OrdenCompraDto o)
        {
            contenido.AddChild(Ui.Columna(6,
                Ui.Fila(8, Ui.Texto($"Orden #{o.Id} · {o.Proveedor}", "Titulo", true), Ui.Insignia(NombreEstado(o.Estado), VariacionEstado(o.Estado))),
                Ui.Texto(o.Sucursal + (o.ProveedorContacto is { } c ? $" · {c}" : ""), "TextoSecundario", true)));
            var info = Ui.Columna(2, Ui.Texto($"La armó {o.CreadoPor} el {Ui.Fecha(o.CreadoEn)}", "", true));
            if (o.EnviadaEn is { } env) info.AddChild(Ui.Texto($"Enviada a aprobación el {Ui.Fecha(env)}", "", true));
            if (o.AprobadoPor is { } ap)
                info.AddChild(Ui.Texto($"{(o.Estado == "RECHAZADA" ? "La rechazó" : "La aprobó")} {ap} el {Ui.Fecha(o.AprobadoEn)}", "", true));
            if (o.MotivoRechazo is { } m) info.AddChild(Ui.Texto($"Motivo: {m}", "TextoError", true));
            if (o.Notas is { } n) info.AddChild(Ui.Texto($"Notas: {n}", "", true));
            contenido.AddChild(info);

            var lineas = Ui.Columna(6);
            foreach (var l in o.Lineas)
            {
                var recibido = l.Recibido > 0 ? $" · llegó {Ui.Cantidad(l.Recibido, l.Unidad)}" : "";
                var col = Ui.Columna(2, Ui.Texto(l.Insumo, "", true),
                    Ui.Texto($"{Ui.Cantidad(l.Cantidad, l.Unidad)} × {Ui.Precio(l.PrecioUnitario)} por {Ui.Unidad(l.Unidad)}{recibido}", "TextoSecundario", true));
                col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                lineas.AddChild(Panel(Ui.Fila(8, col, Ui.Texto(Ui.Precio(l.Subtotal), "")), "FilaLista"));
            }
            contenido.AddChild(lineas);
            contenido.AddChild(Ui.Texto($"Total estimado: {Ui.Precio(o.TotalEstimado)}", "Titulo"));

            var acciones = new HFlowContainer();
            acciones.AddThemeConstantOverride("h_separation", 10);
            acciones.AddThemeConstantOverride("v_separation", 10);
            var a = o.AccionesPosibles;
            if (a.Contains("APROBAR"))
                acciones.AddChild(Ui.Boton("Aprobar", async () =>
                    Aplicar(await new controlCompras().aprobar(o.Id), $"Orden #{o.Id} aprobada.")));
            if (a.Contains("RECHAZAR"))
                acciones.AddChild(Ui.Boton("Rechazar", async () =>
                {
                    var motivo = await Modal.PedirTextoAsync($"Rechazar la orden #{o.Id}", "Vuelve a quien la armó para que la corrija.", "Motivo", "Rechazar",
                        peligrosa: true, placeholder: "Es demasiada cantidad");
                    if (motivo is null) return;
                    Aplicar(await new controlCompras().rechazar(o.Id, new PeticionMotivo(Motivo: motivo)), $"Orden #{o.Id} rechazada.");
                }, "BotonPeligro"));
            if (a.Contains("RECIBIR"))
                acciones.AddChild(Ui.Boton("Recibir mercadería", () => Recibir(o, r => Aplicar(r, "Mercadería registrada: ya está en el stock."))));
            if (a.Contains("ENVIAR"))
                acciones.AddChild(Ui.Boton("Enviar a aprobación", async () =>
                    Aplicar(await new controlCompras().enviar(o.Id),
                        $"Orden #{o.Id} enviada: la tiene que aprobar el encargado.")));
            if (a.Contains("EDITAR"))
                acciones.AddChild(Ui.Boton("Editar", () => { modal.Cerrar(); _ = EditarOrdenAsync(o); }, "BotonSecundario"));
            if (a.Contains("CANCELAR"))
                acciones.AddChild(Ui.Boton("Cancelar orden", async () =>
                {
                    var motivo = await Modal.PedirTextoAsync($"Cancelar la orden #{o.Id}", "La orden queda cancelada (no se borra).", "Motivo", "Cancelar orden",
                        peligrosa: true, placeholder: "Cambiamos de proveedor");
                    if (motivo is null) return;
                    Aplicar(await new controlCompras().cancelar(o.Id, new PeticionMotivo(Motivo: motivo)), $"Orden #{o.Id} cancelada.");
                }, "BotonPeligro"));
            if (o.Estado == "PENDIENTE" && !a.Contains("APROBAR"))
                contenido.AddChild(Ui.Texto("La aprueba el encargado de la sucursal (quien la armó no puede aprobarla).", "TextoSecundario", true));
            if (acciones.GetChildCount() > 0) contenido.AddChild(acciones);
        }

        _ = Cargar();
    }

    private void Recibir(OrdenCompraDto o, Action<Resultado<OrdenCompraDto>> alTerminar)
    {
        var filas = Ui.Columna(8);
        var campos = new List<(LineaOrdenDto Linea, LineEdit Cantidad, LineEdit Precio, LineEdit Vence)>();
        foreach (var l in o.Lineas)
        {
            var falta = Math.Max(0, l.Cantidad - l.Recibido);
            var (cCant, cantidad, _) = Ui.Campo($"Llegó (en {Ui.Unidad(l.Unidad)})");
            cantidad.Text = Ui.NumeroEditable(falta);
            var (cPrecio, precio, _) = Ui.Campo($"Precio por {Ui.Unidad(l.Unidad)}");
            precio.Text = Ui.NumeroEditable(l.PrecioUnitario);
            var (cVence, vence, _) = Ui.Campo("Vence (opcional)", "dd/mm/aaaa");
            cCant.CustomMinimumSize = cPrecio.CustomMinimumSize = cVence.CustomMinimumSize = new Vector2(160, 0);
            var flujo = new HFlowContainer();
            flujo.AddThemeConstantOverride("h_separation", 10);
            flujo.AddChild(cCant);
            flujo.AddChild(cPrecio);
            flujo.AddChild(cVence);
            filas.AddChild(Panel(Ui.Columna(6, Ui.Texto($"{l.Insumo} · pedido {Ui.Cantidad(l.Cantidad, l.Unidad)}"
                                                         + (l.Recibido > 0 ? $", ya llegó {Ui.Cantidad(l.Recibido, l.Unidad)}" : ""), "Subtitulo", true), flujo)));
            campos.Add((l, cantidad, precio, vence));
        }
        var finalizar = new CheckBox { Text = "No va a llegar nada más (dar la orden por recibida)" };
        var modal = Modal.Abrir($"Recibir orden #{o.Id}", Ui.Columna(12,
            Ui.Texto("Revisá lo que llegó de verdad. Lo recibido entra al stock y actualiza el costo del insumo.", "", true), filas, finalizar), 720);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Registrar", async () =>
        {
            modal.OcultarError();
            var lineas = new List<PeticionLineaRecepcion>();
            foreach (var (l, cantidad, precio, vence) in campos)
            {
                if (!Ui.LeerPrecio(cantidad.Text.Trim().Length == 0 ? "0" : cantidad.Text, out var c) || !Ui.LeerPrecio(precio.Text, out var p))
                {
                    modal.MostrarError($"{l.Insumo}: revisá la cantidad y el precio.");
                    return;
                }
                if (!Ui.LeerFecha(vence.Text, out var fecha)) { modal.MostrarError($"{l.Insumo}: escribí el vencimiento como 25/12/2026."); return; }
                lineas.Add(new PeticionLineaRecepcion(LineaId: l.Id, Cantidad: c, PrecioUnitario: p, VenceEn: fecha));
            }
            var r = await new controlCompras().recibir(o.Id, new PeticionRecepcion(Lineas: lineas, Finalizar: finalizar.ButtonPressed));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); return; }
            modal.Cerrar();
            alTerminar(r);
        });
    }

    private async Task EditarOrdenAsync(OrdenCompraDto? orden)
    {
        if (_sucursalId is not { } sucursalId) return;
        var rProv = await new controlCompras().proveedores();
        var rIns = await new controlInventario().existencias(sucursalId);
        if (!IsInsideTree()) return;
        var proveedores = (rProv.Valor ?? []).Where(p => p.Activo || p.Id == orden?.ProveedorId).ToList();
        if (proveedores.Count == 0)
        {
            var m = Modal.Abrir("Primero, un proveedor", Ui.Texto("Para armar una orden de compra hace falta al menos un proveedor. Cargalo en la pestaña «Proveedores».", "", true), 460);
            m.AgregarBoton("Entendido", m.Cerrar);
            return;
        }
        var insumos = (rIns.Valor ?? []).Where(e => e.Activo).OrderBy(e => e.Nombre).ToList();

        var proveedor = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        for (var i = 0; i < proveedores.Count; i++)
        {
            proveedor.AddItem(proveedores[i].Nombre, i);
            if (proveedores[i].Id == orden?.ProveedorId) proveedor.Select(i);
        }
        var (cNotas, notas, eNotas) = Ui.Campo("Notas para el proveedor (opcional)", "Entregar a la mañana");
        notas.Text = orden?.Notas ?? "";
        notas.MaxLength = 300;
        var filas = Ui.Columna(8);
        var total = Ui.Texto("", "Subtitulo");
        var lineas = new List<(OptionButton Insumo, LineEdit Cantidad, LineEdit Precio, Label Unidad, Control Fila)>();

        void Recalcular()
        {
            decimal suma = 0;
            foreach (var (_, c, p, _, _) in lineas)
                if (Ui.LeerPrecio(c.Text, out var vc) && Ui.LeerPrecio(p.Text, out var vp)) suma += decimal.Round(vc * vp, 2);
            total.Text = $"Total estimado: {Ui.Precio(suma)}";
        }

        void Agregar(long? insumoId, decimal? cantidadInicial, decimal? precioInicial)
        {
            var insumo = new OptionButton { CustomMinimumSize = new Vector2(260, 46), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            foreach (var x in insumos) insumo.AddItem(x.Nombre);
            insumo.Select(insumoId is { } id ? Math.Max(0, insumos.FindIndex(x => x.InsumoId == id)) : 0);
            var cantidad = new LineEdit { CustomMinimumSize = new Vector2(100, 46), PlaceholderText = "Cantidad",
                Text = cantidadInicial is { } ci ? Ui.NumeroEditable(ci) : "" };
            var unidad = Ui.Texto("", "TextoSecundario");
            var precio = new LineEdit { CustomMinimumSize = new Vector2(100, 46), PlaceholderText = "Precio" };
            var quitar = Ui.Boton("Quitar", () => { }, "BotonEnlace");
            var fila = new HFlowContainer();
            fila.AddThemeConstantOverride("h_separation", 8);
            fila.AddChild(insumo);
            fila.AddChild(Ui.Fila(6, cantidad, unidad));
            fila.AddChild(Ui.Fila(6, Ui.Texto("a $", "EtiquetaCampo"), precio));
            fila.AddChild(quitar);
            void AlCambiarInsumo(bool ponerPrecio)
            {
                var x = insumos[Math.Max(0, insumo.Selected)];
                unidad.Text = $"{Ui.Unidad(x.Unidad)} (hay {Ui.Cantidad(x.Cantidad, x.Unidad)})";
                if (ponerPrecio) precio.Text = x.CostoUnitario is { } c ? Ui.NumeroEditable(c) : "";
                Recalcular();
            }
            precio.Text = precioInicial is { } pi ? Ui.NumeroEditable(pi) : "";
            insumo.ItemSelected += _ => AlCambiarInsumo(true);
            cantidad.TextChanged += _ => Recalcular();
            precio.TextChanged += _ => Recalcular();
            AlCambiarInsumo(precioInicial is null);
            var panel = Panel(fila);
            var entrada = (insumo, cantidad, precio, unidad, (Control)panel);
            quitar.Pressed += () => { lineas.Remove(entrada); panel.QueueFree(); Recalcular(); };
            lineas.Add(entrada);
            filas.AddChild(panel);
        }

        foreach (var l in orden?.Lineas ?? []) Agregar(l.InsumoId, l.Cantidad, l.PrecioUnitario);
        var agregar = Ui.Boton("Agregar insumo", () => Agregar(null, null, null), "BotonSecundario");
        var sugerir = Ui.Boton("Sumar lo que está en el mínimo", async () =>
        {
            var r = await new controlCompras().sugerencia(sucursalId);
            if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
            var ya = lineas.Select(l => insumos[l.Insumo.Selected].InsumoId).ToHashSet();
            var nuevas = r.Valor!.Where(s => !ya.Contains(s.InsumoId)).ToList();
            foreach (var s in nuevas) Agregar(s.InsumoId, s.Sugerido, s.CostoUnitario);
            Navegacion.Instancia.MostrarAviso(nuevas.Count == 0 ? "No hay nada más en el mínimo." : $"Se sumaron {nuevas.Count} insumos con la cantidad sugerida.");
        }, "BotonSecundario");
        var botones = new HFlowContainer();
        botones.AddThemeConstantOverride("h_separation", 10);
        botones.AddChild(agregar);
        botones.AddChild(sugerir);
        var contenido = Ui.Columna(12, Ui.Columna(6, Ui.Texto("Proveedor", "EtiquetaCampo"), proveedor), cNotas,
            Ui.Texto("Insumos (cantidades en g, ml o unidades; el precio es por esa unidad)", "EtiquetaCampo"), filas, botones, total);
        var modal = Modal.Abrir(orden is null ? "Nueva orden de compra" : $"Editar orden #{orden.Id}", contenido, 800);
        Recalcular();
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("notas", notas, eNotas);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar borrador", async () =>
        {
            formulario.Limpiar();
            var cuerpoLineas = new List<PeticionLineaOrden>();
            foreach (var (ins, c, p, _, _) in lineas)
            {
                var x = insumos[ins.Selected];
                if (!Ui.LeerPrecio(c.Text, out var vc)) { formulario.MostrarGeneral($"{x.Nombre}: falta la cantidad."); return; }
                decimal? vp = null;
                if (p.Text.Trim().Length > 0)
                {
                    if (!Ui.LeerPrecio(p.Text, out var v)) { formulario.MostrarGeneral($"{x.Nombre}: el precio no es un número."); return; }
                    vp = v;
                }
                cuerpoLineas.Add(new PeticionLineaOrden(InsumoId: x.InsumoId, Cantidad: vc, PrecioUnitario: vp));
            }
            var cuerpo = new PeticionOrdenCompra(SucursalId: sucursalId, ProveedorId: proveedores[Math.Max(0, proveedor.Selected)].Id, Notas: string.IsNullOrWhiteSpace(notas.Text) ? null : notas.Text.Trim(), Lineas: cuerpoLineas);
            var r = orden is null
                ? await new controlCompras().crear(cuerpo)
                : await new controlCompras().actualizar(orden.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"Orden #{r.Valor!.Id} guardada como borrador. Enviala a aprobación cuando esté lista.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
            AbrirOrden(r.Valor.Id);
        });
    }

    // =================================================================
    // Proveedores
    // =================================================================

    private void DibujarProveedores(IReadOnlyList<ProveedorDto> proveedores)
    {
        _ayuda.Text = "Con quién se compra. Los precios de cada compra recibida quedan guardados para comparar proveedores.";
        if (GestionaProveedores) _barra.AddChild(Ui.Boton("Nuevo proveedor", () => EditarProveedor(null)));
        if (proveedores.Count == 0) _filas.AddChild(Ui.Texto("Todavía no hay proveedores cargados.", "Subtitulo", true));
        foreach (var p in proveedores)
        {
            var datos = Ui.Columna(2, Ui.Fila(8, Ui.Texto(p.Nombre, "Subtitulo")));
            if (!p.Activo) ((HBoxContainer)datos.GetChild(0)).AddChild(Ui.Insignia("Inactivo", "InsigniaApagada"));
            var contacto = string.Join(" · ", new[] { p.Cuit is { } c ? $"CUIT {c}" : null, p.Contacto, p.Telefono, p.Email }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (contacto.Length > 0) datos.AddChild(Ui.Texto(contacto, "TextoSecundario", true));
            if (p.Notas is { } n) datos.AddChild(Ui.Texto(n, "TextoSecundario", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var fila = Ui.Fila(10, datos);
            if (GestionaProveedores)
            {
                var proveedor = p;
                var b = Ui.Boton("Editar", () => EditarProveedor(proveedor), "BotonSecundario");
                b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                fila.AddChild(b);
            }
            _filas.AddChild(Panel(fila));
        }
    }

    private void EditarProveedor(ProveedorDto? p)
    {
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Tostadero del Sur");
        nombre.Text = p?.Nombre ?? "";
        var (cCuit, cuit, eCuit) = Ui.Campo("CUIT (opcional)", "30-12345678-9");
        cuit.Text = p?.Cuit ?? "";
        var (cContacto, contacto, eContacto) = Ui.Campo("Persona de contacto (opcional)");
        contacto.Text = p?.Contacto ?? "";
        var (cTel, telefono, eTel) = Ui.Campo("Teléfono (opcional)");
        telefono.Text = p?.Telefono ?? "";
        var (cMail, email, eMail) = Ui.Campo("Email (opcional)");
        email.Text = p?.Email ?? "";
        var (cNotas, notas, eNotas) = Ui.Campo("Notas (opcional)", "Entrega martes y viernes");
        notas.Text = p?.Notas ?? "";
        var activo = new CheckBox { Text = "Activo", ButtonPressed = p?.Activo ?? true };
        var modal = Modal.Abrir(p is null ? "Nuevo proveedor" : $"Editar {p.Nombre}",
            Ui.Columna(12, cNombre, Ui.Fila(12, cCuit, cContacto), Ui.Fila(12, cTel, cMail), cNotas, activo), 560);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("cuit", cuit, eCuit).Agregar("contacto", contacto, eContacto)
            .Agregar("telefono", telefono, eTel).Agregar("email", email, eMail).Agregar("notas", notas, eNotas);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(p is null ? "Crear proveedor" : "Guardar", async () =>
        {
            formulario.Limpiar();
            static string? O(LineEdit c) => string.IsNullOrWhiteSpace(c.Text) ? null : c.Text.Trim();
            var cuerpo = new PeticionProveedor(Nombre: nombre.Text.Trim(), Cuit: O(cuit), Contacto: O(contacto), Telefono: O(telefono), Email: O(email), Notas: O(notas), Activo: activo.ButtonPressed);
            var r = p is null
                ? await new controlCompras().crearProveedor(cuerpo)
                : await new controlCompras().actualizarProveedor(p.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(p is null ? $"Proveedor \"{r.Valor!.Nombre}\" creado." : "Proveedor guardado.", TipoAviso.Exito);
            await CargarAsync();
        });
    }
}
