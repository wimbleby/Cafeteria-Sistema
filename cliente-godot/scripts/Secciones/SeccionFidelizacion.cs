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
/// Fidelización para el personal: buscar clientes (por nombre, email o el
/// código de su tarjeta), ver sus puntos y cupones, dar o quitar premium,
/// ajustar puntos, entregar objetos canjeados, y administrar las
/// recompensas y las reglas del programa.
/// </summary>
public partial class SeccionFidelizacion : VBoxContainer
{
    private enum Pestana { Clientes, Recompensas, Reglas }

    private OptionButton _sucursal = null!;
    private HBoxContainer _pestanas = null!;
    private Label _ayuda = null!;
    private HFlowContainer _barra = null!;
    private VBoxContainer _filas = null!;
    private Pestana _pestana = Pestana.Clientes;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private string _busqueda = "";
    private string _filtroTipo = "";

    private static bool Gestiona => Sesion.Instancia.Tiene("fidelizacion.gestionar");
    private static bool DaPremium => Sesion.Instancia.Tiene("fidelizacion.premium");
    private static bool Atiende => Sesion.Instancia.Tiene("fidelizacion.atender");

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _pestanas = GetNode<HBoxContainer>("%Pestanas");
        _ayuda = GetNode<Label>("%Ayuda");
        _barra = GetNode<HFlowContainer>("%Barra");
        _filas = GetNode<VBoxContainer>("%Filas");
        _sucursal.ItemSelected += indice => _sucursalId = SucursalesDeTrabajo.Ultima = _sucursales[(int)indice].Id;
        var grupo = new ButtonGroup();
        var pestanas = new List<(Pestana, string)> { (Pestana.Clientes, "Clientes") };
        if (Gestiona) pestanas.AddRange([(Pestana.Recompensas, "Recompensas"), (Pestana.Reglas, "Reglas del programa")]);
        foreach (var (p, texto) in pestanas)
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = p == _pestana };
            var pestana = p;
            b.Pressed += () => { _pestana = pestana; _ = CargarAsync(); };
            _pestanas.AddChild(b);
        }
        _pestanas.Visible = pestanas.Count > 1;
        _ = IniciarAsync();
    }

    private async Task IniciarAsync()
    {
        _sucursales = await SucursalesDeTrabajo.CargarAsync();
        if (!IsInsideTree()) return;
        _sucursalId = SucursalesDeTrabajo.Llenar(_sucursal, _sucursales);
        await CargarAsync();
    }

    /// <summary>Va a una pestaña (desde una prueba).</summary>
    public void IrA(string pestana)
    {
        _pestana = Enum.Parse<Pestana>(pestana);
        foreach (var b in _pestanas.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.Text.StartsWith(_pestana == Pestana.Reglas ? "Reglas" : _pestana.ToString()));
        _ = CargarAsync();
    }

    private async Task CargarAsync()
    {
        Ui.Limpiar(_barra);
        Ui.Limpiar(_filas);
        switch (_pestana)
        {
            case Pestana.Clientes: DibujarClientes(); break;
            case Pestana.Recompensas: await CargarRecompensasAsync(); break;
            case Pestana.Reglas: await CargarReglasAsync(); break;
        }
    }

    private static PanelContainer Panel(Control contenido, string variacion = "FilaLista")
    {
        var p = new PanelContainer { ThemeTypeVariation = variacion };
        p.AddChild(contenido);
        return p;
    }

    private static Label Nivel(string nivel) =>
        Ui.Insignia(TarjetaFidelizacion.NombreNivel(nivel), nivel == "PREMIUM" ? "InsigniaRosa" : "Insignia");

    // =================================================================
    // Clientes
    // =================================================================

    private void DibujarClientes()
    {
        _ayuda.Text = "Buscá al cliente por nombre, apodo, email o el código de su tarjeta (podés escanear el QR con el lector).";
        var buscar = new LineEdit
        {
            Name = "BuscarCliente", PlaceholderText = "Nombre, email o código de tarjeta", ClearButtonEnabled = true, Text = _busqueda,
            CustomMinimumSize = new Vector2(340, 46),
        };
        var resultados = Ui.Columna(8);
        async void Buscar()
        {
            _busqueda = buscar.Text.Trim();
            Ui.Limpiar(resultados);
            if (_busqueda.Length < 2) { resultados.AddChild(Ui.Texto("Escribí al menos 2 letras.", "TextoSecundario", true)); return; }
            resultados.AddChild(new Cargando());
            var r = await new controlFidelizacion().buscar(_busqueda);
            if (!IsInstanceValid(resultados)) return;
            Ui.Limpiar(resultados);
            if (!r.Exito) { resultados.AddChild(Ui.AvisoError(SelectorProductos.MensajeDe(r.Error!))); return; }
            if (r.Valor!.Count == 0) resultados.AddChild(Ui.Texto("No encontramos clientes con eso.", "TextoSecundario", true));
            foreach (var c in r.Valor!) resultados.AddChild(FilaCliente(c));
        }
        buscar.TextSubmitted += _ => Buscar();
        _barra.AddChild(buscar);
        _barra.AddChild(Ui.Boton("Buscar", Buscar));
        if (Atiende) _barra.AddChild(Ui.Boton("Entregar objeto canjeado", () => _ = EntregarObjetoAsync(), "BotonSecundario"));
        _filas.AddChild(resultados);
        if (_busqueda.Length >= 2) Buscar();
        else resultados.AddChild(Ui.Texto("Los puntos se suman al identificar al cliente en el pedido (botón «Identificar cliente» en el detalle del pedido).",
            "TextoSecundario", true));
    }

    private Control FilaCliente(ClienteProgramaDto c)
    {
        var nombre = c.Apodo is { Length: > 0 } a ? $"{c.Nombre} («{a}»)" : c.Nombre;
        var datos = Ui.Columna(2, Ui.Fila(8, Ui.Texto(nombre, "Subtitulo"), Nivel(c.Nivel)),
            Ui.Texto($"{c.Email} · tarjeta {TarjetaFidelizacion.Agrupar(c.Codigo)} · {Ui.Entero(c.Saldo)} puntos"
                     + (c.CuponesDisponibles.Count > 0 ? $" · {c.CuponesDisponibles.Count} cupón(es) para usar" : ""), "TextoSecundario", true));
        datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var cliente = c;
        var ver = Ui.Boton("Ver", () => _ = AbrirClienteAsync(cliente.UsuarioId), "BotonSecundario");
        ver.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var panel = Panel(Ui.Fila(10, datos, ver));
        panel.Name = "Cliente" + c.UsuarioId;
        return panel;
    }

    private async Task AbrirClienteAsync(long usuarioId)
    {
        var contenido = Ui.Columna(12, new Cargando());
        var modal = Modal.Abrir("Cliente", contenido, 640);
        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        var r = await new controlFidelizacion().cliente(usuarioId);
        if (!IsInstanceValid(modal)) return;
        if (!r.Exito) { Ui.Limpiar(contenido); contenido.AddChild(Ui.AvisoError(SelectorProductos.MensajeDe(r.Error!))); return; }
        DibujarDetalle(contenido, modal, r.Valor!);
    }

    private void DibujarDetalle(VBoxContainer contenido, Modal modal, ClienteProgramaDetalleDto d)
    {
        Ui.Limpiar(contenido);
        var c = d.Cliente;
        void Refrescar(ClienteProgramaDetalleDto nuevo, string aviso)
        {
            if (!IsInstanceValid(modal)) return;
            DibujarDetalle(contenido, modal, nuevo);
            Navegacion.Instancia.MostrarAviso(aviso, TipoAviso.Exito);
            if (_busqueda.Length >= 2 && _pestana == Pestana.Clientes) _ = CargarAsync();
        }

        contenido.AddChild(Ui.Fila(8, Ui.Texto(c.Apodo is { Length: > 0 } a ? $"{c.Nombre} («{a}»)" : c.Nombre, "Titulo", true), Nivel(c.Nivel)));
        var info = Ui.Columna(4,
            Ui.Texto($"{c.Email} · tarjeta {TarjetaFidelizacion.Agrupar(c.Codigo)}", "TextoSecundario", true),
            Ui.Texto($"Saldo: {Ui.Entero(c.Saldo)} puntos" + (d.ProximoVencimiento is { } v ? $" · {Ui.Entero(v.Puntos)} vencen el {v.VenceEn:dd/MM/yyyy}" : ""), "", true),
            Ui.Texto($"Compras en el período del premium: {d.ComprasEnPeriodo}" + (d.TieneCumpleanos ? " · cargó su fecha de nacimiento" : ""), "TextoSecundario", true));
        if (c.Nivel == "PREMIUM")
            info.AddChild(Ui.Texto((c.PremiumHasta is { } h ? $"Premium hasta el {h:dd/MM/yyyy}" : "Premium sin vencimiento")
                                   + (c.PremiumOrigen == "MANUAL" ? " (otorgado a mano)" : " (por compras frecuentes)"), "TextoSecundario", true));
        contenido.AddChild(Panel(info, "TarjetaPlana"));

        var acciones = Ui.Fila(8);
        if (DaPremium)
            acciones.AddChild(c.Nivel == "PREMIUM"
                ? Ui.Boton("Quitar premium", () => _ = PremiumAsync(c, false, Refrescar), "BotonSecundario")
                : Ui.Boton("Dar premium", () => _ = PremiumAsync(c, true, Refrescar), "BotonSecundario"));
        if (Gestiona) acciones.AddChild(Ui.Boton("Ajustar puntos", () => AjustarPuntos(c, Refrescar), "BotonSecundario"));
        if (acciones.GetChildCount() > 0) contenido.AddChild(acciones);

        contenido.AddChild(Ui.Texto("Cupones", "Subtitulo"));
        if (d.Cupones.Count == 0) contenido.AddChild(Ui.Texto("No tiene cupones.", "TextoSecundario", true));
        foreach (var cup in d.Cupones.Take(12))
        {
            var cupon = cup;
            var col = Ui.Columna(2, Ui.Fila(8, Ui.Texto(cup.Nombre, "", true),
                    Ui.Insignia(TarjetaFidelizacion.NombreEstadoCupon(cup.Estado), cup.Estado == "DISPONIBLE" ? "InsigniaRosa" : "InsigniaApagada")),
                Ui.Texto($"{cup.Codigo} · {cup.Detalle} · vence {cup.VenceEn:dd/MM/yyyy}", "TextoSecundario", true));
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var fila = Ui.Fila(8, col);
            if (Gestiona && cup.Estado == "DISPONIBLE")
            {
                var anular = Ui.Boton("Anular", async () =>
                {
                    var motivo = await Modal.PedirTextoAsync("Anular cupón", $"El cupón {cupon.Codigo} deja de valer. Si salió de puntos, los puntos que no vencieron vuelven al cliente.",
                        "Motivo", "Anular", peligrosa: true);
                    if (motivo is null) return;
                    var r = await new controlFidelizacion().anular(cupon.Id, new PeticionMotivo(Motivo: motivo));
                    if (!r.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error); return; }
                    Refrescar(r.Valor!, "Cupón anulado.");
                }, "BotonEnlace");
                anular.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                fila.AddChild(anular);
            }
            contenido.AddChild(Panel(fila));
        }

        contenido.AddChild(Ui.Texto("Últimos movimientos", "Subtitulo"));
        if (d.Movimientos.Count == 0) contenido.AddChild(Ui.Texto("Todavía no tiene movimientos.", "TextoSecundario", true));
        foreach (var m in d.Movimientos.Take(15))
        {
            var origen = m.PedidoNumero is { } n ? $"pedido #{n}" : m.Cupon ?? m.Motivo ?? "";
            contenido.AddChild(Ui.Texto($"{Ui.Fecha(m.CreadoEn)} · {TarjetaFidelizacion.NombreMovimiento(m.Tipo)}"
                                        + (origen.Length > 0 ? $" ({origen})" : "") + $": {(m.Puntos > 0 ? "+" : "−")}{Ui.Entero(Math.Abs(m.Puntos))} → {Ui.Entero(m.SaldoDespues)}",
                "TextoSecundario", true));
        }
    }

    private async Task PremiumAsync(ClienteProgramaDto c, bool dar, Action<ClienteProgramaDetalleDto, string> listo)
    {
        DateOnly? hasta = null;
        string? motivo;
        if (dar)
        {
            var (cHasta, campoHasta, eHasta) = Ui.Campo("Hasta (opcional, dd/mm/aaaa)", "vacío = sin vencimiento");
            var (cMotivo, campoMotivo, eMotivo) = Ui.Campo("Motivo", "Cliente de todos los días");
            var modal = Modal.Abrir($"Dar premium a {c.Nombre}", Ui.Columna(12,
                Ui.Texto("Con la tarjeta premium el cliente puede canjear las recompensas exclusivas.", "", true), cHasta, cMotivo), 480);
            var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("hasta", campoHasta, eHasta).Agregar("motivo", campoMotivo, eMotivo);
            modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
            modal.AgregarBoton("Dar premium", async () =>
            {
                formulario.Limpiar();
                if (!Ui.LeerFecha(campoHasta.Text, out hasta)) { formulario.MarcarCampo("hasta", "Escribí la fecha como dd/mm/aaaa (o dejala vacía)."); return; }
                var r = await new controlFidelizacion().premium(c.UsuarioId, new PeticionPremium(Premium: true, Hasta: hasta, Motivo: campoMotivo.Text.Trim()));
                if (!IsInstanceValid(modal)) return;
                if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
                modal.Cerrar();
                listo(r.Valor!, $"{c.Nombre} ahora es cliente premium.");
            });
            return;
        }
        motivo = await Modal.PedirTextoAsync($"Quitar premium a {c.Nombre}",
            "Vuelve a ser cliente con puntos y ya no gana el premium solo por sus compras (se puede volver a dar a mano).", "Motivo", "Quitar premium", peligrosa: true);
        if (motivo is null) return;
        var q = await new controlFidelizacion().premium(c.UsuarioId, new PeticionPremium(Premium: false, Hasta: null, Motivo: motivo));
        if (!q.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(q.Error!), TipoAviso.Error); return; }
        listo(q.Valor!, $"{c.Nombre} ya no es premium.");
    }

    private void AjustarPuntos(ClienteProgramaDto c, Action<ClienteProgramaDetalleDto, string> listo)
    {
        var (cPuntos, puntos, ePuntos) = Ui.Campo("Puntos (positivo suma, negativo resta)", "50 o -50");
        var (cMotivo, motivo, eMotivo) = Ui.Campo("Motivo", "Compensación por demora");
        var modal = Modal.Abrir($"Ajustar puntos de {c.Nombre}",
            Ui.Columna(12, Ui.Texto($"Tiene {Ui.Entero(c.Saldo)} puntos. Lo que se suma vence según las reglas; lo que se resta sale de lo que vence antes.", "", true),
                cPuntos, cMotivo), 480);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("puntos", puntos, ePuntos).Agregar("motivo", motivo, eMotivo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Ajustar", async () =>
        {
            formulario.Limpiar();
            if (!int.TryParse(puntos.Text.Trim().Replace(".", ""), out var cantidad)) { formulario.MarcarCampo("puntos", "Escribí un número entero, por ejemplo 50 o -50."); return; }
            var r = await new controlFidelizacion().ajustar(c.UsuarioId, new PeticionAjustePuntos(Puntos: cantidad, Motivo: motivo.Text.Trim()));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            listo(r.Valor!, "Puntos ajustados.");
        });
    }

    private async Task EntregarObjetoAsync()
    {
        if (_sucursalId is not { } sucursalId) { Navegacion.Instancia.MostrarAviso("No tenés una sucursal asignada.", TipoAviso.Error); return; }
        var codigo = await Modal.PedirTextoAsync("Entregar objeto canjeado",
            "Escaneá el QR del cupón que muestra el cliente (o escribí su código).", "Código del cupón", "Buscar", placeholder: "C…");
        if (codigo is null) return;
        var r = await new controlFidelizacion().cupon(codigo);
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error); return; }
        var c = r.Valor!;
        if (c.Tipo != "OBJETO")
        {
            Navegacion.Instancia.MostrarAviso($"«{c.Nombre}» no es un objeto: se aplica a un pedido con «Aplicar cupón».", TipoAviso.Error);
            return;
        }
        if (c.Estado != "DISPONIBLE")
        {
            Navegacion.Instancia.MostrarAviso($"El cupón {c.Codigo} está {TarjetaFidelizacion.NombreEstadoCupon(c.Estado).ToLowerInvariant()}.", TipoAviso.Error);
            return;
        }
        if (!await Modal.ConfirmarAsync("Entregar objeto", $"¿Entregás «{c.Nombre}» al cliente? El cupón {c.Codigo} queda usado.", "Entregar")) return;
        var e = await new controlFidelizacion().entregar(new PeticionCodigo(Codigo: c.Codigo, SucursalId: sucursalId));
        if (!IsInsideTree()) return;
        if (!e.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(e.Error!), TipoAviso.Error); return; }
        Navegacion.Instancia.MostrarAviso($"Entregado: {c.Nombre}.", TipoAviso.Exito);
    }

    // =================================================================
    // Recompensas
    // =================================================================

    private async Task CargarRecompensasAsync()
    {
        _ayuda.Text = "Lo que el cliente puede canjear con sus puntos. Las de producto y descuento se usan en un pedido; los objetos se entregan en la caja.";
        _filas.AddChild(new Cargando());
        var r = await new controlFidelizacion().recompensas();
        if (!IsInsideTree() || _pestana != Pestana.Recompensas) return;
        Ui.Limpiar(_filas);
        if (!r.Exito) { _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        var recompensas = r.Valor!;
        _barra.AddChild(Ui.Boton("Nueva recompensa", () => _ = EditarRecompensaAsync(null)));
        var filtro = new OptionButton { Name = "FiltroTipo", CustomMinimumSize = new Vector2(220, 46) };
        var tipos = new[] { ("", "Todos los tipos"), ("PRODUCTO", "Productos"), ("DESCUENTO", "Descuentos"), ("OBJETO", "Objetos de colección"),
            ("PREMIUM", "Solo premium"), ("CUMPLEANOS", "Regalos de cumpleaños") };
        for (var i = 0; i < tipos.Length; i++)
        {
            filtro.AddItem(tipos[i].Item2, i);
            if (tipos[i].Item1 == _filtroTipo) filtro.Select(i);
        }
        filtro.ItemSelected += i => { _filtroTipo = tipos[(int)i].Item1; Ui.Limpiar(_barra); Ui.Limpiar(_filas); _ = CargarRecompensasAsync(); };
        _barra.AddChild(filtro);

        var visibles = recompensas.Where(x => _filtroTipo switch
        {
            "" => true,
            "PREMIUM" => x.SoloPremium,
            "CUMPLEANOS" => x.RegaloCumpleanos,
            _ => x.Tipo == _filtroTipo,
        }).ToList();
        if (visibles.Count == 0) _filas.AddChild(Ui.Texto("No hay recompensas con ese filtro.", "TextoSecundario", true));
        foreach (var x in visibles)
        {
            var titulo = Ui.Fila(8, Ui.Texto(x.Nombre, "Subtitulo"), Ui.Insignia($"{Ui.Entero(x.Puntos)} puntos", "InsigniaRosa"),
                Ui.Insignia(TarjetaFidelizacion.NombreTipo(x.Tipo), "Insignia"));
            if (x.SoloPremium) titulo.AddChild(Ui.Insignia("Premium", "Insignia"));
            if (x.RegaloCumpleanos) titulo.AddChild(Ui.Insignia("Cumpleaños", "Insignia"));
            if (!x.Activa) titulo.AddChild(Ui.Insignia("Inactiva", "InsigniaApagada"));
            var detalle = x.Tipo switch
            {
                "PRODUCTO" => $"Cubre {x.Producto} (sin opciones extra)",
                "DESCUENTO" => $"{x.Porcentaje:0.##} % de descuento" + (x.Tope is { } t ? $" (hasta {Ui.Precio(t)})" : ""),
                _ => "Se entrega en la caja",
            } + (x.Stock is { } s ? $" · stock {s}" : "");
            var datos = Ui.Columna(2, titulo, Ui.Texto(detalle, "TextoSecundario", true));
            if (x.Descripcion is { } desc) datos.AddChild(Ui.Texto(desc, "TextoSecundario", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var recompensa = x;
            var editar = Ui.Boton("Editar", () => _ = EditarRecompensaAsync(recompensa), "BotonSecundario");
            editar.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var panel = Panel(Ui.Fila(10, datos, editar));
            panel.Name = "Recompensa" + x.Id;
            if (!x.Activa) panel.Modulate = new Color(1, 1, 1, 0.65f);
            _filas.AddChild(panel);
        }
    }

    private async Task EditarRecompensaAsync(RecompensaDto? x)
    {
        // Los productos con sus tamaños (para las recompensas de producto).
        var rProductos = Sesion.Instancia.TieneAlguno(["catalogo.gestionar", "precios.gestionar"])
            ? await new controlCatalogo().listarProductos(null) : null;
        if (!IsInsideTree()) return;
        var variantes = (rProductos?.Valor ?? []).Where(p => p.Activo).OrderBy(p => p.Categoria).ThenBy(p => p.Nombre)
            .SelectMany(p => p.Variantes.Where(v => v.Activa || v.Id == x?.VarianteId)
                .Select(v => (v.Id, Nombre: p.Variantes.Count > 1 ? $"{p.Nombre} ({v.Nombre})" : p.Nombre)))
            .ToList();

        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Café de regalo");
        nombre.Text = x?.Nombre ?? "";
        var (cDesc, descripcion, eDesc) = Ui.Campo("Descripción (opcional)", "Cualquier café chico de la carta");
        descripcion.Text = x?.Descripcion ?? "";
        var (cPuntos, puntos, ePuntos) = Ui.Campo("Puntos que cuesta", "500");
        puntos.Text = x?.Puntos.ToString() ?? "";
        var tipo = new OptionButton { Name = "Tipo", CustomMinimumSize = new Vector2(0, 46) };
        var tipos = new[] { ("PRODUCTO", "Un producto de la carta"), ("DESCUENTO", "Un descuento"), ("OBJETO", "Un objeto de colección") };
        for (var i = 0; i < tipos.Length; i++)
        {
            tipo.AddItem(tipos[i].Item2, i);
            if (tipos[i].Item1 == (x?.Tipo ?? "PRODUCTO")) tipo.Select(i);
        }
        var producto = new OptionButton { Name = "Producto", CustomMinimumSize = new Vector2(0, 46), FitToLongestItem = false };
        producto.AddItem("Elegí el producto y el tamaño", 0);
        for (var i = 0; i < variantes.Count; i++)
        {
            producto.AddItem(variantes[i].Nombre, i + 1);
            if (variantes[i].Id == x?.VarianteId) producto.Select(i + 1);
        }
        var eProducto = Ui.Texto("", "TextoError", true);
        eProducto.Visible = false;
        var cProducto = Ui.Columna(6, Ui.Texto("Producto que cubre", "EtiquetaCampo"), producto, eProducto);
        var (cPorc, porcentaje, ePorc) = Ui.Campo("Porcentaje de descuento", "10");
        porcentaje.Text = x?.Porcentaje is { } pc ? Ui.NumeroEditable(pc) : "";
        var (cTope, tope, eTope) = Ui.Campo("Tope en pesos (opcional)", "3000");
        tope.Text = x?.Tope is { } tp ? Ui.PrecioEditable(tp) : "";
        var filaDescuento = Ui.Fila(12, cPorc, cTope);
        var (cStock, stock, eStock) = Ui.Campo("Stock (opcional: vacío = sin límite)", "20");
        stock.Text = x?.Stock?.ToString() ?? "";
        var soloPremium = new CheckBox { Text = "Solo para clientes premium", ButtonPressed = x?.SoloPremium ?? false, Name = "SoloPremium" };
        var cumple = new CheckBox { Text = "Se puede elegir como regalo de cumpleaños (sin gastar puntos)", ButtonPressed = x?.RegaloCumpleanos ?? false, Name = "RegaloCumpleanos" };
        var activa = new CheckBox { Text = "Activa (se puede canjear)", ButtonPressed = x?.Activa ?? true };
        void SegunTipo()
        {
            var t = tipos[tipo.Selected].Item1;
            cProducto.Visible = t == "PRODUCTO";
            filaDescuento.Visible = t == "DESCUENTO";
        }
        tipo.ItemSelected += _ => SegunTipo();
        SegunTipo();
        var contenido = Ui.Columna(12, cNombre, Ui.Columna(6, Ui.Texto("Qué es", "EtiquetaCampo"), tipo), cProducto, filaDescuento,
            Ui.Fila(12, cPuntos, cStock), cDesc, soloPremium, cumple, activa);
        if (variantes.Count == 0)
            cProducto.AddChild(Ui.Texto("Para elegir un producto hace falta el permiso de catálogo.", "TextoSecundario", true));
        var modal = Modal.Abrir(x is null ? "Nueva recompensa" : $"Editar {x.Nombre}", contenido, 600);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("descripcion", descripcion, eDesc).Agregar("puntos", puntos, ePuntos)
            .Agregar("varianteId", producto, eProducto).Agregar("porcentaje", porcentaje, ePorc).Agregar("tope", tope, eTope).Agregar("stock", stock, eStock);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(x is null ? "Crear recompensa" : "Guardar", async () =>
        {
            formulario.Limpiar();
            var t = tipos[tipo.Selected].Item1;
            int? EnteroOpcional(LineEdit c) => int.TryParse(c.Text.Trim().Replace(".", ""), out var n) ? n : null;
            decimal? PrecioOpcional(LineEdit c) => Ui.LeerPrecio(c.Text, out var v) ? v : null;
            if (puntos.Text.Trim().Length > 0 && EnteroOpcional(puntos) is null) { formulario.MarcarCampo("puntos", "Escribí un número entero."); return; }
            if (stock.Text.Trim().Length > 0 && EnteroOpcional(stock) is null) { formulario.MarcarCampo("stock", "Escribí un número entero (o dejalo vacío)."); return; }
            if (t == "DESCUENTO" && tope.Text.Trim().Length > 0 && PrecioOpcional(tope) is null) { formulario.MarcarCampo("tope", "Escribí un importe (o dejalo vacío)."); return; }
            var cuerpo = new PeticionRecompensa(Nombre: nombre.Text.Trim(), Descripcion: string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim(), Tipo: t, Puntos: EnteroOpcional(puntos), VarianteId: t == "PRODUCTO" && producto.Selected > 0 ? variantes[producto.Selected - 1].Id : (long?)null, Porcentaje: t == "DESCUENTO" ? PrecioOpcional(porcentaje) : null, Tope: t == "DESCUENTO" ? PrecioOpcional(tope) : null, Stock: EnteroOpcional(stock), SoloPremium: soloPremium.ButtonPressed, RegaloCumpleanos: cumple.ButtonPressed, Activa: activa.ButtonPressed, Orden: x?.Orden);
            var r = x is null
                ? await new controlFidelizacion().crearRecompensa(cuerpo)
                : await new controlFidelizacion().actualizarRecompensa(x.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(x is null ? $"Recompensa «{r.Valor!.Nombre}» creada." : "Recompensa guardada.", TipoAviso.Exito);
            await CargarAsync();
        });
    }

    // =================================================================
    // Reglas del programa
    // =================================================================

    private async Task CargarReglasAsync()
    {
        _ayuda.Text = "Cómo se ganan y cuánto duran los puntos, cuándo un cliente pasa a premium y el regalo de cumpleaños. Los cambios valen desde ahora.";
        _filas.AddChild(new Cargando());
        var r = await new controlFidelizacion().programa();
        if (!IsInsideTree() || _pestana != Pestana.Reglas) return;
        Ui.Limpiar(_filas);
        if (!r.Exito) { _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        var p = r.Valor!;
        (VBoxContainer, LineEdit, Label) Campo(string etiqueta, string valor, string nombreNodo)
        {
            var (c, campo, e) = Ui.Campo(etiqueta);
            campo.Text = valor;
            campo.Name = nombreNodo;
            c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            return (c, campo, e);
        }
        var (cPesos, pesos, ePesos) = Campo("Pesos por cada punto", Ui.PrecioEditable(p.PesosPorPunto), "PesosPorPunto");
        var (cMeses, meses, eMeses) = Campo("Los puntos duran (meses)", p.MesesVigencia.ToString(), "MesesVigencia");
        var (cCupon, cupon, eCupon) = Campo("Los cupones valen (días)", p.CuponDias.ToString(), "CuponDias");
        var (cCompras, compras, eCompras) = Campo("Compras para ser premium", p.PremiumCompras.ToString(), "PremiumCompras");
        var (cDias, dias, eDias) = Campo("En los últimos (días)", p.PremiumDias.ToString(), "PremiumDias");
        var (cDura, dura, eDura) = Campo("El premium dura (meses)", p.PremiumMeses.ToString(), "PremiumMeses");
        var (cCumplePts, cumplePts, eCumplePts) = Campo("Puntos de regalo de cumpleaños (0 = sin esa opción)", p.CumpleanosPuntos.ToString(), "CumpleanosPuntos");
        var (cCumpleDias, cumpleDias, eCumpleDias) = Campo("Días antes y después del cumpleaños para elegirlo", p.CumpleanosDias.ToString(), "CumpleanosDias");
        var activo = new CheckBox { Text = "Programa activo (si lo pausás, no se suman puntos ni se canjea)", ButtonPressed = p.Activo };
        var error = Ui.Texto("", "TextoError", true);
        error.Visible = false;
        var formulario = new Formulario(error)
            .Agregar("pesosPorPunto", pesos, ePesos).Agregar("mesesVigencia", meses, eMeses).Agregar("cuponDias", cupon, eCupon)
            .Agregar("premiumCompras", compras, eCompras).Agregar("premiumDias", dias, eDias).Agregar("premiumMeses", dura, eDura)
            .Agregar("cumpleanosPuntos", cumplePts, eCumplePts).Agregar("cumpleanosDias", cumpleDias, eCumpleDias);
        var guardar = Ui.Boton("Guardar reglas", async () =>
        {
            formulario.Limpiar();
            int? N(LineEdit c) => int.TryParse(c.Text.Trim(), out var n) ? n : null;
            var cuerpo = new PeticionProgramaFidelizacion(PesosPorPunto: Ui.LeerPrecio(pesos.Text, out var pp) ? pp : (decimal?)null, MesesVigencia: N(meses), PremiumCompras: N(compras), PremiumDias: N(dias), PremiumMeses: N(dura), CumpleanosPuntos: N(cumplePts), CumpleanosDias: N(cumpleDias), CuponDias: N(cupon), Activo: activo.ButtonPressed);
            var g = await new controlFidelizacion().guardarPrograma(cuerpo);
            if (!IsInsideTree()) return;
            if (!g.Exito) { formulario.Mostrar(g.Error!); return; }
            Navegacion.Instancia.MostrarAviso("Reglas del programa guardadas.", TipoAviso.Exito);
        });
        guardar.Name = "GuardarReglas";
        guardar.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _filas.AddChild(Panel(Ui.Columna(10, Ui.Texto("Puntos", "Subtitulo"), Ui.Fila(12, cPesos, cMeses, cCupon)), "TarjetaPlana"));
        _filas.AddChild(Panel(Ui.Columna(10, Ui.Texto("Cliente premium (tarjeta de cliente recurrente)", "Subtitulo"),
            Ui.Texto("Lo gana solo al llegar a esas compras en el período; el encargado o el gerente también lo pueden dar o quitar a mano.", "TextoSecundario", true),
            Ui.Fila(12, cCompras, cDias, cDura)), "TarjetaPlana"));
        _filas.AddChild(Panel(Ui.Columna(10, Ui.Texto("Regalo de cumpleaños", "Subtitulo"),
            Ui.Texto("El cliente elige entre las recompensas marcadas como regalo de cumpleaños o los puntos de regalo.", "TextoSecundario", true),
            Ui.Fila(12, cCumplePts, cCumpleDias)), "TarjetaPlana"));
        _filas.AddChild(activo);
        _filas.AddChild(error);
        _filas.AddChild(guardar);
    }
}
