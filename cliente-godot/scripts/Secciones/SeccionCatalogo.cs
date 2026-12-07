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
/// Gestión del catálogo en tres pestañas: productos, categorías y
/// complementos. Arriba se elige la sucursal: la lista muestra sus precios
/// y desde ahí se cargan sus precios propios.
/// </summary>
public partial class SeccionCatalogo : VBoxContainer
{
    private OptionButton _sucursal = null!;
    private HFlowContainer _barra = null!;
    private VBoxContainer _filas = null!;
    private Label _ayuda = null!;
    private readonly List<Button> _pestanas = [];
    private int _pestana;
    private int _consulta;

    private IReadOnlyList<SucursalCartaDto> _sucursales = [];
    private IReadOnlyList<ProductoDto> _productos = [];
    private IReadOnlyList<CategoriaDto> _categorias = [];
    private IReadOnlyList<GrupoComplementoDto> _grupos = [];

    // Filtros de la pestaña de productos
    private string _busqueda = "";
    private long _categoriaFiltro;
    private bool _verInactivos;

    private static bool Gestiona => Sesion.Instancia.Tiene("catalogo.gestionar");
    private static bool EditaRecetas => Sesion.Instancia.Tiene("recetas.gestionar");
    private static bool GestionaPrecios => Sesion.Instancia.Tiene("precios.gestionar");
    private static bool FijaPreciosDeLista => GestionaPrecios && Sesion.Instancia.Tiene("sucursales.todas");

    private long SucursalId => _sucursales.Count == 0 ? 0 : _sucursales[Math.Max(0, _sucursal.Selected)].Id;
    private string SucursalNombre => _sucursales.Count == 0 ? "" : _sucursales[Math.Max(0, _sucursal.Selected)].Nombre;

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _barra = GetNode<HFlowContainer>("%Barra");
        _filas = GetNode<VBoxContainer>("%Filas");
        _ayuda = GetNode<Label>("%Ayuda");
        var grupo = new ButtonGroup();
        foreach (var (texto, i) in new[] { ("Productos", 0), ("Categorías", 1), ("Complementos", 2) })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = i == 0 };
            var indice = i;
            b.Pressed += () => { _pestana = indice; Dibujar(); };
            _pestanas.Add(b);
            GetNode<HBoxContainer>("%Pestanas").AddChild(b);
        }
        _sucursal.ItemSelected += indice => _ = CargarAsync();
        _ = IniciarAsync();
    }

    private async Task IniciarAsync()
    {
        var r = await Muestra.O("/api/v1/carta/sucursales", () => new controlCarta().sucursales());
        if (!IsInsideTree()) return;
        var perfil = Sesion.Instancia.Perfil!;
        var propias = perfil.Sucursales.Select(s => s.Id).ToHashSet();
        _sucursales = (r.Valor ?? [])
            .Where(s => Sesion.Instancia.Tiene("sucursales.todas") || propias.Contains(s.Id))
            .OrderByDescending(s => perfil.Sucursales.FirstOrDefault(x => x.EsPrincipal)?.Id == s.Id)
            .ToList();
        _sucursal.Clear();
        foreach (var s in _sucursales) _sucursal.AddItem(s.Ciudad is null ? s.Nombre : $"{s.Nombre} ({s.Ciudad})");
        if (_sucursales.Count > 0) _sucursal.Select(0);
        await CargarAsync();
    }

    private async Task CargarAsync()
    {
        var consulta = ++_consulta;
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        long? sucursal = SucursalId > 0 ? SucursalId : null;
        var productos = new controlCatalogo().listarProductos(sucursal);
        var categorias = new controlCatalogo().listarCategorias();
        var grupos = new controlCatalogo().listarGrupos(sucursal);
        await Task.WhenAll(productos, categorias, grupos);
        if (consulta != _consulta || !IsInsideTree()) return;
        var error = productos.Result.Error ?? categorias.Result.Error ?? grupos.Result.Error;
        if (error is not null)
        {
            Ui.Limpiar(_filas);
            _filas.AddChild(Ui.AvisoError(error.Mensaje));
            return;
        }
        _productos = productos.Result.Valor!;
        _categorias = categorias.Result.Valor!;
        _grupos = grupos.Result.Valor!;
        Dibujar();
    }

    private void Dibujar()
    {
        Ui.Limpiar(_barra);
        Ui.Limpiar(_filas);
        switch (_pestana)
        {
            case 0: DibujarProductos(); break;
            case 1: DibujarCategorias(); break;
            default: DibujarGrupos(); break;
        }
    }

    private Control Fila(Control izquierda, params Control[] acciones)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
        var fila = Ui.Fila(14, izquierda);
        izquierda.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var botones = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.End };
        botones.AddThemeConstantOverride("h_separation", 8);
        foreach (var a in acciones) botones.AddChild(a);
        botones.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        botones.CustomMinimumSize = new Vector2(Mathf.Min(260, acciones.Length * 130), 0);
        fila.AddChild(botones);
        panel.AddChild(fila);
        return panel;
    }

    // =================================================================
    // Productos
    // =================================================================

    private void DibujarProductos()
    {
        _ayuda.Text = FijaPreciosDeLista
            ? "El precio de lista rige en todas las sucursales que no tengan uno propio. Lo marcado como \"propio\" vale solo en la sucursal elegida."
            : "Los precios que ves son los de la sucursal elegida. Los precios de lista los fija quien tiene acceso a todas las sucursales.";

        var busqueda = new LineEdit { PlaceholderText = "Buscar producto", Text = _busqueda, CustomMinimumSize = new Vector2(240, 46), ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        busqueda.TextChanged += t => { _busqueda = t; ListarProductos(); };
        var categoria = new OptionButton { CustomMinimumSize = new Vector2(200, 46) };
        categoria.AddItem("Todas las categorías", 0);
        foreach (var c in _categorias) categoria.AddItem(c.Activa ? c.Nombre : c.Nombre + " (inactiva)", (int)c.Id);
        categoria.Select(Math.Max(0, categoria.GetItemIndex((int)_categoriaFiltro)));
        categoria.ItemSelected += i => { _categoriaFiltro = categoria.GetItemId((int)i); ListarProductos(); };
        var inactivos = new CheckBox { Text = "Ver inactivos", ButtonPressed = _verInactivos };
        inactivos.Toggled += v => { _verInactivos = v; ListarProductos(); };
        _barra.AddChild(busqueda);
        _barra.AddChild(categoria);
        _barra.AddChild(inactivos);
        if (Gestiona && FijaPreciosDeLista) _barra.AddChild(Ui.Boton("Nuevo producto", () => EditarProducto(null)));
        ListarProductos();
    }

    private void ListarProductos()
    {
        Ui.Limpiar(_filas);
        var filtro = _busqueda.Trim().ToLowerInvariant();
        var lista = _productos
            .Where(p => _verInactivos || p.Activo)
            .Where(p => _categoriaFiltro == 0 || p.CategoriaId == _categoriaFiltro)
            .Where(p => filtro.Length == 0 || p.Nombre.ToLowerInvariant().Contains(filtro))
            .ToList();
        _filas.AddChild(Ui.Texto(lista.Count == 1 ? "1 producto" : $"{lista.Count} productos", "TextoSecundario"));
        foreach (var p in lista)
        {
            var datos = Ui.Columna(4, Ui.Texto(p.Nombre, "Subtitulo", true),
                Ui.Texto($"{p.Categoria} · {Ui.NombreSector(p.Sector)}", "TextoSecundario"));
            var precios = string.Join("   ", p.Variantes.Where(v => v.Activa)
                .Select(v => $"{v.Nombre} {Ui.Precio(v.PrecioVigente)}{(v.PrecioSucursal is null ? "" : " (propio)")}"));
            datos.AddChild(Ui.Texto(precios, "", true));
            var insignias = new HFlowContainer();
            insignias.AddThemeConstantOverride("h_separation", 6);
            if (!p.Activo) insignias.AddChild(Ui.Insignia("Inactivo", "InsigniaApagada"));
            if (!p.Disponible) insignias.AddChild(Ui.Insignia("Agotado en " + SucursalNombre, "InsigniaError"));
            if (insignias.GetChildCount() > 0) datos.AddChild(insignias);

            var izquierda = Ui.Fila(14, new FotoProducto(p.Nombre, p.ImagenCodigo, new Vector2(64, 64)), datos);
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var acciones = new List<Control>();
            if (Gestiona) acciones.Add(Ui.Boton("Editar", () => EditarProducto(p), "BotonSecundario"));
            if (EditaRecetas) acciones.Add(Ui.Boton("Receta", () => _ = EditorReceta.AbrirProductoAsync(p.Id), "BotonSecundario"));
            if (GestionaPrecios && SucursalId > 0) acciones.Add(Ui.Boton("Precios de la sucursal", () => PreciosProducto(p), "BotonSecundario"));
            _filas.AddChild(Fila(izquierda, acciones.ToArray()));
        }
    }

    /// <summary>Tamaños que ofrece el selector (las bebidas). Si un producto tiene otro nombre, también aparece.</summary>
    private static readonly string[] TamanosComunes = ["Pequeño", "Mediano", "Grande", "Extra grande", "Simple", "Doble", "Vaso", "Jarra", "Único"];

    private sealed class FilaVariante
    {
        public long? Id;
        public string Nombre = "";
        public string Precio = "";
        public bool Activa = true;
        // Controles (se recrean al cambiar de categoría)
        public OptionButton? Selector;
        public LineEdit? CampoPrecio;
        public CheckBox? CasillaActiva;
    }

    private void EditarProducto(ProductoDto? p)
    {
        var contenido = Ui.Columna(14);
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Latte de avellanas");
        nombre.Text = p?.Nombre ?? "";
        contenido.AddChild(cNombre);

        // ---------------- Categoría (con alta rápida) y sector
        var categoria = new OptionButton { CustomMinimumSize = new Vector2(0, 46), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        void LlenarCategorias(long seleccion)
        {
            categoria.Clear();
            foreach (var c in _categorias.Where(c => c.Activa || c.Id == p?.CategoriaId))
                categoria.AddItem(c.Nombre, (int)c.Id);
            categoria.Select(Math.Max(0, categoria.GetItemIndex((int)seleccion)));
        }
        LlenarCategorias(p?.CategoriaId ?? (_categoriaFiltro > 0 ? _categoriaFiltro : _categorias.FirstOrDefault(c => c.Activa)?.Id ?? 0));
        var eCategoria = Ui.Texto("", "TextoError", true);
        eCategoria.Visible = false;
        var sector = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        string[] sectores = ["BARRA", "COCINA", "MOSTRADOR"];
        foreach (var s in sectores) sector.AddItem(Ui.NombreSector(s));
        sector.Select(Math.Max(0, Array.IndexOf(sectores, p?.Sector ?? "BARRA")));
        var eSector = Ui.Texto("", "TextoError", true);
        eSector.Visible = false;
        var filaSelects = new HFlowContainer();
        filaSelects.AddThemeConstantOverride("h_separation", 12);
        Action? alCambiarCategoria = null;
        var nuevaCategoria = Ui.Boton("Nueva", () => EditarCategoria(null, creada =>
        {
            LlenarCategorias(creada.Id);
            alCambiarCategoria?.Invoke();
        }), "BotonSecundario");
        nuevaCategoria.TooltipText = "Crear una categoría nueva sin salir de este producto";
        var colCat = Ui.Columna(6, Ui.Texto("Categoría", "EtiquetaCampo"), Ui.Fila(8, categoria, nuevaCategoria), eCategoria);
        colCat.CustomMinimumSize = new Vector2(300, 0);
        var colSec = Ui.Columna(6, Ui.Texto("Se prepara en", "EtiquetaCampo"), sector, eSector);
        colSec.CustomMinimumSize = new Vector2(180, 0);
        filaSelects.AddChild(colCat);
        filaSelects.AddChild(colSec);
        contenido.AddChild(filaSelects);

        var descripcion = new TextEdit { Text = p?.Descripcion ?? "", CustomMinimumSize = new Vector2(0, 80), WrapMode = TextEdit.LineWrappingMode.Boundary, PlaceholderText = "Lo que ve el cliente en la carta (opcional)" };
        var eDesc = Ui.Texto("", "TextoError", true);
        eDesc.Visible = false;
        contenido.AddChild(Ui.Columna(6, Ui.Texto("Descripción", "EtiquetaCampo"), descripcion, eDesc));

        // ---------------- Foto (se sube al guardar)
        byte[]? fotoNueva = null;
        string fotoNombre = "", fotoTipo = "";
        var quitarFoto = false;
        var marcoFoto = new PanelContainer { ThemeTypeVariation = "SuperficieLila", CustomMinimumSize = new Vector2(130, 130), ClipContents = true };
        var vistaFoto = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered };
        var sinFoto = Ui.Texto("Sin foto", "TextoSecundario");
        sinFoto.HorizontalAlignment = HorizontalAlignment.Center;
        sinFoto.VerticalAlignment = VerticalAlignment.Center;
        marcoFoto.AddChild(sinFoto);
        marcoFoto.AddChild(vistaFoto);
        var elegirFoto = Ui.Boton(p?.ImagenCodigo is null ? "Elegir foto" : "Cambiar foto", () => { }, "BotonSecundario");
        var botonQuitarFoto = Ui.Boton("Quitar foto", () => { }, "BotonEnlace");
        var estadoFoto = Ui.Texto("PNG, JPG o WebP, hasta 1,5 MB. Mejor cuadrada: se muestra recortada al centro.", "TextoSecundario", true);
        void MostrarFoto(Texture2D? textura)
        {
            vistaFoto.Texture = textura;
            vistaFoto.Visible = textura is not null;
            sinFoto.Visible = textura is null;
            botonQuitarFoto.Visible = textura is not null;
        }
        MostrarFoto(null);
        async void CargarFotoActual(string codigo)
        {
            var textura = await Imagenes.ObtenerAsync(codigo);
            if (IsInstanceValid(vistaFoto) && fotoNueva is null && !quitarFoto) MostrarFoto(textura);
        }
        if (p?.ImagenCodigo is { } codigoActual) CargarFotoActual(codigoActual);
        elegirFoto.Pressed += () => ElegirArchivoImagen(p?.Nombre ?? "el producto", (datos, archivo, tipo) =>
        {
            var textura = Imagenes.Decodificar(datos);
            if (textura is null) { Navegacion.Instancia.MostrarAviso("No se pudo abrir esa imagen. Probá con otra (PNG, JPG o WebP).", TipoAviso.Error); return; }
            fotoNueva = datos; fotoNombre = archivo; fotoTipo = tipo; quitarFoto = false;
            MostrarFoto(textura);
            elegirFoto.Text = "Cambiar foto";
            estadoFoto.Text = $"{archivo} ({datos.Length / 1024} KB). Se sube al guardar.";
        });
        botonQuitarFoto.Pressed += () =>
        {
            fotoNueva = null;
            quitarFoto = p?.ImagenCodigo is not null;
            MostrarFoto(null);
            elegirFoto.Text = "Elegir foto";
            estadoFoto.Text = quitarFoto ? "La foto se quita al guardar." : "PNG, JPG o WebP, hasta 1,5 MB. Mejor cuadrada: se muestra recortada al centro.";
        };
        var columnaFoto = Ui.Columna(8, estadoFoto, Ui.Fila(8, elegirFoto, botonQuitarFoto));
        columnaFoto.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        contenido.AddChild(Ui.Columna(6, Ui.Texto("Foto", "EtiquetaCampo"), Ui.Fila(12, marcoFoto, columnaFoto)));

        var activo = new CheckBox { Text = "Se ofrece en la carta (activo)", ButtonPressed = p?.Activo ?? true };
        contenido.AddChild(activo);
        // Al crear: cargar la receta (qué insumos lleva) en el momento, o después desde Inventario → Recetas.
        var cargarReceta = new CheckBox { Text = "Cargar la receta al crearlo (qué insumos lleva)", ButtonPressed = true, Name = "CargarReceta",
            Visible = p is null && EditaRecetas, TooltipText = "Si no, la podés cargar después con «Receta» o desde Inventario → Recetas." };

        // ---------------- Precio o tamaños (según la categoría)
        var filas = (p?.Variantes ?? []).Select(v => new FilaVariante { Id = v.Id, Nombre = v.Nombre, Precio = Ui.PrecioEditable(v.PrecioLista), Activa = v.Activa }).ToList();
        var bloquePrecio = Ui.Columna(8);
        var eVariantes = Ui.Texto("", "TextoError", true);
        eVariantes.Visible = false;
        contenido.AddChild(Ui.Columna(8, bloquePrecio, eVariantes));
        var usaTamanos = false;

        CategoriaDto? CategoriaElegida() =>
            categoria.ItemCount == 0 ? null : _categorias.FirstOrDefault(c => c.Id == categoria.GetSelectedId());

        void LeerControles()
        {
            foreach (var f in filas)
            {
                if (f.Selector is { } sel && IsInstanceValid(sel) && sel.Selected >= 0) f.Nombre = sel.GetItemText(sel.Selected);
                if (f.CampoPrecio is { } cp && IsInstanceValid(cp)) f.Precio = cp.Text;
                if (f.CasillaActiva is { } ca && IsInstanceValid(ca)) f.Activa = ca.ButtonPressed;
            }
        }

        void DibujarPrecios()
        {
            Ui.Limpiar(bloquePrecio);
            usaTamanos = CategoriaElegida()?.UsaTamanos ?? false;
            if (!usaTamanos)
            {
                // Un solo precio: se usa el primer tamaño activo (o el primero).
                var unica = filas.FirstOrDefault(f => f.Activa) ?? filas.FirstOrDefault();
                if (unica is null) { unica = new FilaVariante { Nombre = "Único" }; filas.Add(unica); }
                var campo = new LineEdit { Text = unica.Precio, PlaceholderText = "Precio", CustomMinimumSize = new Vector2(160, 46), Editable = FijaPreciosDeLista };
                campo.TextChanged += t => unica.Precio = t;
                (unica.Selector, unica.CampoPrecio, unica.CasillaActiva) = (null, campo, null);
                foreach (var otra in filas.Where(f => f != unica)) (otra.Selector, otra.CampoPrecio, otra.CasillaActiva) = (null, null, null);
                bloquePrecio.AddChild(Ui.Texto("Precio de lista", "EtiquetaCampo"));
                bloquePrecio.AddChild(Ui.Fila(8, Ui.Texto("$", "TextoSecundario"), campo));
                var otros = filas.Count(f => f.Activa && f.Id is not null) > 1;
                bloquePrecio.AddChild(Ui.Texto(
                    otros ? "Esta categoría no usa tamaños: al guardar queda un solo precio (los otros tamaños se desactivan)."
                    : "Esta categoría no usa tamaños. Si querés venderlo en tamaños, marcá la categoría como \"de bebidas\".",
                    "TextoSecundario", true));
                return;
            }

            bloquePrecio.AddChild(Ui.Texto("Tamaños y precio de lista", "EtiquetaCampo"));
            bloquePrecio.AddChild(Ui.Texto(FijaPreciosDeLista
                ? "Elegí cada tamaño de la lista y su precio. Quitar un tamaño lo desactiva."
                : "Los precios de lista no los podés cambiar: para tu sucursal usá \"Precios de la sucursal\".", "TextoSecundario", true));
            var lista = Ui.Columna(8);
            bloquePrecio.AddChild(lista);
            foreach (var f in filas)
            {
                var fila = f;
                var selector = new OptionButton { CustomMinimumSize = new Vector2(170, 46), SizeFlagsHorizontal = SizeFlags.ExpandFill };
                foreach (var t in TamanosComunes.Union([fila.Nombre]).Where(t => t.Length > 0)) selector.AddItem(t);
                for (var i = 0; i < selector.ItemCount; i++) if (selector.GetItemText(i) == fila.Nombre) selector.Select(i);
                selector.ItemSelected += i => fila.Nombre = selector.GetItemText((int)i);
                var precio = new LineEdit { Text = fila.Precio, PlaceholderText = "Precio", CustomMinimumSize = new Vector2(110, 46), Editable = FijaPreciosDeLista };
                precio.TextChanged += t => fila.Precio = t;
                var activa = new CheckBox { Text = "Activo", ButtonPressed = fila.Activa };
                activa.Toggled += v => fila.Activa = v;
                (fila.Selector, fila.CampoPrecio, fila.CasillaActiva) = (selector, precio, activa);
                var quitar = Ui.Boton("Quitar", () => { LeerControles(); filas.Remove(fila); DibujarPrecios(); }, "BotonEnlace");
                quitar.Disabled = !FijaPreciosDeLista && fila.Id is null;
                lista.AddChild(Ui.Fila(8, selector, Ui.Texto("$", "TextoSecundario"), precio, activa, quitar));
            }
            var agregar = Ui.Boton("Agregar tamaño", () =>
            {
                LeerControles();
                var libre = TamanosComunes.FirstOrDefault(t => filas.All(f => f.Nombre != t)) ?? "Único";
                filas.Add(new FilaVariante { Nombre = libre });
                DibujarPrecios();
            }, "BotonSecundario");
            agregar.Disabled = !FijaPreciosDeLista || filas.Count >= 10;
            agregar.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            bloquePrecio.AddChild(agregar);
        }
        alCambiarCategoria = () => { LeerControles(); DibujarPrecios(); };
        categoria.ItemSelected += _ => alCambiarCategoria();
        if (p is null && (CategoriaElegida()?.UsaTamanos ?? false))
            filas.AddRange([new FilaVariante { Nombre = "Mediano" }, new FilaVariante { Nombre = "Grande" }]);
        DibujarPrecios();

        // ---------------- Complementos que ofrece (con alta rápida)
        var casillasGrupos = new List<(CheckBox Casilla, long Id)>();
        var flujoGrupos = new HFlowContainer();
        flujoGrupos.AddThemeConstantOverride("h_separation", 16);
        void AgregarCasillaGrupo(GrupoComplementoDto g, bool marcada)
        {
            var c = new CheckBox { Text = g.Nombre, ButtonPressed = marcada, TooltipText = string.Join(", ", g.Complementos.Where(x => x.Activo).Select(x => x.Nombre)) };
            casillasGrupos.Add((c, g.Id));
            flujoGrupos.AddChild(c);
        }
        foreach (var g in _grupos.Where(g => g.Activo || p?.GrupoIds.Contains(g.Id) == true))
            AgregarCasillaGrupo(g, p?.GrupoIds.Contains(g.Id) == true);
        var eGrupos = Ui.Texto("", "TextoError", true);
        eGrupos.Visible = false;
        var nuevoGrupo = Ui.Boton("Nuevo grupo de complementos", () => EditarGrupo(null, creado => AgregarCasillaGrupo(creado, true)), "BotonEnlace");
        nuevoGrupo.Visible = FijaPreciosDeLista;
        nuevoGrupo.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        contenido.AddChild(Ui.Columna(6, Ui.Texto("Complementos que se pueden elegir", "EtiquetaCampo"), flujoGrupos, eGrupos, nuevoGrupo));

        contenido.AddChild(cargarReceta);

        // ---------------- Guardar
        var modal = Modal.Abrir(p is null ? "Nuevo producto" : "Editar producto", contenido, 660);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("categoriaId", categoria, eCategoria).Agregar("sector", sector, eSector)
            .Agregar("descripcion", descripcion, eDesc).Agregar("variantes", bloquePrecio, eVariantes).Agregar("grupoIds", flujoGrupos, eGrupos);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        Button? guardar = null;
        guardar = modal.AgregarBoton(p is null ? "Crear producto" : "Guardar cambios", async () =>
        {
            formulario.Limpiar();
            LeerControles();
            // Sin tamaños se manda un solo precio; los demás tamaños se desactivan en el servidor.
            var aEnviar = usaTamanos ? filas : filas.Where(f => f == (filas.FirstOrDefault(x => x.Activa) ?? filas[0])).ToList();
            var variantes = new List<PeticionVariante>();
            foreach (var f in aEnviar)
            {
                if (!Ui.LeerPrecio(f.Precio, out var precio))
                {
                    formulario.MarcarCampo("variantes", usaTamanos
                        ? $"Revisá el precio de \"{f.Nombre}\": tiene que ser un número (por ejemplo 5200 o 5200,50)."
                        : "Escribí el precio (por ejemplo 5200 o 5200,50).");
                    return;
                }
                variantes.Add(new PeticionVariante(Id: f.Id, Nombre: f.Nombre, PrecioLista: precio, Activa: usaTamanos ? f.Activa : true));
            }
            if (usaTamanos && aEnviar.GroupBy(f => f.Nombre).Any(g => g.Count() > 1))
            {
                formulario.MarcarCampo("variantes", "Hay un tamaño repetido.");
                return;
            }
            var cuerpo = new PeticionProducto(CategoriaId: categoria.ItemCount == 0 ? (long?)null : categoria.GetSelectedId(), Nombre: nombre.Text.Trim(), Descripcion: string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim(), Sector: sectores[Math.Max(0, sector.Selected)], Orden: p?.Orden, Activo: activo.ButtonPressed, Variantes: variantes, GrupoIds: casillasGrupos.Where(c => c.Casilla.ButtonPressed).Select(c => c.Id).ToArray());
            guardar!.Disabled = true;
            var r = p is null
                ? await new controlCatalogo().crearProducto(cuerpo)
                : await new controlCatalogo().actualizarProducto(p.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            guardar.Disabled = false;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }

            var producto = r.Valor!;
            var abrirReceta = p is null && cargarReceta.Visible && cargarReceta.ButtonPressed;
            string? problemaFoto = null;
            if (fotoNueva is not null)
            {
                var subida = await new controlCatalogo().subirImagen(producto.Id, fotoNueva);
                if (subida.Exito) Imagenes.Recordar(subida.Valor!.Codigo, fotoNueva);
                else problemaFoto = subida.Error!.Campos.TryGetValue("archivo", out var m) ? string.Join(" ", m) : subida.Error.Mensaje;
            }
            else if (quitarFoto)
            {
                var quitada = await new controlCatalogo().quitarImagen(producto.Id);
                if (!quitada.Exito) problemaFoto = quitada.Error!.Mensaje;
            }
            if (IsInstanceValid(modal)) modal.Cerrar();
            if (problemaFoto is not null)
                Navegacion.Instancia.MostrarAviso($"\"{producto.Nombre}\" se guardó, pero la foto no: {problemaFoto}", TipoAviso.Error);
            else
                Navegacion.Instancia.MostrarAviso(p is null ? $"\"{producto.Nombre}\" se agregó al catálogo." : "Producto guardado.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
            if (abrirReceta) await EditorReceta.AbrirProductoAsync(producto.Id);
        });
    }

    /// <summary>Abre el selector de archivos y devuelve la imagen elegida (bytes, nombre de archivo y tipo).</summary>
    private void ElegirArchivoImagen(string paraQuien, Action<byte[], string, string> alElegir)
    {
        var dialogo = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Title = "Elegí la foto de " + paraQuien,
            Filters = ["*.png, *.jpg, *.jpeg, *.webp ; Imágenes"],
        };
        dialogo.FileSelected += ruta =>
        {
            dialogo.QueueFree();
            var datos = Godot.FileAccess.GetFileAsBytes(ruta);
            if (datos.Length == 0) { Navegacion.Instancia.MostrarAviso("No se pudo leer el archivo.", TipoAviso.Error); return; }
            if (datos.Length > 1_572_864) { Navegacion.Instancia.MostrarAviso("La imagen pesa más de 1,5 MB. Achicala antes de subirla.", TipoAviso.Error); return; }
            var tipo = ruta.GetExtension().ToLowerInvariant() switch { "png" => "image/png", "webp" => "image/webp", _ => "image/jpeg" };
            alElegir(datos, ruta.GetFile(), tipo);
        };
        dialogo.Canceled += () => dialogo.QueueFree();
        AddChild(dialogo);
        dialogo.PopupCentered(new Vector2I(820, 560));
    }

    /// <summary>Precios propios de la sucursal para los tamaños de un producto.</summary>
    private void PreciosProducto(ProductoDto p)
    {
        var filas = new List<(LineEdit Campo, VarianteDto Variante)>();
        var contenido = Ui.Columna(12, Ui.Texto(
            $"Precio de cada tamaño en {SucursalNombre}. Dejalo vacío para usar el precio de lista.", "", true));
        foreach (var v in p.Variantes.Where(v => v.Activa))
        {
            var campo = new LineEdit
            {
                Text = v.PrecioSucursal is { } ps ? Ui.PrecioEditable(ps) : "",
                PlaceholderText = "Igual a la lista",
                CustomMinimumSize = new Vector2(150, 46),
            };
            filas.Add((campo, v));
            var etiqueta = Ui.Columna(2, Ui.Texto(v.Nombre, "Subtitulo"), Ui.Texto("Lista: " + Ui.Precio(v.PrecioLista), "TextoSecundario"));
            etiqueta.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            contenido.AddChild(Ui.Fila(12, etiqueta, Ui.Texto("$", "TextoSecundario"), campo));
        }
        AbrirModalPrecios($"Precios de \"{p.Nombre}\"", contenido,
            filas.Select(f => (f.Campo, f.Variante.Nombre, f.Variante.Id, false)).ToList());
    }

    private void AbrirModalPrecios(string titulo, Control contenido, List<(LineEdit Campo, string Nombre, long Id, bool EsComplemento)> filas)
    {
        var modal = Modal.Abrir(titulo, contenido, 520);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar precios", async () =>
        {
            modal.OcultarError();
            var variantes = new List<PrecioVarianteSucursal>();
            var complementos = new List<PrecioComplementoSucursal>();
            foreach (var (campo, nombre, id, esComplemento) in filas)
            {
                decimal? precio = null;
                if (!string.IsNullOrWhiteSpace(campo.Text))
                {
                    if (!Ui.LeerPrecio(campo.Text, out var valor)) { modal.MostrarError($"El precio de \"{nombre}\" no es un número válido."); campo.GrabFocus(); return; }
                    precio = valor;
                }
                if (esComplemento) complementos.Add(new PrecioComplementoSucursal(ComplementoId: id, Precio: precio));
                else variantes.Add(new PrecioVarianteSucursal(VarianteId: id, Precio: precio));
            }
            var r = await new controlCatalogo().fijarPrecios(SucursalId, new PeticionPreciosSucursal(Variantes: variantes, Complementos: complementos));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito)
            {
                modal.MostrarError(string.Join(" ", r.Error!.Campos.Values.SelectMany(x => x).DefaultIfEmpty(r.Error.Mensaje)));
                return;
            }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"Precios de {SucursalNombre} guardados.", TipoAviso.Exito);
            await CargarAsync();
        });
    }

    // =================================================================
    // Categorías
    // =================================================================

    private void DibujarCategorias()
    {
        _ayuda.Text = "Las categorías ordenan la carta. Una categoría inactiva no se muestra a los clientes (sus productos tampoco).";
        if (Gestiona) _barra.AddChild(Ui.Boton("Nueva categoría", () => EditarCategoria(null)));
        foreach (var c in _categorias)
        {
            var datos = Ui.Columna(4, Ui.Texto(c.Nombre, "Subtitulo", true));
            if (c.Descripcion is { } d) datos.AddChild(Ui.Texto(d, "TextoSecundario", true));
            var info = Ui.Fila(8, Ui.Texto(c.CantidadProductos == 1 ? "1 producto activo" : $"{c.CantidadProductos} productos activos", "TextoSecundario"));
            if (c.UsaTamanos) info.AddChild(Ui.Insignia("Con tamaños", "InsigniaRosa"));
            if (!c.Activa) info.AddChild(Ui.Insignia("Inactiva", "InsigniaApagada"));
            datos.AddChild(info);
            _filas.AddChild(Gestiona ? Fila(datos, Ui.Boton("Editar", () => EditarCategoria(c), "BotonSecundario")) : Fila(datos));
        }
    }

    private void EditarCategoria(CategoriaDto? c, Action<CategoriaDto>? alCrear = null)
    {
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Tostados");
        nombre.Text = c?.Nombre ?? "";
        var (cDesc, descripcion, eDesc) = Ui.Campo("Descripción (opcional)");
        descripcion.Text = c?.Descripcion ?? "";
        var orden = new SpinBox { MinValue = 0, MaxValue = 100000, Step = 10, Value = c?.Orden ?? (_categorias.Count == 0 ? 10 : _categorias.Max(x => x.Orden) + 10), CustomMinimumSize = new Vector2(140, 46) };
        var activa = new CheckBox { Text = "Activa (se muestra en la carta)", ButtonPressed = c?.Activa ?? true };
        var tamanos = new CheckBox { Text = "Es de bebidas: sus productos se venden en tamaños", ButtonPressed = c?.UsaTamanos ?? false };
        var modal = Modal.Abrir(c is null ? "Nueva categoría" : "Editar categoría", Ui.Columna(12, cNombre, cDesc,
            Ui.Columna(4, tamanos, Ui.Texto("Si no la marcás, cada producto tiene un solo precio.", "TextoSecundario", true)),
            Ui.Columna(6, Ui.Texto("Orden en la carta (menor = primero)", "EtiquetaCampo"), orden), activa), 480);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("nombre", nombre, eNombre).Agregar("descripcion", descripcion, eDesc);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(c is null ? "Crear" : "Guardar", async () =>
        {
            formulario.Limpiar();
            var cuerpo = new PeticionCategoria(Nombre: nombre.Text.Trim(), Descripcion: string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim(), UsaTamanos: tamanos.ButtonPressed, Orden: (int)orden.Value, Activa: activa.ButtonPressed);
            var r = c is null
                ? await new controlCatalogo().crearCategoria(cuerpo)
                : await new controlCatalogo().actualizarCategoria(c.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(c is null ? $"Categoría \"{r.Valor!.Nombre}\" creada." : "Categoría guardada.", TipoAviso.Exito);
            if (alCrear is not null)
            {
                // Desde el editor de producto: se suma a la lista sin recargar la pantalla de abajo.
                _categorias = [.. _categorias, r.Valor!];
                alCrear(r.Valor!);
                return;
            }
            await CargarAsync();
        });
    }

    // =================================================================
    // Complementos
    // =================================================================

    private void DibujarGrupos()
    {
        _ayuda.Text = "Los complementos se agrupan (Leche, Extras...). Cada grupo dice cuántas opciones se pueden elegir y se asigna a los productos que lo ofrecen.";
        if (Gestiona && FijaPreciosDeLista) _barra.AddChild(Ui.Boton("Nuevo grupo", () => EditarGrupo(null)));
        foreach (var g in _grupos)
        {
            var regla = g.Maximo == 1 ? (g.Minimo == 1 ? "Obligatorio, una opción" : "Opcional, una opción")
                : g.Minimo > 0 ? $"Entre {g.Minimo} y {g.Maximo} opciones" : $"Hasta {g.Maximo} opciones";
            var datos = Ui.Columna(4, Ui.Texto(g.Nombre, "Subtitulo"),
                Ui.Texto($"{regla} · en {g.CantidadProductos} productos", "TextoSecundario", true),
                Ui.Texto(string.Join("   ", g.Complementos.Where(c => c.Activo).Select(c =>
                    c.Nombre + " " + ((c.PrecioSucursal ?? c.PrecioLista) == 0 ? "(sin cargo)" : Ui.Precio(c.PrecioSucursal ?? c.PrecioLista)) + (c.PrecioSucursal is null ? "" : " (propio)"))), "", true));
            if (!g.Activo) datos.AddChild(Ui.Insignia("Inactivo", "InsigniaApagada"));
            var acciones = new List<Control>();
            if (Gestiona) acciones.Add(Ui.Boton("Editar", () => EditarGrupo(g), "BotonSecundario"));
            if (GestionaPrecios && SucursalId > 0) acciones.Add(Ui.Boton("Precios de la sucursal", () => PreciosGrupo(g), "BotonSecundario"));
            _filas.AddChild(Fila(datos, acciones.ToArray()));
        }
    }

    private void EditarGrupo(GrupoComplementoDto? g, Action<GrupoComplementoDto>? alCrear = null)
    {
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Toppings");
        nombre.Text = g?.Nombre ?? "";
        var (cDesc, descripcion, eDesc) = Ui.Campo("Descripción (la ve el cliente, opcional)");
        descripcion.Text = g?.Descripcion ?? "";
        var minimo = new SpinBox { MinValue = 0, MaxValue = 20, Value = g?.Minimo ?? 0, CustomMinimumSize = new Vector2(110, 46) };
        var maximo = new SpinBox { MinValue = 1, MaxValue = 20, Value = g?.Maximo ?? 1, CustomMinimumSize = new Vector2(110, 46) };
        var eRango = Ui.Texto("", "TextoError", true);
        eRango.Visible = false;
        var activo = new CheckBox { Text = "Activo", ButtonPressed = g?.Activo ?? true };

        var filas = new List<(long? Id, LineEdit Nombre, LineEdit Precio, CheckBox Activo, Control Contenedor)>();
        var lista = Ui.Columna(8);
        var eOpciones = Ui.Texto("", "TextoError", true);
        eOpciones.Visible = false;
        void Agregar(ComplementoDto? c)
        {
            var n = new LineEdit { Text = c?.Nombre ?? "", PlaceholderText = "Opción", CustomMinimumSize = new Vector2(150, 46), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var p = new LineEdit { Text = c is null ? "0" : Ui.PrecioEditable(c.PrecioLista), CustomMinimumSize = new Vector2(100, 46), Editable = FijaPreciosDeLista };
            var a = new CheckBox { Text = "Activa", ButtonPressed = c?.Activo ?? true };
            Control contenedor = null!;
            var quitar = Ui.Boton("Quitar", () => { filas.RemoveAll(x => x.Contenedor == contenedor); contenedor.QueueFree(); }, "BotonEnlace");
            contenedor = Ui.Fila(8, n, Ui.Texto("$", "TextoSecundario"), p, a, quitar);
            filas.Add((c?.Id, n, p, a, contenedor));
            lista.AddChild(contenedor);
        }
        foreach (var c in g?.Complementos ?? []) Agregar(c);
        if (g is null) Agregar(null);
        var agregar = Ui.Boton("Agregar opción", () => Agregar(null), "BotonSecundario");
        agregar.Disabled = !FijaPreciosDeLista;
        agregar.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;

        var contenido = Ui.Columna(12, cNombre, cDesc,
            Ui.Columna(6, Ui.Texto("Cuántas opciones se pueden elegir", "EtiquetaCampo"),
                Ui.Fila(10, Ui.Texto("Mínimo", "TextoSecundario"), minimo, Ui.Texto("Máximo", "TextoSecundario"), maximo), eRango,
                Ui.Texto("Mínimo 0 = opcional. Máximo 1 = se elige una sola (como la leche).", "TextoSecundario", true)),
            activo,
            Ui.Columna(8, Ui.Texto("Opciones y precio de lista", "EtiquetaCampo"), lista, eOpciones, agregar));
        var modal = Modal.Abrir(g is null ? "Nuevo grupo de complementos" : "Editar grupo de complementos", contenido, 600);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("descripcion", descripcion, eDesc)
            .Agregar("minimo", minimo, eRango).Agregar("maximo", maximo, eRango).Agregar("complementos", lista, eOpciones);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(g is null ? "Crear grupo" : "Guardar", async () =>
        {
            formulario.Limpiar();
            var complementos = new List<PeticionComplemento>();
            foreach (var f in filas)
            {
                if (!Ui.LeerPrecio(f.Precio.Text, out var precio)) { formulario.MarcarCampo("complementos", $"Revisá el precio de \"{f.Nombre.Text.Trim()}\"."); return; }
                complementos.Add(new PeticionComplemento(Id: f.Id, Nombre: f.Nombre.Text.Trim(), PrecioLista: precio, Activo: f.Activo.ButtonPressed));
            }
            var cuerpo = new PeticionGrupoComplemento(Nombre: nombre.Text.Trim(), Descripcion: string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim(), Minimo: (int)minimo.Value, Maximo: (int)maximo.Value, Orden: g?.Orden, Activo: activo.ButtonPressed, Complementos: complementos);
            var r = g is null
                ? await new controlCatalogo().crearGrupo(cuerpo)
                : await new controlCatalogo().actualizarGrupo(g.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            if (alCrear is not null)
            {
                _grupos = [.. _grupos, r.Valor!];
                Navegacion.Instancia.MostrarAviso($"Grupo \"{r.Valor!.Nombre}\" creado y marcado para este producto.", TipoAviso.Exito);
                alCrear(r.Valor!);
                return;
            }
            Navegacion.Instancia.MostrarAviso(g is null ? "Grupo creado. Asignalo a los productos desde \"Editar\"." : "Grupo guardado.", TipoAviso.Exito);
            await CargarAsync();
        });
    }

    private void PreciosGrupo(GrupoComplementoDto g)
    {
        var filas = new List<(LineEdit, string, long, bool)>();
        var contenido = Ui.Columna(12, Ui.Texto($"Precio de cada opción en {SucursalNombre}. Dejalo vacío para usar el precio de lista.", "", true));
        foreach (var c in g.Complementos.Where(c => c.Activo))
        {
            var campo = new LineEdit { Text = c.PrecioSucursal is { } ps ? Ui.PrecioEditable(ps) : "", PlaceholderText = "Igual a la lista", CustomMinimumSize = new Vector2(150, 46) };
            filas.Add((campo, c.Nombre, c.Id, true));
            var etiqueta = Ui.Columna(2, Ui.Texto(c.Nombre, "Subtitulo"), Ui.Texto("Lista: " + Ui.Precio(c.PrecioLista), "TextoSecundario"));
            etiqueta.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            contenido.AddChild(Ui.Fila(12, etiqueta, Ui.Texto("$", "TextoSecundario"), campo));
        }
        AbrirModalPrecios($"Precios de \"{g.Nombre}\"", contenido, filas);
    }
}
