using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Inventario de la sucursal: existencias de cada insumo (con su mínimo y
/// el próximo vencimiento), alertas, movimientos y recetas. Desde acá se
/// cuenta el stock (conteo físico), se registran mermas y se editan las
/// recetas que descuentan el stock al vender.
/// </summary>
public partial class SeccionInventario : VBoxContainer
{
    private enum Pestana { Existencias, Alertas, Movimientos, Recetas }

    private OptionButton _sucursal = null!;
    private HBoxContainer _pestanas = null!;
    private HFlowContainer _barra = null!;
    private Label _ayuda = null!;
    private VBoxContainer _filas = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private Pestana _pestana = Pestana.Existencias;
    private IReadOnlyList<ExistenciaDto> _existencias = [];
    private string _filtro = "";
    private string? _categoriaInsumos;
    private int _estadoInsumos;
    private string _filtroRecetas = "";
    private string? _categoriaRecetas;
    private int _estadoRecetas;
    private long? _insumoRecetas;
    private RecetasDto? _recetas;
    private string? _tipoMovimiento;
    private long? _insumoMovimientos;
    private int _consulta;

    private static bool Gestiona => Sesion.Instancia.Tiene("inventario.gestionar");
    private static bool Ajusta => Sesion.Instancia.Tiene("inventario.ajustar");
    private static bool EditaRecetas => Sesion.Instancia.Tiene("recetas.gestionar");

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
        foreach (var (p, texto) in new[] { (Pestana.Existencias, "Existencias"), (Pestana.Alertas, "Alertas"), (Pestana.Movimientos, "Movimientos"),
                     (Pestana.Recetas, "Recetas") })
        {
            if (p == Pestana.Recetas && !Sesion.Instancia.Tiene("recetas.ver")) continue;
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = p == _pestana };
            var pestana = p;
            b.Pressed += () => { _pestana = pestana; _ = CargarAsync(); };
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

    /// <summary>Vuelve a mostrar la pestaña actual (por ejemplo, desde una prueba o después de un cambio).</summary>
    public void IrA(string pestana)
    {
        _pestana = Enum.Parse<Pestana>(pestana);
        foreach (var b in _pestanas.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.Text == pestana);
        _ = CargarAsync();
    }

    private async Task CargarAsync()
    {
        if (_sucursalId is not { } sucursalId) return;
        var consulta = ++_consulta;
        Ui.Limpiar(_barra);
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        switch (_pestana)
        {
            case Pestana.Existencias:
            {
                var r = await new controlInventario().existencias(sucursalId);
                if (consulta != _consulta || !IsInsideTree()) return;
                if (!Mostrar(r)) return;
                _existencias = r.Valor!;
                DibujarExistencias();
                break;
            }
            case Pestana.Alertas:
            {
                var r = await new controlInventario().alertas(sucursalId);
                if (consulta != _consulta || !IsInsideTree()) return;
                if (!Mostrar(r)) return;
                DibujarAlertas(r.Valor!);
                break;
            }
            case Pestana.Movimientos:
            {
                var r = await new controlInventario().movimientos(sucursalId, _insumoMovimientos, _tipoMovimiento, null, 100);
                if (consulta != _consulta || !IsInsideTree()) return;
                if (!Mostrar(r)) return;
                DibujarMovimientos(r.Valor!);
                break;
            }
            case Pestana.Recetas:
            {
                var r = await new controlInventario().recetas();
                if (consulta != _consulta || !IsInsideTree()) return;
                if (!Mostrar(r)) return;
                _recetas = r.Valor!;
                DibujarRecetas(_recetas);
                break;
            }
        }
    }

    private bool Mostrar<T>(Resultado<T> r)
    {
        Ui.Limpiar(_filas);
        if (r.Exito) return true;
        _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje));
        return false;
    }

    private static PanelContainer Panel(Control contenido, string variacion = "FilaLista")
    {
        var p = new PanelContainer { ThemeTypeVariation = variacion };
        p.AddChild(contenido);
        return p;
    }

    private static string NombreEstado(string estado) => estado switch
    {
        "BAJO" => "Stock bajo",
        "SIN_STOCK" => "Sin stock",
        "NEGATIVO" => "Negativo: contalo",
        _ => "",
    };

    // =================================================================
    // Existencias
    // =================================================================

    private static readonly string[] EstadosInsumo = ["Todos", "Stock bajo o sin stock", "Vence pronto", "No está en ninguna receta", "Dados de baja"];

    private void DibujarExistencias()
    {
        _ayuda.Text = "El stock baja solo con cada pedido entregado (según las recetas) y con lo que barra o cocina desechan. "
                      + "Para cargar el stock real, usá «Contar»: la diferencia queda registrada como ajuste.";
        var buscar = new LineEdit { PlaceholderText = "Buscar insumo o categoría", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(240, 46), Text = _filtro, Name = "Buscar" };
        buscar.TextChanged += t => { _filtro = t; DibujarListaExistencias(); };
        _barra.AddChild(buscar);
        var categorias = _existencias.Select(e => e.Categoria).Distinct().OrderBy(c => c).ToList();
        _barra.AddChild(Selector("FiltroCategoria", ["Todas las categorías", .. categorias],
            _categoriaInsumos is null ? 0 : categorias.IndexOf(_categoriaInsumos) + 1,
            i => { _categoriaInsumos = i == 0 ? null : categorias[i - 1]; DibujarListaExistencias(); }));
        _barra.AddChild(Selector("FiltroEstado", EstadosInsumo, _estadoInsumos, i => { _estadoInsumos = i; DibujarListaExistencias(); }));
        if (Gestiona) _barra.AddChild(Ui.Boton("Nuevo insumo", () => EditarInsumo(null)));
        DibujarListaExistencias();
    }

    /// <summary>Un desplegable de filtro que recuerda la opción elegida.</summary>
    private static OptionButton Selector(string nombre, IEnumerable<string> opciones, int elegida, Action<int> alElegir)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(200, 46), Name = nombre };
        foreach (var x in opciones) o.AddItem(x);
        o.Select(Math.Clamp(elegida, 0, o.ItemCount - 1));
        o.ItemSelected += i => alElegir((int)i);
        return o;
    }

    private bool PasaFiltroEstado(ExistenciaDto e) => _estadoInsumos switch
    {
        1 => e.Activo && e.Estado != "OK",
        2 => e.ProximoVencimiento is { } v && v <= DateOnly.FromDateTime(DateTime.Today.AddDays(3)),
        3 => e.Activo && e.UsadoEnRecetas == 0,
        4 => !e.Activo,
        _ => true,
    };

    private void DibujarListaExistencias()
    {
        Ui.Limpiar(_filas);
        var filtro = Normalizar(_filtro);
        var visibles = _existencias
            .Where(e => filtro.Length == 0 || Normalizar(e.Nombre + " " + e.Categoria).Contains(filtro))
            .Where(e => _categoriaInsumos is null || e.Categoria == _categoriaInsumos)
            .Where(PasaFiltroEstado)
            .ToList();
        _filas.AddChild(Ui.Texto(visibles.Count == 1 ? "1 insumo" : $"{visibles.Count} insumos", "TextoSecundario"));
        foreach (var grupo in visibles.GroupBy(e => e.Categoria))
        {
            _filas.AddChild(Ui.Texto(grupo.Key, "Subtitulo"));
            foreach (var e in grupo) _filas.AddChild(CrearFila(e));
        }
        if (visibles.Count == 0) _filas.AddChild(Ui.Texto("No hay insumos que coincidan con el filtro.", "TextoSecundario", true));
    }

    private Control CrearFila(ExistenciaDto e)
    {
        var titulo = Ui.Fila(8, Ui.Texto(e.Nombre, "", true));
        if (NombreEstado(e.Estado) is { Length: > 0 } estado)
            titulo.AddChild(Ui.Insignia(estado, e.Estado == "BAJO" ? "InsigniaRosa" : "InsigniaError"));
        if (!e.Activo) titulo.AddChild(Ui.Insignia("No se usa", "InsigniaApagada"));
        var detalle = $"Hay {Ui.Cantidad(e.Cantidad, e.Unidad)}" + (e.Minimo > 0 ? $" · mínimo {Ui.Cantidad(e.Minimo, e.Unidad)}" : "")
                      + (e.ProximoVencimiento is { } v ? $" · vence {v:dd/MM/yyyy}" : "")
                      + (e.UsadoEnRecetas == 0 ? " · no está en ninguna receta" : "");
        var datos = Ui.Columna(2, titulo, Ui.Texto(detalle, "TextoSecundario", true));
        datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var fila = Ui.Fila(8, datos);
        if (Ajusta) fila.AddChild(Ui.Boton("Contar", () => Contar(e), "BotonSecundario"));
        if (Gestiona) fila.AddChild(Ui.Boton("Merma", () => Merma(e), "BotonSecundario"));
        var mas = new MenuButton { Text = "Más", ThemeTypeVariation = "BotonEnlace", Flat = false };
        var popup = mas.GetPopup();
        popup.AddItem("Movimientos", 0);
        if (Gestiona) { popup.AddItem("Mínimo", 1); popup.AddItem("Editar", 2); }
        popup.IdPressed += id =>
        {
            switch (id)
            {
                case 0:
                    _insumoMovimientos = e.InsumoId;
                    IrA("Movimientos");
                    break;
                case 1: Minimo(e); break;
                case 2: EditarInsumo(e); break;
            }
        };
        fila.AddChild(mas);
        foreach (var b in fila.GetChildren().OfType<Button>()) b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var panel = Panel(fila);
        panel.Name = "Insumo" + e.InsumoId;
        return panel;
    }

    private (VBoxContainer Cont, LineEdit Campo, Label Error) CampoCantidad(string etiqueta, string unidad, decimal? valor = null)
    {
        var (c, campo, error) = Ui.Campo($"{etiqueta} (en {Ui.Unidad(unidad)})");
        if (valor is { } v) campo.Text = Ui.NumeroEditable(v);
        return (c, campo, error);
    }

    private void Contar(ExistenciaDto e)
    {
        var (cCant, cantidad, eCant) = CampoCantidad("Cuánto hay", e.Unidad);
        var (cVence, vence, eVence) = Ui.Campo("Vence (opcional, dd/mm/aaaa)", "Si entró mercadería con vencimiento");
        var (cMotivo, motivo, eMotivo) = Ui.Campo("Motivo", "Conteo semanal");
        motivo.Text = "Conteo";
        var contenido = Ui.Columna(12,
            Ui.Texto($"El sistema tiene {Ui.Cantidad(e.Cantidad, e.Unidad)}. Contá lo que hay de verdad: la diferencia queda registrada como ajuste.", "", true),
            cCant, cVence, cMotivo);
        var modal = Modal.Abrir($"Contar: {e.Nombre}", contenido, 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("cantidadContada", cantidad, eCant).Agregar("venceEn", vence, eVence).Agregar("motivo", motivo, eMotivo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar conteo", async () =>
        {
            formulario.Limpiar();
            if (!Ui.LeerPrecio(cantidad.Text, out var valor)) { formulario.MarcarCampo("cantidadContada", "Escribí un número."); return; }
            if (!Ui.LeerFecha(vence.Text, out var fecha)) { formulario.MarcarCampo("venceEn", "Escribí la fecha como 25/12/2026."); return; }
            var r = await new controlInventario().ajuste(new PeticionAjuste(SucursalId: _sucursalId, InsumoId: e.InsumoId, CantidadContada: valor, Motivo: motivo.Text.Trim(), VenceEn: fecha));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            var dif = valor - e.Cantidad;
            Navegacion.Instancia.MostrarAviso(dif == 0 ? $"{e.Nombre}: coincide." :
                $"{e.Nombre}: {(dif > 0 ? "+" : "")}{Ui.Cantidad(dif, e.Unidad)} (ahora hay {Ui.Cantidad(valor, e.Unidad)}).", TipoAviso.Exito);
            await CargarAsync();
        });
    }

    private void Merma(ExistenciaDto e)
    {
        var (cCant, cantidad, eCant) = CampoCantidad("Cuánto se tiró", e.Unidad);
        var (cMotivo, motivo, eMotivo) = Ui.Campo("Motivo", "Se venció, se cayó…");
        motivo.MaxLength = 200;
        var modal = Modal.Abrir($"Merma: {e.Nombre}", Ui.Columna(12, cCant, cMotivo,
            Ui.Texto("Si algo salió mal en barra o cocina, usá «Desechar» en la comanda: descuenta la receta completa.", "TextoSecundario", true)), 500);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("cantidad", cantidad, eCant).Agregar("motivo", motivo, eMotivo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Registrar merma", async () =>
        {
            formulario.Limpiar();
            if (!Ui.LeerPrecio(cantidad.Text, out var valor)) { formulario.MarcarCampo("cantidad", "Escribí un número."); return; }
            var r = await new controlInventario().merma(new PeticionMerma(SucursalId: _sucursalId, InsumoId: e.InsumoId, Cantidad: valor, Motivo: motivo.Text.Trim()));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"Merma de {Ui.Cantidad(valor, e.Unidad)} de {e.Nombre} registrada.", TipoAviso.Exito);
            await CargarAsync();
        }, "BotonPeligro");
    }

    private void Minimo(ExistenciaDto e)
    {
        var (cMin, minimo, eMin) = CampoCantidad("Mínimo", e.Unidad, e.Minimo);
        var modal = Modal.Abrir($"Mínimo: {e.Nombre}", Ui.Columna(12, cMin,
            Ui.Texto("Cuando el stock llega al mínimo aparece en Alertas y en la sugerencia de compra. 0 = sin aviso.", "TextoSecundario", true)), 460);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("minimo", minimo, eMin);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar", async () =>
        {
            formulario.Limpiar();
            if (!Ui.LeerPrecio(minimo.Text, out var valor)) { formulario.MarcarCampo("minimo", "Escribí un número."); return; }
            var r = await new controlInventario().minimo(e.InsumoId, new PeticionMinimo(SucursalId: _sucursalId, Minimo: valor));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            await CargarAsync();
        });
    }

    private static readonly string[] Unidades = ["G", "ML", "UNIDAD"];

    private void EditarInsumo(ExistenciaDto? e)
    {
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Vasos 12 oz");
        nombre.Text = e?.Nombre ?? "";
        var (cCat, categoria, eCat) = Ui.Campo("Categoría", "Descartables");
        categoria.Text = e?.Categoria ?? "";
        var unidad = new OptionButton { CustomMinimumSize = new Vector2(220, 46) };
        unidad.AddItem("Gramos (g)");
        unidad.AddItem("Mililitros (ml)");
        unidad.AddItem("Unidades");
        unidad.Select(Math.Max(0, Array.IndexOf(Unidades, e?.Unidad ?? "UNIDAD")));
        var (cCosto, costo, eCosto) = Ui.Campo("Costo por unidad (opcional)", "Por g, ml o unidad");
        costo.Text = e?.CostoUnitario is { } c ? Ui.NumeroEditable(c) : "";
        var activo = new CheckBox { Text = "Se usa", ButtonPressed = e?.Activo ?? true };
        var contenido = Ui.Columna(12, cNombre, cCat, Ui.Columna(6, Ui.Texto("Unidad", "EtiquetaCampo"), unidad), cCosto, activo,
            Ui.Texto("El costo se actualiza solo con cada compra recibida.", "TextoSecundario", true));
        var modal = Modal.Abrir(e is null ? "Nuevo insumo" : $"Editar {e.Nombre}", contenido, 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("categoria", categoria, eCat).Agregar("costoUnitario", costo, eCosto);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(e is null ? "Crear insumo" : "Guardar", async () =>
        {
            formulario.Limpiar();
            decimal? valorCosto = null;
            if (costo.Text.Trim().Length > 0)
            {
                if (!Ui.LeerPrecio(costo.Text, out var v)) { formulario.MarcarCampo("costoUnitario", "Escribí un número."); return; }
                valorCosto = v;
            }
            var cuerpo = new PeticionInsumo(Nombre: nombre.Text.Trim(), Categoria: categoria.Text.Trim(), Unidad: Unidades[unidad.Selected], CostoUnitario: valorCosto, Activo: activo.ButtonPressed);
            var r = e is null
                ? await new controlInventario().crearInsumo(_sucursalId ?? 0, cuerpo)
                : await new controlInventario().actualizarInsumo(e.InsumoId, _sucursalId ?? 0, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(e is null ? $"\"{r.Valor!.Nombre}\" agregado." : "Insumo guardado.", TipoAviso.Exito);
            await CargarAsync();
        });
    }

    // =================================================================
    // Alertas y movimientos
    // =================================================================

    private void DibujarAlertas(AlertasInventarioDto a)
    {
        _ayuda.Text = $"Lo que está en el mínimo o sin stock, y lo que vence en los próximos 3 días.";
        _filas.AddChild(Ui.Texto($"Stock bajo ({a.StockBajo.Count})", "Titulo"));
        if (a.StockBajo.Count == 0) _filas.AddChild(Ui.Texto("Todo en orden.", "TextoSecundario"));
        foreach (var e in a.StockBajo) _filas.AddChild(CrearFila(e));
        _filas.AddChild(Ui.Texto($"Vencimientos ({a.Vencimientos.Count})", "Titulo"));
        if (a.Vencimientos.Count == 0) _filas.AddChild(Ui.Texto("No hay nada por vencer.", "TextoSecundario"));
        foreach (var l in a.Vencimientos)
        {
            var fila = Ui.Fila(8, Ui.Texto($"{l.Insumo}: {Ui.Cantidad(l.Restante, l.Unidad)}", "", true),
                Ui.Insignia(l.Vencido ? $"Venció el {l.VenceEn:dd/MM}" : $"Vence el {l.VenceEn:dd/MM}", l.Vencido ? "InsigniaError" : "InsigniaRosa"));
            _filas.AddChild(Panel(fila));
        }
    }

    private static string NombreTipo(string tipo) => tipo switch
    {
        "COMPRA" => "Compra",
        "VENTA" => "Venta",
        "MERMA" => "Merma",
        "AJUSTE" => "Ajuste",
        _ => tipo,
    };

    private void DibujarMovimientos(Paginado<MovimientoInventarioDto> p)
    {
        var insumo = _insumoMovimientos is { } id ? _existencias.FirstOrDefault(e => e.InsumoId == id)?.Nombre : null;
        _ayuda.Text = (insumo is null ? "Todos los movimientos de la sucursal" : $"Movimientos de {insumo}") + ", del más nuevo al más viejo (últimos 100).";
        var grupo = new ButtonGroup();
        foreach (var (tipo, texto) in new[] { ((string?)null, "Todos"), ("VENTA", "Ventas"), ("MERMA", "Mermas"), ("COMPRA", "Compras"), ("AJUSTE", "Ajustes") })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = tipo == _tipoMovimiento };
            var t = tipo;
            b.Pressed += () => { _tipoMovimiento = t; _ = CargarAsync(); };
            _barra.AddChild(b);
        }
        if (_insumoMovimientos is not null)
            _barra.AddChild(Ui.Boton("Ver todos los insumos", () => { _insumoMovimientos = null; _ = CargarAsync(); }, "BotonEnlace"));
        if (p.Elementos.Count == 0) _filas.AddChild(Ui.Texto("No hay movimientos.", "TextoSecundario"));
        foreach (var m in p.Elementos)
        {
            var origen = m.PedidoNumero is { } n ? $" · pedido #{n}" : m.OrdenId is { } o ? $" · orden #{o}" : "";
            var texto = $"{m.CreadoEn.ToLocalTime():dd/MM HH:mm} · {m.Insumo}: {(m.Cantidad > 0 ? "+" : "")}{Ui.Cantidad(m.Cantidad, m.Unidad)}"
                        + $" → {Ui.Cantidad(m.ExistenciaDespues, m.Unidad)}{origen}";
            var detalle = string.Join(" · ", new[] { m.Motivo, m.Usuario }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var col = Ui.Columna(2, Ui.Texto(texto, "", true));
            if (detalle.Length > 0) col.AddChild(Ui.Texto(detalle, "TextoSecundario", true));
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var fila = Ui.Fila(8, col, Ui.Insignia(NombreTipo(m.Tipo), m.Tipo switch
            {
                "COMPRA" => "Insignia",
                "MERMA" => "InsigniaError",
                "AJUSTE" => "InsigniaRosa",
                _ => "InsigniaApagada",
            }));
            _filas.AddChild(Panel(fila));
        }
    }

    // =================================================================
    // Recetas
    // =================================================================

    private static readonly string[] EstadosReceta = ["Con y sin receta", "Sin receta", "Con receta"];

    private static bool SinReceta(ProductoRecetaDto p) => p.Variantes.Any(v => v.Activa && v.Lineas.Count == 0);

    private void DibujarRecetas(RecetasDto r)
    {
        _ayuda.Text = "Cuánto lleva cada tamaño de cada producto. Al entregar un pedido se descuenta esto del stock, con las opciones que eligió el cliente."
                      + (EditaRecetas ? "" : " (Para cambiarlas hace falta el permiso «Gestionar recetas».)");
        var buscar = new LineEdit { PlaceholderText = "Buscar producto, opción o insumo", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(240, 46),
            Text = _filtroRecetas, Name = "Buscar" };
        _barra.AddChild(buscar);
        const string Opciones = "Opciones (leche, extras…)";
        var categorias = r.Productos.Select(p => p.Categoria).Distinct().ToList();
        if (r.Complementos.Count > 0) categorias.Add(Opciones);
        var usados = r.Productos.SelectMany(p => p.Variantes).SelectMany(v => v.Lineas).Concat(r.Complementos.SelectMany(c => c.Lineas))
            .Select(l => l.InsumoId).ToHashSet();
        var insumos = r.Insumos.Where(i => usados.Contains(i.Id)).OrderBy(i => i.Nombre).ToList();
        var lista = Ui.Columna(8);
        _filas.AddChild(lista);
        _barra.AddChild(Selector("FiltroCategoria", ["Todas las categorías", .. categorias],
            _categoriaRecetas is null ? 0 : categorias.IndexOf(_categoriaRecetas) + 1,
            i => { _categoriaRecetas = i == 0 ? null : categorias[i - 1]; Dibujar(); }));
        _barra.AddChild(Selector("FiltroEstado", EstadosReceta, _estadoRecetas, i => { _estadoRecetas = i; Dibujar(); }));
        _barra.AddChild(Selector("FiltroInsumo", ["Con cualquier insumo", .. insumos.Select(i => "Con " + i.Nombre)],
            _insumoRecetas is { } elegido ? insumos.FindIndex(i => i.Id == elegido) + 1 : 0,
            i => { _insumoRecetas = i == 0 ? null : insumos[i - 1].Id; Dibujar(); }));
        if (EditaRecetas) _barra.AddChild(Ui.Boton("Nueva receta", () => NuevaReceta(r)));

        bool Coincide(IEnumerable<LineaRecetaDto> lineas, string filtro, params string?[] textos) =>
            (filtro.Length == 0 || Normalizar(string.Join(" ", textos.Concat(lineas.SelectMany(l => new[] { l.Insumo, l.Reemplaza })))).Contains(filtro))
            && (_insumoRecetas is not { } id || lineas.Any(l => l.InsumoId == id || l.ReemplazaInsumoId == id));

        void Dibujar()
        {
            Ui.Limpiar(lista);
            var filtro = Normalizar(_filtroRecetas);
            var productos = r.Productos
                .Where(p => _categoriaRecetas is null || p.Categoria == _categoriaRecetas)
                .Where(p => _estadoRecetas == 0 || SinReceta(p) == (_estadoRecetas == 1))
                .Where(p => Coincide(p.Variantes.SelectMany(v => v.Lineas), filtro, p.Nombre, p.Categoria))
                .ToList();
            var opciones = r.Complementos
                .Where(_ => _categoriaRecetas is null || _categoriaRecetas == Opciones)
                .Where(c => _estadoRecetas == 0 || (c.Lineas.Count == 0) == (_estadoRecetas == 1))
                .Where(c => Coincide(c.Lineas, filtro, c.Nombre, c.Grupo))
                .ToList();
            lista.AddChild(Ui.Texto($"{productos.Count} {(productos.Count == 1 ? "producto" : "productos")} · {opciones.Count} {(opciones.Count == 1 ? "opción" : "opciones")}",
                "TextoSecundario"));
            foreach (var grupo in productos.GroupBy(p => p.Categoria))
            {
                lista.AddChild(Ui.Texto(grupo.Key, "Subtitulo"));
                foreach (var p in grupo)
                {
                    var titulo = Ui.Fila(8, Ui.Texto(p.Nombre, "Subtitulo", true));
                    if (!p.Activo) titulo.AddChild(Ui.Insignia("No se vende", "InsigniaApagada"));
                    if (SinReceta(p)) titulo.AddChild(Ui.Insignia("Falta receta", "InsigniaError"));
                    if (EditaRecetas)
                    {
                        var producto = p;
                        var b = Ui.Boton(p.Variantes.All(v => v.Lineas.Count == 0) ? "Cargar receta" : "Editar", () =>
                            EditorReceta.AbrirProducto(producto, r.Insumos, () => _ = CargarAsync()), "BotonEnlace");
                        b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                        b.Name = "Editar";
                        titulo.AddChild(b);
                    }
                    var col = Ui.Columna(4, titulo);
                    foreach (var v in p.Variantes.Where(v => v.Activa || v.Lineas.Count > 0))
                    {
                        var texto = v.Lineas.Count == 0 ? "Sin receta: no descuenta stock"
                            : string.Join(" · ", v.Lineas.Select(l => $"{Ui.Cantidad(l.Cantidad, l.Unidad)} {l.Insumo}"));
                        col.AddChild(Ui.Texto((p.Variantes.Count > 1 ? v.Nombre + ": " : "") + texto, v.Lineas.Count == 0 ? "TextoError" : "", true));
                    }
                    var panel = Panel(col);
                    panel.Name = "Producto" + p.ProductoId;
                    lista.AddChild(panel);
                }
            }
            if (opciones.Count > 0) lista.AddChild(Ui.Texto(Opciones, "Titulo"));
            foreach (var grupo in opciones.GroupBy(c => c.Grupo))
            {
                lista.AddChild(Ui.Texto(grupo.Key, "Subtitulo"));
                foreach (var c in grupo)
                {
                    var texto = c.Lineas.Count == 0 ? "No cambia la receta"
                        : string.Join(" · ", c.Lineas.Select(l => l.ReemplazaInsumoId is null ? $"suma {Ui.Cantidad(l.Cantidad, l.Unidad)} {l.Insumo}" : $"{l.Insumo} en lugar de {l.Reemplaza}"));
                    var fila = Ui.Fila(8, Ui.Texto($"{c.Nombre}: {texto}", "", true));
                    if (EditaRecetas)
                    {
                        var opcion = c;
                        var b = Ui.Boton("Editar", () => EditorReceta.AbrirOpcion(opcion, r.Insumos, () => _ = CargarAsync()), "BotonEnlace");
                        b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                        fila.AddChild(b);
                    }
                    var panel = Panel(fila);
                    panel.Name = "Opcion" + c.ComplementoId;
                    lista.AddChild(panel);
                }
            }
            if (productos.Count == 0 && opciones.Count == 0) lista.AddChild(Ui.Texto("No hay recetas que coincidan con el filtro.", "TextoSecundario", true));
        }

        buscar.TextChanged += t => { _filtroRecetas = t; Dibujar(); };
        Dibujar();
    }

    /// <summary>Elegir un producto que todavía no tiene receta y cargársela.</summary>
    private void NuevaReceta(RecetasDto r)
    {
        var sinReceta = r.Productos.Where(p => p.Activo && SinReceta(p)).OrderBy(p => p.Categoria).ThenBy(p => p.Nombre).ToList();
        if (sinReceta.Count == 0)
        {
            Navegacion.Instancia.MostrarAviso("Todos los productos que se venden ya tienen receta. Para cambiar una, usá «Editar».", TipoAviso.Informacion);
            return;
        }
        var producto = new OptionButton { CustomMinimumSize = new Vector2(0, 46), SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Producto" };
        string? categoria = null;
        for (var i = 0; i < sinReceta.Count; i++)
        {
            var p = sinReceta[i];
            if (p.Categoria != categoria) { categoria = p.Categoria; producto.AddSeparator(categoria); }
            var faltan = p.Variantes.Where(v => v.Activa && v.Lineas.Count == 0).Select(v => v.Nombre).ToList();
            var parcial = p.Variantes.Any(v => v.Lineas.Count > 0);
            producto.AddItem(p.Nombre + (parcial ? $" (le falta: {string.Join(", ", faltan)})" : ""), i);
        }
        producto.Select(producto.GetItemIndex(0));
        var modal = Modal.Abrir("Nueva receta", Ui.Columna(12,
            Ui.Texto($"Productos sin receta ({sinReceta.Count}). Elegí uno y cargá qué insumos lleva.", "", true),
            Ui.Columna(6, Ui.Texto("Producto", "EtiquetaCampo"), producto)), 560);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Seguir", () =>
        {
            var elegido = sinReceta[Math.Max(0, producto.GetSelectedId())];
            modal.Cerrar();
            EditorReceta.AbrirProducto(elegido, r.Insumos, () => _ = CargarAsync());
        });
    }

    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sb = new StringBuilder();
        foreach (var c in texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}
