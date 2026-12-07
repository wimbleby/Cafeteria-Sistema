using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Reportes (etapa 9): un resumen del período con la comparación contra el
/// anterior, el ranking de productos, el costo y el margen de cada receta y
/// los indicadores de inventario, compras, fidelización, clientes y caja.
/// Todo se puede filtrar por sucursal y período y exportar a CSV (Excel).
/// </summary>
public partial class SeccionReportes : VBoxContainer
{
    private enum Vista { Resumen, Productos, Rentabilidad, Complementarios }

    private OptionButton _sucursal = null!;
    private HBoxContainer _pestanas = null!;
    private HFlowContainer _barra = null!;
    private Label _ayuda = null!;
    private VBoxContainer _filas = null!;
    private List<(long? Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private Vista _vista = Vista.Resumen;
    private DateOnly _desde, _hasta;
    private string _rapido = "hoy";
    private string _orden = "unidades";
    private string _buscar = "";
    private int _consulta;
    private Func<List<string[]>>? _exportar;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Now);

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _pestanas = GetNode<HBoxContainer>("%Pestanas");
        _barra = GetNode<HFlowContainer>("%Barra");
        _ayuda = GetNode<Label>("%Ayuda");
        _filas = GetNode<VBoxContainer>("%Filas");
        _desde = _hasta = Hoy;
        _sucursal.ItemSelected += indice =>
        {
            _sucursalId = _sucursales[(int)indice].Id;
            if (_sucursalId is { } id) SucursalesDeTrabajo.Ultima = id;
            _ = CargarAsync();
        };
        var grupo = new ButtonGroup();
        foreach (var (vista, texto) in new[]
                 {
                     (Vista.Resumen, "Resumen"), (Vista.Productos, "Productos"),
                     (Vista.Rentabilidad, "Costos y rentabilidad"), (Vista.Complementarios, "Inventario, clientes y caja"),
                 })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = vista == _vista };
            var v = vista;
            b.Pressed += () => { _vista = v; _ = CargarAsync(); };
            _pestanas.AddChild(b);
        }
        Apariencia.Cambio += AlCambiarApariencia;
        _ = IniciarAsync();
    }

    public override void _ExitTree() => Apariencia.Cambio -= AlCambiarApariencia;

    // Los gráficos se dibujan con los colores del modo elegido: se vuelven a armar.
    private void AlCambiarApariencia()
    {
        if (IsInsideTree() && _sucursales.Count > 0) _ = CargarAsync();
    }

    private async Task IniciarAsync()
    {
        var propias = await SucursalesDeTrabajo.CargarAsync();
        if (!IsInsideTree()) return;
        var global = Sesion.Instancia.TieneAlguno(["reportes.global", "sucursales.todas"]);
        _sucursales = propias.Select(s => ((long?)s.Id, s.Nombre)).ToList();
        if (global && _sucursales.Count > 1) _sucursales.Insert(0, (null, "Todas las sucursales"));
        if (_sucursales.Count == 0)
        {
            _filas.AddChild(Ui.Texto("No tenés ninguna sucursal asignada.", "Subtitulo", true));
            return;
        }
        _sucursal.Clear();
        var elegida = global && _sucursales.Count > 1 ? 0 : Math.Max(0, _sucursales.FindIndex(s => s.Id == SucursalesDeTrabajo.Ultima));
        for (var i = 0; i < _sucursales.Count; i++) _sucursal.AddItem(_sucursales[i].Nombre, i);
        _sucursal.Select(elegida);
        _sucursal.Visible = _sucursales.Count > 1;
        _sucursalId = _sucursales[elegida].Id;
        await CargarAsync();
    }

    // ------------------------------------------------------------------ barra

    private void ArmarBarra()
    {
        Ui.Limpiar(_barra);
        if (_vista != Vista.Rentabilidad)
        {
            var grupo = new ButtonGroup();
            foreach (var (clave, texto) in new[] { ("hoy", "Hoy"), ("ayer", "Ayer"), ("7", "Últimos 7 días"), ("mes", "Este mes"), ("mes-ant", "Mes anterior") })
            {
                var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = _rapido == clave };
                var c = clave;
                b.Pressed += () => { ElegirRapido(c); _ = CargarAsync(); };
                _barra.AddChild(b);
            }
            var otro = new Button { Text = _rapido == "otro" ? $"{Corta(_desde)} – {Corta(_hasta)}" : "Elegir fechas…", ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = _rapido == "otro" };
            otro.Pressed += ElegirFechas;
            _barra.AddChild(otro);
        }
        else
        {
            var buscar = new LineEdit { PlaceholderText = "Buscar producto o insumo…", Text = _buscar, CustomMinimumSize = new Vector2(260, 46) };
            buscar.TextSubmitted += t => { _buscar = t.Trim(); _ = CargarAsync(); };
            _barra.AddChild(buscar);
            _barra.AddChild(Ui.Boton("Buscar", () => { _buscar = buscar.Text.Trim(); _ = CargarAsync(); }, "BotonSecundario"));
        }
        _barra.AddChild(Ui.Espaciador());
        _barra.AddChild(Ui.Boton("Exportar a Excel (CSV)", Exportar, "BotonSecundario"));
    }

    private void ElegirRapido(string clave)
    {
        _rapido = clave;
        var hoy = Hoy;
        (_desde, _hasta) = clave switch
        {
            "ayer" => (hoy.AddDays(-1), hoy.AddDays(-1)),
            "7" => (hoy.AddDays(-6), hoy),
            "mes" => (new DateOnly(hoy.Year, hoy.Month, 1), hoy),
            "mes-ant" => (new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(-1), new DateOnly(hoy.Year, hoy.Month, 1).AddDays(-1)),
            _ => (hoy, hoy),
        };
    }

    private void ElegirFechas()
    {
        var (cDesde, eDesde, errDesde) = Ui.Campo("Desde (dd/mm/aaaa)", "01/11/2026");
        var (cHasta, eHasta, errHasta) = Ui.Campo("Hasta (dd/mm/aaaa)", "30/11/2026");
        eDesde.Text = _desde.ToString("dd/MM/yyyy");
        eHasta.Text = _hasta.ToString("dd/MM/yyyy");
        var modal = Modal.Abrir("Período del reporte", Ui.Columna(12,
            Ui.Texto("Elegí hasta un año. Se compara contra el período anterior de la misma duración.", "TextoSecundario", true), cDesde, cHasta), 420);
        modal.AgregarBoton("Cancelar", () => { modal.Cerrar(); ArmarBarra(); }, "BotonSecundario");
        modal.AgregarBoton("Ver", () =>
        {
            errDesde.Visible = errHasta.Visible = false;
            var okD = Ui.LeerFecha(eDesde.Text, out var d) && d is not null;
            var okH = Ui.LeerFecha(eHasta.Text, out var h) && h is not null;
            if (!okD) { errDesde.Text = "Escribí una fecha válida."; errDesde.Visible = true; }
            if (!okH) { errHasta.Text = "Escribí una fecha válida."; errHasta.Visible = true; }
            if (!okD || !okH) return;
            if (d > h) { errHasta.Text = "Tiene que ser igual o posterior a «Desde»."; errHasta.Visible = true; return; }
            _desde = d!.Value;
            _hasta = h!.Value;
            _rapido = "otro";
            modal.Cerrar();
            _ = CargarAsync();
        });
    }

    private static string Corta(DateOnly d) => d.ToString("dd/MM");


    // ------------------------------------------------------------------ carga

    private async Task CargarAsync()
    {
        var consulta = ++_consulta;
        _exportar = null;
        ArmarBarra();
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        _ayuda.Text = _vista switch
        {
            Vista.Resumen => "Las ventas cuentan los pedidos entregados o cerrados del período; «Cobrado» es el dinero que entró a caja en esas fechas (no siempre coinciden).",
            Vista.Productos => "Unidades, ingresos y margen de cada producto vendido. El margen usa el costo de receta que tenía cada venta (o el costo actual si la venta es anterior a este reporte).",
            Vista.Rentabilidad => "Costo actual de cada receta (insumos) contra su precio de venta, sin opciones extra. No incluye mano de obra ni gastos fijos.",
            _ => "Mermas, compras, puntos, clientes y arqueos de caja del período.",
        };
        try
        {
            switch (_vista)
            {
                case Vista.Resumen: await ResumenAsync(consulta); break;
                case Vista.Productos: await ProductosAsync(consulta); break;
                case Vista.Rentabilidad: await RentabilidadAsync(consulta); break;
                default: await ComplementariosAsync(consulta); break;
            }
        }
        catch (Exception e) when (consulta == _consulta && IsInsideTree())
        {
            Ui.Limpiar(_filas);
            _filas.AddChild(Ui.AvisoError($"No se pudo armar el reporte: {e.Message}"));
        }
    }

    private bool Vigente(int consulta) => consulta == _consulta && IsInsideTree();

    private void MostrarError(string mensaje)
    {
        Ui.Limpiar(_filas);
        _filas.AddChild(Ui.AvisoError(mensaje));
    }

    private static string Periodo(PeriodoDto p) =>
        p.Desde == p.Hasta ? p.Desde.ToString("dd/MM/yyyy") : $"{p.Desde:dd/MM/yyyy} al {p.Hasta:dd/MM/yyyy}";

    private static HFlowContainer Mosaico(params Control[] hijos)
    {
        var f = new HFlowContainer();
        f.AddThemeConstantOverride("h_separation", 12);
        f.AddThemeConstantOverride("v_separation", 12);
        foreach (var h in hijos) f.AddChild(h);
        return f;
    }

    private static string Porcentaje(decimal? valor) => valor is { } v ? $"{v:0.#}%" : "—";

    // ------------------------------------------------------------------ resumen

    private async Task ResumenAsync(int consulta)
    {
        var r = await new controlReportes().resumen(_sucursalId, _desde, _hasta);
        if (!Vigente(consulta)) return;
        if (!r.Exito || r.Valor is null) { MostrarError(r.Error?.Mensaje ?? "No se pudo cargar el resumen."); return; }
        var x = r.Valor;
        var a = x.Actual;
        var b = x.Anterior;
        Ui.Limpiar(_filas);

        _filas.AddChild(Ui.Texto($"{x.Sucursal} · {Periodo(x.Periodo)}  (comparado con {Periodo(x.PeriodoAnterior)})", "Subtitulo", true));
        if (a.Pedidos == 0) _filas.AddChild(SinVentas(x.UltimaVenta));
        _filas.AddChild(Mosaico(
            Graficos.Indicador("Ventas netas", Ui.Precio(a.VentasNetas), a.VentasNetas, b.VentasNetas, "Lo que pagaron los clientes, con envío y descuentos."),
            Graficos.Indicador("Pedidos completados", Ui.Entero(a.Pedidos), a.Pedidos, b.Pedidos),
            Graficos.Indicador("Ticket promedio", Ui.Precio(a.TicketPromedio), a.TicketPromedio, b.TicketPromedio, "Ventas netas ÷ pedidos completados."),
            Graficos.Indicador("Unidades vendidas", Ui.Entero(a.Unidades), a.Unidades, b.Unidades),
            Graficos.Indicador("Cobrado en caja", Ui.Precio(x.TotalCobrado), ayuda: "Dinero que entró en el período (pagos aprobados)."),
            Graficos.Indicador("Descuentos", Ui.Precio(a.Descuentos), a.Descuentos, b.Descuentos, "Cupones y promociones.", menosEsMejor: true),
            Graficos.Indicador("Cancelados", Ui.Entero(a.Cancelados), a.Cancelados, b.Cancelados,
                a.Cancelados > 0 ? $"Por {Ui.Precio(a.ImporteCancelado)}." : null, menosEsMejor: true)));

        var alertas = new List<Control>();
        if (x.StockBajo is > 0) alertas.Add(Ui.Insignia($"{x.StockBajo} insumos en el mínimo o sin stock", "InsigniaError"));
        if (x.PorVencer is > 0) alertas.Add(Ui.Insignia($"{x.PorVencer} lotes por vencer", "InsigniaError"));
        if (x.PedidosEnCurso > 0) alertas.Add(Ui.Insignia($"{x.PedidosEnCurso} pedidos en curso ahora", "InsigniaRosa"));
        if (x.PagosAnulados > 0) alertas.Add(Ui.Insignia($"{x.PagosAnulados} cobros anulados ({Ui.Precio(x.ImporteAnulado)})", "InsigniaApagada"));
        if (alertas.Count > 0) _filas.AddChild(Mosaico(alertas.ToArray()));

        var detalle = Ui.Columna(4,
            Ui.Texto($"Ventas brutas (productos): {Ui.Precio(a.VentasBrutas)}"),
            Ui.Texto($"− Descuentos: {Ui.Precio(a.Descuentos)}"),
            Ui.Texto($"+ Envíos: {Ui.Precio(a.Envios)}"),
            Ui.Texto($"= Ventas netas: {Ui.Precio(a.VentasNetas)}", "Subtitulo"));
        _filas.AddChild(Mosaico(
            Graficos.Bloque("Cobros por medio de pago", Graficos.Dona(x.Cobros.Select(c =>
                (TextosPedido.Medio(c.Medio), c.Importe, $"{Ui.Precio(c.Importe)} ({c.Operaciones} op.)")))),
            Graficos.Bloque("Cómo se forman las ventas", detalle)));

        var horas = new Columnas();
        horas.Mostrar(x.PorHora.Select(h => ($"{h.Etiqueta} h", h.Importe, $"{Ui.Precio(h.Importe)} · {h.Pedidos} pedidos")));
        _filas.AddChild(Graficos.Bloque("Ventas por hora del día", horas, "Pasá el mouse sobre una columna para ver el detalle."));
        if (x.PorDia.Count > 1)
        {
            var dias = new Columnas();
            dias.Mostrar(x.PorDia.Select(d => (d.Etiqueta, d.Importe, $"{Ui.Precio(d.Importe)} · {d.Pedidos} pedidos")));
            _filas.AddChild(Graficos.Bloque("Ventas por día", dias));
        }
        _filas.AddChild(Mosaico(
            Graficos.Bloque("Por canal", Graficos.Barras(x.PorCanal.Select(c =>
                (TextosPedido.Canal(c.Etiqueta), c.Importe, $"{Ui.Precio(c.Importe)} · {c.Pedidos}")), 150)),
            Graficos.Bloque("Más vendidos (unidades)", Graficos.Barras(x.MasVendidos.Take(10).Select(p =>
                (p.Producto, (decimal)p.Unidades, $"{Ui.Entero(p.Unidades)} u. · {Ui.Precio(p.Ingresos)}")), 170, Graficos.Carbon))));

        _exportar = () =>
        {
            var filas = new List<string[]>
            {
                new[] { "Reporte", "Resumen", x.Sucursal, Periodo(x.Periodo) },
                Array.Empty<string>(),
                new[] { "Indicador", "Período", "Período anterior" },
                new[] { "Ventas brutas", Num(a.VentasBrutas), Num(b.VentasBrutas) },
                new[] { "Descuentos", Num(a.Descuentos), Num(b.Descuentos) },
                new[] { "Envíos", Num(a.Envios), Num(b.Envios) },
                new[] { "Ventas netas", Num(a.VentasNetas), Num(b.VentasNetas) },
                new[] { "Pedidos completados", a.Pedidos.ToString(), b.Pedidos.ToString() },
                new[] { "Ticket promedio", Num(a.TicketPromedio), Num(b.TicketPromedio) },
                new[] { "Unidades", a.Unidades.ToString(), b.Unidades.ToString() },
                new[] { "Cancelados", a.Cancelados.ToString(), b.Cancelados.ToString() },
                new[] { "Cobrado en caja", Num(x.TotalCobrado), "" },
                Array.Empty<string>(),
                new[] { "Medio de pago", "Operaciones", "Importe" },
            };
            filas.AddRange(x.Cobros.Select(c => new[] { TextosPedido.Medio(c.Medio), c.Operaciones.ToString(), Num(c.Importe) }));
            filas.Add([]);
            filas.Add(["Hora", "Pedidos", "Ventas"]);
            filas.AddRange(x.PorHora.Select(h => new[] { h.Etiqueta, h.Pedidos.ToString(), Num(h.Importe) }));
            filas.Add([]);
            filas.Add(["Fecha", "Pedidos", "Ventas"]);
            filas.AddRange(x.PorDia.Select(d => new[] { d.Etiqueta, d.Pedidos.ToString(), Num(d.Importe) }));
            return filas;
        };
    }

    /// <summary>
    /// Aviso de período sin ventas. Si hubo ventas en otra fecha, dice cuándo fue la última
    /// y ofrece un botón para ver un período que la incluya.
    /// </summary>
    private Control SinVentas(DateOnly? ultima)
    {
        var columna = Ui.Columna(8, Ui.Texto("No hubo ventas en este período.", "Subtitulo", true));
        if (ultima is not { } u || (u >= _desde && u <= _hasta))
        {
            columna.AddChild(Ui.Texto("Las ventas aparecen cuando el pedido queda entregado o cerrado.", "TextoSecundario", true));
            return new PanelContainer { ThemeTypeVariation = "TarjetaPlana" }.Con(columna);
        }
        var hoy = Hoy;
        var (clave, desde, hasta, texto) =
            u >= hoy.AddDays(-6) && u <= hoy ? ("7", hoy.AddDays(-6), hoy, "Ver los últimos 7 días")
            : u.Year == hoy.Year && u.Month == hoy.Month ? ("mes", new DateOnly(hoy.Year, hoy.Month, 1), hoy, "Ver este mes")
            : ("otro", u, u > hoy ? u : hoy, $"Ver desde el {u:dd/MM/yyyy}");
        columna.AddChild(Ui.Texto($"La última venta fue el {u:dd/MM/yyyy}. Las ventas cuentan cuando el pedido queda entregado o cerrado.", "TextoSecundario", true));
        var ir = Ui.Boton(texto, () =>
        {
            _rapido = clave;
            (_desde, _hasta) = (desde, hasta);
            _ = CargarAsync();
        });
        ir.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        columna.AddChild(ir);
        return new PanelContainer { ThemeTypeVariation = "TarjetaPlana" }.Con(columna);
    }

    // ------------------------------------------------------------------ productos

    private async Task ProductosAsync(int consulta)
    {
        var r = await new controlReportes().productos(_sucursalId, _desde, _hasta);
        if (!Vigente(consulta)) return;
        if (!r.Exito || r.Valor is null) { MostrarError(r.Error?.Mensaje ?? "No se pudo cargar el reporte de productos."); return; }
        var x = r.Valor;
        Ui.Limpiar(_filas);
        _filas.AddChild(Ui.Texto($"{x.Sucursal} · {Periodo(x.Periodo)}", "Subtitulo"));

        var orden = new OptionButton { CustomMinimumSize = new Vector2(220, 42) };
        var claves = new[] { ("unidades", "Ordenar por unidades"), ("ingresos", "Ordenar por ingresos"), ("margen", "Ordenar por margen") };
        for (var i = 0; i < claves.Length; i++)
        {
            orden.AddItem(claves[i].Item2, i);
            if (claves[i].Item1 == _orden) orden.Select(i);
        }
        var tabla = Ui.Columna(6);
        void Llenar()
        {
            Ui.Limpiar(tabla);
            var lista = _orden switch
            {
                "ingresos" => x.Productos.OrderByDescending(p => p.Ingresos),
                "margen" => x.Productos.OrderByDescending(p => p.Margen ?? decimal.MinValue),
                _ => x.Productos.OrderByDescending(p => p.Unidades),
            };
            tabla.AddChild(FilaTabla(true, "Producto", "Unidades", "Ingresos", "Costo", "Margen", "Margen %"));
            var n = 0;
            foreach (var p in lista)
            {
                var fila = FilaTabla(false, $"{++n}. {p.Producto}", Ui.Entero(p.Unidades), Ui.Precio(p.Ingresos),
                    p.Costo is { } c ? Ui.Precio(c) + (p.CostoEstimado ? " *" : "") : "Sin receta",
                    p.Margen is { } m ? Ui.Precio(m) : "—", Porcentaje(p.MargenPorcentaje));
                fila.TooltipText = p.Categoria + (p.CostoEstimado ? " · * costo estimado con la receta actual" : "");
                tabla.AddChild(fila);
            }
            if (x.Productos.Count == 0) tabla.AddChild(SinVentas(x.UltimaVenta));
        }
        orden.ItemSelected += i => { _orden = claves[(int)i].Item1; Llenar(); };
        Llenar();
        _filas.AddChild(Graficos.Bloque("Ranking de productos", Ui.Columna(10, orden, tabla),
            x.Productos.Any(p => p.CostoEstimado) ? "* Costo estimado con la receta actual (ventas anteriores a que se guardara el costo de cada venta)." : null));

        var masMargen = x.Productos.Where(p => p.Margen is not null).OrderByDescending(p => p.Margen).FirstOrDefault();
        if (masMargen is not null)
            _filas.AddChild(Ui.Texto($"El que más ganancia dejó: {masMargen.Producto} ({Ui.Precio(masMargen.Margen!.Value)} de margen en {Ui.Entero(masMargen.Unidades)} unidades).", "Subtitulo", true));

        _filas.AddChild(Mosaico(
            Graficos.Bloque("Por franja horaria (unidades)", Graficos.Barras(x.PorFranja.Select(f =>
                (f.Etiqueta, (decimal)f.Pedidos, $"{Ui.Entero(f.Pedidos)} u. · {Ui.Precio(f.Importe)}")), 110),
                "Mañana hasta 12 h, mediodía hasta 16 h, tarde hasta 20 h, noche después."),
            Graficos.Bloque("Se venden juntos", x.SeVendenJuntos.Count == 0
                ? Ui.Texto("Todavía no hay pares que se repitan.", "TextoSecundario")
                : Graficos.Barras(x.SeVendenJuntos.Select(p => ($"{p.ProductoA} + {p.ProductoB}", (decimal)p.Pedidos, $"{p.Pedidos} pedidos")), 260, Graficos.Carbon),
                "Productos que aparecen en el mismo pedido (al menos 2 veces).")));

        var sinVentas = Ui.Texto(x.SinVentas.Count == 0 ? "Todos los productos activos tuvieron ventas." : string.Join(" · ", x.SinVentas), "", true);
        _filas.AddChild(Graficos.Bloque($"Sin ventas en el período ({x.SinVentas.Count})", sinVentas, "Productos activos de la carta que no se vendieron: candidatos a revisar o promocionar."));

        _exportar = () =>
        {
            var filas = new List<string[]>
            {
                new[] { "Reporte", "Productos", x.Sucursal, Periodo(x.Periodo) },
                Array.Empty<string>(),
                new[] { "Producto", "Categoría", "Unidades", "Ingresos", "Costo", "Margen", "Margen %", "Costo estimado" },
            };
            filas.AddRange(x.Productos.OrderByDescending(p => p.Unidades).Select(p => new[]
            {
                p.Producto, p.Categoria, p.Unidades.ToString(), Num(p.Ingresos), Num(p.Costo), Num(p.Margen), Num(p.MargenPorcentaje), p.CostoEstimado ? "Sí" : "No",
            }));
            filas.Add([]);
            filas.Add(["Se venden juntos", "", "Pedidos"]);
            filas.AddRange(x.SeVendenJuntos.Select(p => new[] { p.ProductoA, p.ProductoB, p.Pedidos.ToString() }));
            filas.Add([]);
            filas.Add(["Sin ventas"]);
            filas.AddRange(x.SinVentas.Select(s => new[] { s }));
            return filas;
        };
    }

    private static PanelContainer FilaTabla(bool encabezado, string primera, params string[] resto)
    {
        var panel = new PanelContainer { ThemeTypeVariation = encabezado ? "" : "FilaLista" };
        if (encabezado) panel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        var nombre = Ui.Texto(primera, encabezado ? "EtiquetaCampo" : "Subtitulo");
        nombre.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nombre.CustomMinimumSize = new Vector2(200, 0);
        nombre.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        nombre.ClipText = true;
        var fila = Ui.Fila(10, nombre);
        foreach (var t in resto)
        {
            var l = Ui.Texto(t, encabezado ? "EtiquetaCampo" : "");
            l.CustomMinimumSize = new Vector2(110, 0);
            l.HorizontalAlignment = HorizontalAlignment.Right;
            fila.AddChild(l);
        }
        panel.AddChild(fila);
        return panel;
    }

    // ------------------------------------------------------------------ rentabilidad

    private async Task RentabilidadAsync(int consulta)
    {
        var r = await new controlReportes().rentabilidad(_sucursalId, null);
        if (!Vigente(consulta)) return;
        if (!r.Exito || r.Valor is null) { MostrarError(r.Error?.Mensaje ?? "No se pudo cargar la rentabilidad."); return; }
        var todos = r.Valor;
        var lista = string.IsNullOrEmpty(_buscar)
            ? todos
            : todos.Where(x => x.Producto.Contains(_buscar, StringComparison.OrdinalIgnoreCase)
                               || x.Variante.Contains(_buscar, StringComparison.OrdinalIgnoreCase)
                               || x.Lineas.Any(l => l.Insumo.Contains(_buscar, StringComparison.OrdinalIgnoreCase))).ToList();
        Ui.Limpiar(_filas);

        var conCosto = todos.Where(x => x.MargenPorcentaje is not null && !x.CostosIncompletos).ToList();
        _filas.AddChild(Mosaico(
            Graficos.Indicador("Margen promedio", conCosto.Count == 0 ? "—" : Porcentaje(conCosto.Average(x => x.MargenPorcentaje!.Value)), ayuda: "Promedio simple de los tamaños con receta completa."),
            Graficos.Indicador("Sin receta", Ui.Entero(todos.Count(x => x.SinReceta)), ayuda: "No se puede calcular su costo."),
            Graficos.Indicador("Costos incompletos", Ui.Entero(todos.Count(x => x.CostosIncompletos)), ayuda: "Algún insumo de la receta no tiene costo cargado."),
            Graficos.Indicador("Margen bajo (< 50%)", Ui.Entero(conCosto.Count(x => x.MargenPorcentaje < 50)))));

        foreach (var cat in lista.GroupBy(x => x.Categoria))
        {
            var col = Ui.Columna(6, FilaTabla(true, "Producto", "Precio", "Costo", "Margen", "Margen %", ""));
            foreach (var x in cat)
            {
                var item = x;
                var nombre = item.Variante is "" or "Único" or "Unico" ? item.Producto : $"{item.Producto} · {item.Variante}";
                var estado = item.SinReceta ? "Sin receta" : item.CostosIncompletos ? "Incompleto" : item.MargenPorcentaje < 50 ? "Margen bajo" : "";
                var fila = FilaTabla(false, nombre, Ui.Precio(item.Precio), item.Costo is { } c ? Ui.Precio(c) : "—",
                    item.Margen is { } m ? Ui.Precio(m) : "—", Porcentaje(item.MargenPorcentaje), estado);
                if (!item.SinReceta)
                {
                    fila.MouseFilter = MouseFilterEnum.Stop;
                    fila.MouseDefaultCursorShape = CursorShape.PointingHand;
                    fila.TooltipText = "Tocá para ver el costo de cada insumo.";
                    fila.GuiInput += e =>
                    {
                        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) VerReceta(item, nombre);
                    };
                }
                col.AddChild(fila);
            }
            _filas.AddChild(Graficos.Bloque(cat.Key, col));
        }
        if (lista.Count == 0) _filas.AddChild(Ui.Texto("No hay productos que coincidan.", "TextoSecundario"));

        _exportar = () =>
        {
            var filas = new List<string[]>
            {
                new[] { "Reporte", "Costos y rentabilidad", _sucursales.FirstOrDefault(s => s.Id == _sucursalId).Nombre ?? "", Hoy.ToString("dd/MM/yyyy") },
                Array.Empty<string>(),
                new[] { "Categoría", "Producto", "Tamaño", "Precio", "Costo", "Margen", "Margen %", "Sin receta", "Costos incompletos" },
            };
            filas.AddRange(lista.Select(x => new[]
            {
                x.Categoria, x.Producto, x.Variante, Num(x.Precio), Num(x.Costo), Num(x.Margen), Num(x.MargenPorcentaje),
                x.SinReceta ? "Sí" : "No", x.CostosIncompletos ? "Sí" : "No",
            }));
            return filas;
        };
    }

    private static void VerReceta(RentabilidadDto x, string nombre)
    {
        var col = Ui.Columna(6, FilaTabla(true, "Insumo", "Cantidad", "Costo unit.", "Costo"));
        foreach (var l in x.Lineas)
            col.AddChild(FilaTabla(false, l.Insumo, Ui.Cantidad(l.Cantidad, l.Unidad),
                l.CostoUnitario is { } cu ? "$ " + cu.ToString("0.####") : "Sin costo", Ui.Precio(l.Costo)));
        col.AddChild(Ui.Texto($"Costo total: {(x.Costo is { } c ? Ui.Precio(c) : "—")} · Precio: {Ui.Precio(x.Precio)} · Margen: {Porcentaje(x.MargenPorcentaje)}", "Subtitulo", true));
        if (x.CostosIncompletos)
            col.AddChild(Ui.Texto("Algún insumo no tiene costo: cargalo en Inventario o registrá una compra para que el cálculo sea exacto.", "TextoError", true));
        var modal = Modal.Abrir(nombre, col, 640);
        modal.AgregarBoton("Cerrar", modal.Cerrar);
    }

    // ------------------------------------------------------------------ complementarios

    private async Task ComplementariosAsync(int consulta)
    {
        var r = await new controlReportes().complementarios(_sucursalId, _desde, _hasta);
        if (!Vigente(consulta)) return;
        if (!r.Exito || r.Valor is null) { MostrarError(r.Error?.Mensaje ?? "No se pudo cargar el reporte."); return; }
        var x = r.Valor;
        Ui.Limpiar(_filas);
        _filas.AddChild(Ui.Texto($"{x.Sucursal} · {Periodo(x.Periodo)}", "Subtitulo"));

        _filas.AddChild(Graficos.Bloque("Inventario y mermas", Ui.Columna(10,
            Mosaico(Graficos.Indicador("Valor de mermas", Ui.Precio(x.MermasValor)), Graficos.Indicador("Productos desechados", Ui.Entero(x.ProductosDesechados))),
            Graficos.Barras(x.Mermas.Take(10).Select(m => (m.Nombre, m.Valor, Ui.Precio(m.Valor))), 200, Graficos.Carbon))));

        _filas.AddChild(Graficos.Bloque("Compras recibidas", Ui.Columna(10,
            Graficos.Indicador("Total comprado", Ui.Precio(x.ComprasValor)),
            Graficos.Barras(x.ComprasPorProveedor.Select(c => (c.Nombre, c.Valor, $"{Ui.Precio(c.Valor)} · {c.Cantidad:0} órdenes")), 200))));

        _filas.AddChild(Graficos.Bloque("Fidelización", Ui.Columna(10,
            Mosaico(Graficos.Indicador("Puntos ganados", Ui.Entero(x.PuntosGanados)), Graficos.Indicador("Puntos canjeados", Ui.Entero(x.PuntosCanjeados)),
                Graficos.Indicador("Puntos vencidos", Ui.Entero(x.PuntosVencidos))),
            Graficos.Barras(x.CanjesPorRecompensa.Select(c => (c.Nombre, c.Cantidad, $"{c.Cantidad:0} canjes")), 200)),
            "Los puntos son de todas las sucursales."));

        var promos = x.Promociones ?? [];
        _filas.AddChild(Graficos.Bloque("Promociones", promos.Count == 0
                ? Ui.Texto("No se aplicaron promociones en pedidos entregados de este período.", "TextoSecundario", true)
                : Ui.Columna(10,
                    Mosaico(Graficos.Indicador("Descontado por promociones", Ui.Precio(promos.Sum(p => p.Valor))),
                        Graficos.Indicador("Veces que se aplicaron", Ui.Entero((int)promos.Sum(p => p.Cantidad)))),
                    Graficos.Barras(promos.Select(p => (p.Nombre, p.Valor, $"{Ui.Precio(p.Valor)} · {p.Cantidad:0} usos")), 200)),
            "Cuántas veces se usó cada una y cuánto representó, en pedidos entregados o cerrados."));

        _filas.AddChild(Graficos.Bloque("Clientes registrados", Mosaico(
            Graficos.Indicador("Nuevos", Ui.Entero(x.ClientesNuevos), ayuda: "Cuentas creadas en el período."),
            Graficos.Indicador("Con compras", Ui.Entero(x.ClientesConCompras)),
            Graficos.Indicador("Recurrentes", Ui.Entero(x.ClientesRecurrentes), ayuda: "Compraron 2 veces o más en el período."),
            Graficos.Indicador("Ticket promedio", Ui.Precio(x.TicketPromedioClientes), ayuda: "De los pedidos con cliente identificado."))));

        _filas.AddChild(Graficos.Bloque("Caja", Mosaico(
            Graficos.Indicador("Turnos cerrados", Ui.Entero(x.TurnosCaja)),
            Graficos.Indicador("Sobrantes", Ui.Precio(x.Sobrantes)),
            Graficos.Indicador("Faltantes", Ui.Precio(x.Faltantes)),
            Graficos.Indicador("Ingresos manuales", Ui.Precio(x.Ingresos)),
            Graficos.Indicador("Egresos manuales", Ui.Precio(x.Egresos)))));

        _exportar = () =>
        {
            var filas = new List<string[]>
            {
                new[] { "Reporte", "Complementarios", x.Sucursal, Periodo(x.Periodo) },
                Array.Empty<string>(),
                new[] { "Indicador", "Valor" },
                new[] { "Valor de mermas", Num(x.MermasValor) },
                new[] { "Productos desechados", x.ProductosDesechados.ToString() },
                new[] { "Total comprado", Num(x.ComprasValor) },
                new[] { "Puntos ganados", x.PuntosGanados.ToString() },
                new[] { "Puntos canjeados", x.PuntosCanjeados.ToString() },
                new[] { "Puntos vencidos", x.PuntosVencidos.ToString() },
                new[] { "Clientes nuevos", x.ClientesNuevos.ToString() },
                new[] { "Clientes con compras", x.ClientesConCompras.ToString() },
                new[] { "Clientes recurrentes", x.ClientesRecurrentes.ToString() },
                new[] { "Ticket promedio clientes", Num(x.TicketPromedioClientes) },
                new[] { "Turnos de caja cerrados", x.TurnosCaja.ToString() },
                new[] { "Sobrantes", Num(x.Sobrantes) },
                new[] { "Faltantes", Num(x.Faltantes) },
                new[] { "Ingresos manuales", Num(x.Ingresos) },
                new[] { "Egresos manuales", Num(x.Egresos) },
                Array.Empty<string>(),
                new[] { "Merma", "Cantidad", "Valor" },
            };
            filas.AddRange(x.Mermas.Select(m => new[] { m.Nombre, Num(m.Cantidad), Num(m.Valor) }));
            filas.Add([]);
            filas.Add(["Promoción", "Usos", "Descuento"]);
            filas.AddRange((x.Promociones ?? []).Select(p => new[] { p.Nombre, Num(p.Cantidad), Num(p.Valor) }));
            filas.Add([]);
            filas.Add(["Proveedor", "Órdenes", "Valor"]);
            filas.AddRange(x.ComprasPorProveedor.Select(c => new[] { c.Nombre, Num(c.Cantidad), Num(c.Valor) }));
            return filas;
        };
    }

    // ------------------------------------------------------------------ exportar

    /// <summary>Números con coma decimal y sin separador de miles, como los lee Excel en español.</summary>
    private static string Num(decimal? valor) => valor is { } v ? v.ToString("0.##", Ui.Argentina) : "";

    private void Exportar()
    {
        if (_exportar is null)
        {
            Modal.Abrir("Exportar", Ui.Texto("Esperá a que termine de cargar el reporte.", "", true), 400).AgregarBoton("Entendido", Modal.CerrarTodos);
            return;
        }
        var csv = new StringBuilder();
        foreach (var fila in _exportar())
            csv.AppendLine(string.Join(";", fila.Select(Celda)));
        DirAccess.MakeDirRecursiveAbsolute("user://reportes");
        var nombre = _vista switch { Vista.Resumen => "resumen", Vista.Productos => "productos", Vista.Rentabilidad => "rentabilidad", _ => "complementarios" };
        var ruta = _vista == Vista.Rentabilidad
            ? $"user://reportes/{nombre}-{DateTime.Now:yyyyMMdd-HHmm}.csv"
            : $"user://reportes/{nombre}-{_desde:yyyyMMdd}-{_hasta:yyyyMMdd}.csv";
        using (var archivo = FileAccess.Open(ruta, FileAccess.ModeFlags.Write))
        {
            if (archivo is null)
            {
                var m = Modal.Abrir("Exportar", Ui.Texto("No se pudo guardar el archivo (¿está abierto en Excel?). Cerralo y probá de nuevo.", "", true), 420);
                m.AgregarBoton("Entendido", m.Cerrar);
                return;
            }
            // BOM para que Excel reconozca los acentos.
            archivo.StoreBuffer(Encoding.UTF8.GetPreamble());
            archivo.StoreBuffer(Encoding.UTF8.GetBytes(csv.ToString()));
        }
        var completa = ProjectSettings.GlobalizePath(ruta);
        if (OS.ShellOpen(completa) != Godot.Error.Ok)
        {
            var m = Modal.Abrir("Reporte exportado", Ui.Texto($"Se guardó en:\n{completa}", "", true), 520);
            m.AgregarBoton("Entendido", m.Cerrar);
        }
    }

    private static string Celda(string texto) =>
        texto.IndexOfAny([';', '"', '\n']) >= 0 ? "\"" + texto.Replace("\"", "\"\"") + "\"" : texto;
}
