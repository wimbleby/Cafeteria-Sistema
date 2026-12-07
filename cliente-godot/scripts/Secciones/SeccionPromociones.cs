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
/// Promociones: el catálogo con su estado (activa, en pausa, programada o
/// vencida), cuántas veces se usó y cuánto se descontó, y el editor de cada
/// una (beneficio, productos del combo, días y horario, para quién, límites
/// y si se combina con otras). El cálculo sobre los pedidos lo hace el servidor.
/// </summary>
public partial class SeccionPromociones : VBoxContainer
{
    private HFlowContainer _barra = null!;
    private Label _ayuda = null!;
    private VBoxContainer _filas = null!;
    private string _filtro = "TODAS";
    private IReadOnlyList<PromocionDto> _promos = [];
    private IReadOnlyList<CategoriaCartaDto> _carta = [];
    private List<(long Id, string Nombre)> _sucursales = [];

    private static readonly (string Codigo, string Nombre)[] Beneficios =
    [
        ("PORCENTAJE", "Porcentaje de descuento"), ("MONTO", "Monto fijo de descuento"), ("PRECIO_FIJO", "Combo a precio especial"),
        ("SEGUNDA_UNIDAD", "Segunda unidad (2x1 = 100%)"), ("REGALO", "Producto de regalo"),
    ];
    private static readonly (string Codigo, string Nombre)[] Aplicaciones =
        [("AUTOMATICA", "Automática (la calcula el sistema)"), ("CODIGO", "Con código (lo ingresa el cliente o la caja)"), ("MANUAL", "Manual (la aplica el personal con motivo)")];
    private static readonly (string Codigo, string Nombre)[] Segmentos =
        [("TODOS", "Todos"), ("CLIENTES", "Clientes identificados"), ("NUEVOS", "Clientes nuevos (primera compra)"), ("PREMIUM", "Clientes premium"), ("CUMPLEANOS", "Cerca del cumpleaños"),
         ("INVITADOS", "Invitados por un cliente (su primera compra)"), ("INVITADORES", "Quien invitó (un beneficio por cada amigo que ya compró)")];
    private static readonly (string Codigo, string Nombre)[] Canales =
        [("TODOS", "En el local y en la app"), ("LOCAL", "Solo en el local"), ("APP", "Solo en la app (retiro o delivery)")];
    private static readonly string[] Dias = ["Lun", "Mar", "Mié", "Jue", "Vie", "Sáb", "Dom"];

    public override void _Ready()
    {
        GetNode<OptionButton>("%Sucursal").Visible = false;
        _barra = GetNode<HFlowContainer>("%Barra");
        _ayuda = GetNode<Label>("%Ayuda");
        _filas = GetNode<VBoxContainer>("%Filas");
        var pestanas = GetNode<HBoxContainer>("%Pestanas");
        var grupo = new ButtonGroup();
        foreach (var (clave, texto) in new[] { ("TODAS", "Todas"), ("ACTIVA", "Activas"), ("PAUSADA", "En pausa"), ("OTRAS", "Programadas y vencidas") })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = clave == _filtro };
            var c = clave;
            b.Pressed += () => { _filtro = c; Pintar(); };
            pestanas.AddChild(b);
        }
        _ayuda.Text = "Las nuevas se crean en pausa: revisá precio, costo y margen antes de activarlas. Por defecto no se combinan entre sí: "
                      + "si un pedido entra en varias, se aplica la de mayor prioridad (o la que más descuenta) y cada producto recibe un solo beneficio.";
        _barra.AddChild(Ui.Boton("Nueva promoción", () => Editar(null)));
        _ = CargarAsync();
    }

    private async Task CargarAsync()
    {
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        var r = await new controlPromociones().listar();
        if (_carta.Count == 0)
        {
            _sucursales = await SucursalesDeTrabajo.CargarAsync();
            var sucursal = SucursalesDeTrabajo.Ultima ?? _sucursales.Select(s => (long?)s.Id).FirstOrDefault();
            if (sucursal is { } s)
                _carta = (await Muestra.O($"/api/v1/carta?sucursalId={s}", () => new controlCarta().obtener(s))).Valor?.Categorias ?? [];
        }
        if (!IsInsideTree()) return;
        if (!r.Exito) { Ui.Limpiar(_filas); _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        _promos = r.Valor!;
        Pintar();
    }

    private static string NombreEstado(string e) => e switch
    {
        "ACTIVA" => "Activa", "PAUSADA" => "En pausa", "PROGRAMADA" => "Programada", _ => "Vencida",
    };

    private void Pintar()
    {
        Ui.Limpiar(_filas);
        var lista = _promos.Where(p => _filtro switch
        {
            "ACTIVA" => p.Estado == "ACTIVA",
            "PAUSADA" => p.Estado == "PAUSADA",
            "OTRAS" => p.Estado is "PROGRAMADA" or "VENCIDA",
            _ => true,
        }).ToList();
        if (lista.Count == 0) _filas.AddChild(Ui.Texto("No hay promociones en esta vista.", "TextoSecundario"));
        foreach (var p in lista)
        {
            var promo = p;
            var titulo = Ui.Fila(8, Ui.Texto(p.Nombre, "Subtitulo"),
                Ui.Insignia(NombreEstado(p.Estado), p.Estado == "ACTIVA" ? "InsigniaRosa" : p.Estado == "VENCIDA" ? "InsigniaError" : "InsigniaApagada"));
            if (p.Codigo is not null) titulo.AddChild(Ui.Insignia(p.Codigo, "Insignia"));
            var datos = Ui.Columna(4, titulo, Ui.Texto(p.Resumen, "", true));
            if (p.Descripcion is not null) datos.AddChild(Ui.Texto(p.Descripcion, "TextoSecundario", true));
            datos.AddChild(Ui.Texto(p.Usos == 0 ? "Todavía sin usos." : $"Usada {Ui.Entero(p.Usos)} veces · {Ui.Precio(p.TotalDescontado)} descontados en total.",
                "TextoSecundario", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var botones = Ui.Columna(6, Ui.Boton("Editar", () => Editar(promo), "BotonSecundario"));
            if (p.Estado != "VENCIDA")
                botones.AddChild(Ui.Boton(p.Activa ? "Pausar" : "Activar", async () =>
                {
                    if (!promo.Activa && !await Modal.ConfirmarAsync($"Activar «{promo.Nombre}»",
                            $"{promo.Resumen}.\n\nDesde ahora se aplica en los pedidos que cumplan sus condiciones. ¿Revisaste que el descuento deja margen?", "Activar"))
                        return;
                    var r = promo.Activa ? await new controlPromociones().pausar(promo.Id) : await new controlPromociones().activar(promo.Id);
                    if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
                    Navegacion.Instancia.MostrarAviso(r.Valor!.Activa ? $"«{promo.Nombre}» está activa." : $"«{promo.Nombre}» quedó en pausa.", TipoAviso.Exito);
                    if (IsInsideTree()) await CargarAsync();
                }, p.Activa ? "BotonSecundario" : ""));
            var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
            panel.AddChild(Ui.Fila(12, datos, botones));
            _filas.AddChild(panel);
        }
    }

    // =================================================================
    // Editor
    // =================================================================

    private static OptionButton Opciones((string Codigo, string Nombre)[] opciones, string? actual)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        for (var i = 0; i < opciones.Length; i++)
        {
            o.AddItem(opciones[i].Nombre, i);
            if (opciones[i].Codigo == actual) o.Select(i);
        }
        return o;
    }

    private static string? T(LineEdit l) => string.IsNullOrWhiteSpace(l.Text) ? null : l.Text.Trim();

    private sealed class EditorGrupo
    {
        public LineEdit Nombre = null!;
        public SpinBox Cantidad = null!;
        public HashSet<long> Categorias = [];
        public HashSet<long> Productos = [];
        public Label Contenido = null!;
    }

    private void Editar(PromocionDto? p)
    {
        Campo(out var cNombre, out var nombre, out var eNombre, "Nombre", "Merienda Bun", p?.Nombre);
        Campo(out var cDesc, out var desc, out var eDesc, "Descripción (opcional)", "Lo que ve el cliente y la caja", p?.Descripcion);
        var beneficio = Opciones(Beneficios, p?.Beneficio ?? "PORCENTAJE");
        var eBeneficio = Error();
        Campo(out var cValor, out var valor, out var eValor, "Valor (% o $)", "15", p is null ? null : Ui.NumeroEditable(p.Valor));
        Campo(out var cTope, out var tope, out var eTope, "Tope en $ (opcional)", "Sin tope", p?.Tope is { } t ? Ui.NumeroEditable(t) : null);
        var aplicacion = Opciones(Aplicaciones, p?.Aplicacion ?? "AUTOMATICA");
        Campo(out var cCodigo, out var codigo, out var eCodigo, "Código", "BIENVENIDA10", p?.Codigo);
        var segmento = Opciones(Segmentos, p?.Segmento ?? "TODOS");
        var canales = Opciones(Canales, p?.Canales ?? "TODOS");
        Campo(out var cMinimo, out var minimo, out var eMinimo, "Mínimo en productos (opcional)", "Sin mínimo", p?.MontoMinimo is { } m ? Ui.NumeroEditable(m) : null);
        Campo(out var cDesde, out var desde, out var eDesde, "Desde (opcional)", "dd/mm/aaaa", p?.VigenteDesde?.ToString("dd/MM/yyyy"));
        Campo(out var cHasta, out var hasta, out var eHasta, "Hasta (opcional)", "dd/mm/aaaa", p?.VigenteHasta?.ToString("dd/MM/yyyy"));
        Campo(out var cHoraDesde, out var horaDesde, out var eHoraDesde, "Hora de inicio (opcional)", "16:00", p?.HoraDesde?.ToString("HH:mm"));
        Campo(out var cHoraHasta, out var horaHasta, out var eHoraHasta, "Hora de fin", "18:00", p?.HoraHasta?.ToString("HH:mm"));
        Campo(out var cLimite, out var limite, out var eLimite, "Usos en total (opcional)", "Sin límite", p?.LimiteUsos?.ToString());
        Campo(out var cLimCli, out var limiteCliente, out var eLimCli, "Usos por cliente (opcional)", "Sin límite", p?.LimitePorCliente?.ToString());
        var anual = new CheckBox { Text = "El límite por cliente se renueva cada año", ButtonPressed = p?.LimiteClienteAnual ?? false };
        Campo(out var cPrioridad, out var prioridad, out var ePrioridad, "Prioridad (-100 a 100)", "0", (p?.Prioridad ?? 0).ToString());
        var combinable = new CheckBox { Text = "Se puede combinar con otras promociones combinables", ButtonPressed = p?.Combinable ?? false };
        var conCupones = new CheckBox { Text = "Se puede usar junto con un cupón de descuento del programa de puntos", ButtonPressed = p?.CombinaConCupones ?? false };

        var dias = new HFlowContainer();
        dias.AddThemeConstantOverride("h_separation", 12);
        var casillasDias = new List<CheckBox>();
        for (var i = 0; i < 7; i++)
        {
            var c = new CheckBox { Text = Dias[i], ButtonPressed = ((p?.DiasSemana ?? 127) & (1 << i)) != 0 };
            casillasDias.Add(c);
            dias.AddChild(c);
        }
        var eDias = Error();

        var listaSucursales = new HFlowContainer();
        listaSucursales.AddThemeConstantOverride("h_separation", 12);
        var casillasSucursales = new List<(CheckBox, long)>();
        foreach (var (id, nom) in _sucursales)
        {
            var c = new CheckBox { Text = nom, ButtonPressed = p?.SucursalIds.Contains(id) ?? false };
            casillasSucursales.Add((c, id));
            listaSucursales.AddChild(c);
        }

        // Grupos (productos del combo o de la promoción).
        var editores = new List<EditorGrupo>();
        var colGrupos = Ui.Columna(8);
        var eGrupos = Error();
        void AgregarGrupo(GrupoPromocionDto? g)
        {
            var ed = new EditorGrupo
            {
                Nombre = new LineEdit { Text = g?.Nombre ?? "", PlaceholderText = "Bebida, Pastelería…", CustomMinimumSize = new Vector2(200, 42) },
                Cantidad = new SpinBox { MinValue = 1, MaxValue = 20, Value = g?.Cantidad ?? 1, CustomMinimumSize = new Vector2(110, 42), Suffix = "u." },
                Categorias = (g?.CategoriaIds ?? []).ToHashSet(),
                Productos = (g?.ProductoIds ?? []).ToHashSet(),
                Contenido = Ui.Texto("", "TextoSecundario", true),
            };
            editores.Add(ed);
            var panel = new PanelContainer { ThemeTypeVariation = "TarjetaPlana" };
            void Refrescar() => ed.Contenido.Text = DescribirGrupo(ed.Categorias, ed.Productos);
            Refrescar();
            panel.AddChild(Ui.Columna(6,
                Ui.Fila(8, ed.Nombre, ed.Cantidad,
                    Ui.Boton("Elegir productos", () => ElegirProductos(ed.Categorias, ed.Productos, Refrescar), "BotonSecundario"),
                    Ui.Boton("Quitar", () => { editores.Remove(ed); panel.QueueFree(); }, "BotonEnlace")),
                ed.Contenido));
            colGrupos.AddChild(panel);
        }
        foreach (var g in p?.Grupos ?? []) AgregarGrupo(g);

        void ActualizarVisibles()
        {
            cCodigo.Visible = Aplicaciones[aplicacion.Selected].Codigo == "CODIGO";
            var b = Beneficios[beneficio.Selected].Codigo;
            cValor.Visible = b != "REGALO";
        }
        aplicacion.ItemSelected += _ => ActualizarVisibles();
        beneficio.ItemSelected += _ => ActualizarVisibles();
        ActualizarVisibles();

        static VBoxContainer Bloque(string titulo, params Control[] hijos)
        {
            var col = Ui.Columna(8, Ui.Texto(titulo, "Titulo"));
            foreach (var h in hijos) col.AddChild(h);
            return col;
        }
        static VBoxContainer Etiquetado(string etiqueta, Control campo, Label? error = null)
        {
            var col = Ui.Columna(6, Ui.Texto(etiqueta, "EtiquetaCampo"), campo);
            if (error is not null) col.AddChild(error);
            return col;
        }

        var contenido = Ui.Columna(16,
            Bloque("Qué da", Fila(cNombre, cDesc), Fila(Etiquetado("Beneficio", beneficio, eBeneficio), cValor, cTope)),
            Bloque("Sobre qué productos",
                Ui.Texto("Sin grupos: vale para todo el pedido. Un combo «bebida + acompañamiento» son dos grupos de 1 unidad. "
                         + "Para «segunda unidad» o «regalo», los grupos dicen qué productos entran.", "TextoSecundario", true),
                colGrupos, eGrupos, Ui.Boton("Agregar grupo", () => AgregarGrupo(null), "BotonSecundario")),
            Bloque("Cómo se aplica", Fila(Etiquetado("Aplicación", aplicacion), cCodigo), Fila(Etiquetado("Para quién", segmento), Etiquetado("Dónde", canales)), cMinimo),
            Bloque("Cuándo", Fila(cDesde, cHasta), Etiquetado("Días", dias, eDias), Fila(cHoraDesde, cHoraHasta),
                Ui.Texto("Si la hora de fin es menor que la de inicio, cruza la medianoche. Vale la hora en que se hizo el pedido.", "TextoSecundario", true)),
            Bloque("Sucursales", Ui.Texto("Sin marcar ninguna: vale en todas.", "TextoSecundario", true), listaSucursales),
            Bloque("Límites y combinación", Fila(cLimite, cLimCli), anual, Fila(cPrioridad), combinable, conCupones));

        var modal = Modal.Abrir(p is null ? "Nueva promoción" : $"Editar «{p.Nombre}»", contenido, 820);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("descripcion", desc, eDesc).Agregar("beneficio", beneficio, eBeneficio)
            .Agregar("valor", valor, eValor).Agregar("tope", tope, eTope).Agregar("codigo", codigo, eCodigo).Agregar("montoMinimo", minimo, eMinimo)
            .Agregar("vigenteDesde", desde, eDesde).Agregar("vigenteHasta", hasta, eHasta).Agregar("diasSemana", dias, eDias)
            .Agregar("horaDesde", horaDesde, eHoraDesde).Agregar("horaHasta", horaHasta, eHoraHasta).Agregar("limiteUsos", limite, eLimite)
            .Agregar("limitePorCliente", limiteCliente, eLimCli).Agregar("prioridad", prioridad, ePrioridad).Agregar("grupos", colGrupos, eGrupos);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        Button? guardar = null;
        guardar = modal.AgregarBoton(p is null ? "Crear (en pausa)" : "Guardar", async () =>
        {
            formulario.Limpiar();
            var ok = true;
            decimal? Num(LineEdit l, string clave)
            {
                if (T(l) is null) return null;
                if (Ui.LeerPrecio(l.Text, out var v)) return v;
                formulario.MarcarCampo(clave, "Escribí un número.");
                ok = false;
                return null;
            }
            int? Entero(LineEdit l, string clave)
            {
                if (T(l) is null) return null;
                if (int.TryParse(l.Text.Trim(), out var v)) return v;
                formulario.MarcarCampo(clave, "Escribí un número entero.");
                ok = false;
                return null;
            }
            DateOnly? Fecha(LineEdit l, string clave)
            {
                if (Ui.LeerFecha(l.Text, out var f)) return f;
                formulario.MarcarCampo(clave, "Escribí la fecha como dd/mm/aaaa.");
                ok = false;
                return null;
            }
            TimeOnly? Hora(LineEdit l, string clave)
            {
                if (T(l) is null) return null;
                if (TimeOnly.TryParseExact(l.Text.Trim(), ["H:mm", "HH:mm", "H"], out var h)) return h;
                formulario.MarcarCampo(clave, "Escribí la hora como 16:00.");
                ok = false;
                return null;
            }
            var cuerpo = new PeticionPromocion(Nombre: nombre.Text.Trim(), Descripcion: T(desc), Beneficio: Beneficios[beneficio.Selected].Codigo, Valor: Num(valor, "valor") ?? 0, Tope: Num(tope, "tope"), Aplicacion: Aplicaciones[aplicacion.Selected].Codigo, Codigo: T(codigo), Segmento: Segmentos[segmento.Selected].Codigo, Canales: Canales[canales.Selected].Codigo, MontoMinimo: Num(minimo, "montoMinimo"), VigenteDesde: Fecha(desde, "vigenteDesde"), VigenteHasta: Fecha(hasta, "vigenteHasta"), DiasSemana: casillasDias.Select((c, i) => c.ButtonPressed ? 1 << i : 0).Sum(), HoraDesde: Hora(horaDesde, "horaDesde"), HoraHasta: Hora(horaHasta, "horaHasta"), LimiteUsos: Entero(limite, "limiteUsos"), LimitePorCliente: Entero(limiteCliente, "limitePorCliente"), LimiteClienteAnual: anual.ButtonPressed, Prioridad: Entero(prioridad, "prioridad"), Combinable: combinable.ButtonPressed, CombinaConCupones: conCupones.ButtonPressed, SucursalIds: casillasSucursales.Where(c => c.Item1.ButtonPressed).Select(c => c.Item2).ToList(), Grupos: editores.Select(e => new PeticionGrupoPromocion(Nombre: e.Nombre.Text.Trim(), Cantidad: (int)e.Cantidad.Value, ProductoIds: e.Productos.ToList(), CategoriaIds: e.Categorias.ToList())).ToList());
            if (!ok) return;
            guardar!.Disabled = true;
            var r = p is null
                ? await new controlPromociones().crear(cuerpo)
                : await new controlPromociones().actualizar(p.Id, cuerpo);
            if (!GodotObject.IsInstanceValid(modal)) return;
            guardar.Disabled = false;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(p is null ? "Promoción creada en pausa: activala cuando esté lista." : "Promoción guardada.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    private static void Campo(out VBoxContainer contenedor, out LineEdit campo, out Label error, string etiqueta, string ayuda, string? valor)
    {
        (contenedor, campo, error) = Ui.Campo(etiqueta, ayuda);
        campo.Text = valor ?? "";
    }

    private static Label Error()
    {
        var e = Ui.Texto("", "TextoError", true);
        e.Visible = false;
        return e;
    }

    private static HFlowContainer Fila(params Control[] hijos)
    {
        var f = new HFlowContainer();
        f.AddThemeConstantOverride("h_separation", 12);
        f.AddThemeConstantOverride("v_separation", 12);
        foreach (var h in hijos)
        {
            h.CustomMinimumSize = new Vector2(220, h.CustomMinimumSize.Y);
            h.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            f.AddChild(h);
        }
        return f;
    }

    private string DescribirGrupo(HashSet<long> categorias, HashSet<long> productos)
    {
        var nombres = _carta.Where(c => categorias.Contains(c.Id)).Select(c => c.Nombre)
            .Concat(_carta.SelectMany(c => c.Productos).Where(x => productos.Contains(x.Id)).Select(x => x.Nombre)).ToList();
        return nombres.Count == 0 ? "Cualquier producto" : string.Join(", ", nombres);
    }

    /// <summary>Categorías enteras o productos sueltos que entran en el grupo.</summary>
    private void ElegirProductos(HashSet<long> categorias, HashSet<long> productos, Action alCambiar)
    {
        var col = Ui.Columna(10, Ui.Texto("Marcá categorías enteras o productos sueltos. Sin marcar nada, entra cualquier producto.", "TextoSecundario", true));
        var casillasCat = new List<(CheckBox, long)>();
        var casillasProd = new List<(CheckBox, long)>();
        foreach (var c in _carta)
        {
            var cat = new CheckBox { Text = $"{c.Nombre} (toda la categoría)", ButtonPressed = categorias.Contains(c.Id) };
            casillasCat.Add((cat, c.Id));
            col.AddChild(cat);
            var prods = new HFlowContainer();
            prods.AddThemeConstantOverride("h_separation", 12);
            foreach (var x in c.Productos)
            {
                var pc = new CheckBox { Text = x.Nombre, ButtonPressed = productos.Contains(x.Id) };
                casillasProd.Add((pc, x.Id));
                prods.AddChild(pc);
            }
            var margen = new MarginContainer();
            margen.AddThemeConstantOverride("margin_left", 28);
            margen.AddChild(prods);
            col.AddChild(margen);
        }
        if (_carta.Count == 0) col.AddChild(Ui.Texto("No se pudo cargar la carta.", "TextoError", true));
        var modal = Modal.Abrir("Productos del grupo", col, 720);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Listo", () =>
        {
            categorias.Clear();
            productos.Clear();
            foreach (var (c, id) in casillasCat) if (c.ButtonPressed) categorias.Add(id);
            foreach (var (c, id) in casillasProd) if (c.ButtonPressed) productos.Add(id);
            alCambiar();
            modal.Cerrar();
        });
    }
}
