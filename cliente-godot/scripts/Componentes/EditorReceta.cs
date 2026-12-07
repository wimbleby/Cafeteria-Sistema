using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Editor de recetas: la de un producto (todos sus tamaños en una sola
/// ventana) o la de una opción (que suma insumos o va «en lugar de» uno).
/// Se usa desde Inventario → Recetas y desde el Catálogo, al crear un
/// producto o con su botón «Receta».
/// </summary>
public static class EditorReceta
{
    /// <summary>Busca el producto y abre su receta. Sirve cuando no se tienen las recetas a mano (por ejemplo, recién creado).</summary>
    public static async Task AbrirProductoAsync(long productoId, Action? alGuardar = null)
    {
        var r = await new controlInventario().recetas();
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        var producto = r.Valor!.Productos.FirstOrDefault(p => p.ProductoId == productoId);
        if (producto is null) { Navegacion.Instancia.MostrarAviso("No se encontró el producto.", TipoAviso.Error); return; }
        AbrirProducto(producto, r.Valor.Insumos, alGuardar);
    }

    /// <summary>La receta de cada tamaño del producto, en una sola ventana.</summary>
    public static void AbrirProducto(ProductoRecetaDto producto, IReadOnlyList<InsumoRecetaDto> insumosTodos, Action? alGuardar = null)
    {
        var usados = producto.Variantes.SelectMany(v => v.Lineas).Select(l => l.InsumoId).ToHashSet();
        var insumos = Insumos(insumosTodos, usados);
        // Los tamaños que se venden, y los dados de baja solo si ya tienen receta.
        var variantes = producto.Variantes.Where(v => v.Activa || v.Lineas.Count > 0).ToList();
        if (variantes.Count == 0) variantes = producto.Variantes.ToList();
        if (variantes.Count == 0 || insumos.Count == 0)
        {
            Navegacion.Instancia.MostrarAviso(insumos.Count == 0 ? "Primero cargá los insumos en Inventario → Existencias." : "El producto no tiene tamaños.", TipoAviso.Error);
            return;
        }

        var contenido = Ui.Columna(16, Ui.Texto(
            "Qué lleva cada unidad vendida, en la unidad de cada insumo (g, ml o unidades). Al entregar un pedido se descuenta esto del stock. "
            + "Un tamaño sin insumos no descuenta nada.", "TextoSecundario", true));
        var bloques = new List<(VarianteRecetaDto Variante, BloqueLineas Bloque)>();
        for (var i = 0; i < variantes.Count; i++)
        {
            var v = variantes[i];
            var bloque = new BloqueLineas(insumos, esOpcion: false);
            bloque.Cargar(v.Lineas);
            var encabezado = Ui.Fila(8, Ui.Texto(variantes.Count > 1 ? v.Nombre : "Ingredientes", "Subtitulo"));
            if (!v.Activa) encabezado.AddChild(Ui.Insignia("No se vende", "InsigniaApagada"));
            encabezado.AddChild(Ui.Espaciador());
            if (i > 0)
            {
                var anterior = bloques[i - 1];
                var copiar = Ui.Boton($"Igual que {anterior.Variante.Nombre}", () => bloque.CopiarDe(anterior.Bloque), "BotonEnlace");
                copiar.TooltipText = "Copia los insumos del tamaño anterior; después ajustá las cantidades.";
                copiar.Name = "Copiar";
                encabezado.AddChild(copiar);
            }
            var panel = new PanelContainer { ThemeTypeVariation = "TarjetaPlana", Name = "Variante" + v.VarianteId };
            panel.AddChild(Ui.Columna(10, encabezado, bloque.Vista));
            contenido.AddChild(panel);
            bloques.Add((v, bloque));
        }

        var modal = Modal.Abrir($"Receta: {producto.Nombre}", contenido, 780);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        Button? guardar = null;
        guardar = modal.AgregarBoton("Guardar receta", async () =>
        {
            modal.OcultarError();
            var cambios = new List<(VarianteRecetaDto Variante, List<PeticionLineaReceta> Lineas)>();
            foreach (var (variante, bloque) in bloques)
            {
                if (!bloque.Leer(out var lineas, out var error))
                {
                    modal.MostrarError(variantes.Count > 1 ? $"{variante.Nombre}: {error}" : error);
                    return;
                }
                if (bloque.Firma() != Firma(variante.Lineas)) cambios.Add((variante, lineas));
            }
            if (cambios.Count == 0) { modal.Cerrar(); return; }
            guardar!.Disabled = true;
            foreach (var (variante, lineas) in cambios)
            {
                var r = await new controlInventario().recetaVariante(variante.VarianteId, new PeticionReceta(Lineas: lineas));
                if (!IsInstanceValid(modal)) return;
                if (!r.Exito)
                {
                    guardar.Disabled = false;
                    modal.MostrarError((variantes.Count > 1 ? $"{variante.Nombre}: " : "") + SelectorProductos.MensajeDe(r.Error!));
                    return;
                }
            }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"Receta de \"{producto.Nombre}\" guardada.", TipoAviso.Exito);
            alGuardar?.Invoke();
        });
    }

    /// <summary>Lo que cambia una opción (leche, extras, pan…).</summary>
    public static void AbrirOpcion(ComplementoRecetaDto opcion, IReadOnlyList<InsumoRecetaDto> insumosTodos, Action? alGuardar = null)
    {
        var usados = opcion.Lineas.SelectMany(l => new[] { l.InsumoId, l.ReemplazaInsumoId ?? 0 }).ToHashSet();
        var insumos = Insumos(insumosTodos, usados);
        var bloque = new BloqueLineas(insumos, esOpcion: true);
        bloque.Cargar(opcion.Lineas);
        var modal = Modal.Abrir($"Receta: {opcion.Grupo}: {opcion.Nombre}", Ui.Columna(12, Ui.Texto(
            "Una opción puede sumar insumos (un shot extra: 9 g de café) o ir «en lugar de» uno de la receta, en la misma cantidad (leche de avena en lugar de entera).",
            "TextoSecundario", true), bloque.Vista), 780);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar receta", async () =>
        {
            modal.OcultarError();
            if (!bloque.Leer(out var lineas, out var error)) { modal.MostrarError(error); return; }
            var r = await new controlInventario().recetaComplemento(opcion.ComplementoId, new PeticionReceta(Lineas: lineas));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Receta guardada.", TipoAviso.Exito);
            alGuardar?.Invoke();
        });
    }

    private static bool IsInstanceValid(GodotObject o) => GodotObject.IsInstanceValid(o);

    /// <summary>Los insumos que se usan (más los dados de baja que ya están en la receta), por categoría.</summary>
    private static IReadOnlyList<InsumoRecetaDto> Insumos(IReadOnlyList<InsumoRecetaDto> todos, HashSet<long> usados) =>
        todos.Where(i => i.Activo || usados.Contains(i.Id)).OrderBy(i => i.Categoria).ThenBy(i => i.Nombre).ToList();

    private static string Firma(IEnumerable<LineaRecetaDto> lineas) =>
        string.Join("|", lineas.Select(l => $"{l.InsumoId}:{(l.ReemplazaInsumoId is null ? l.Cantidad.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "r" + l.ReemplazaInsumoId)}")
            .OrderBy(x => x, StringComparer.Ordinal));

    /// <summary>Las filas de una receta: insumo, (en las opciones) suma o «en lugar de», y cantidad.</summary>
    private sealed class BloqueLineas
    {
        private readonly IReadOnlyList<InsumoRecetaDto> _insumos;
        private readonly bool _esOpcion;
        private readonly VBoxContainer _filas = Ui.Columna(8);
        private readonly Label _vacio;
        private readonly List<Entrada> _entradas = [];
        public VBoxContainer Vista { get; }

        private sealed record Entrada(OptionButton Insumo, OptionButton Modo, LineEdit Cantidad, Control Fila);

        public BloqueLineas(IReadOnlyList<InsumoRecetaDto> insumos, bool esOpcion)
        {
            _insumos = insumos;
            _esOpcion = esOpcion;
            _vacio = Ui.Texto(esOpcion ? "No cambia la receta." : "Todavía no lleva insumos.", "TextoSecundario");
            var agregar = Ui.Boton("Agregar insumo", () => Agregar(null, null, ""), "BotonSecundario");
            agregar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            agregar.Name = "AgregarInsumo";
            Vista = Ui.Columna(8, _vacio, _filas, agregar);
        }

        public void Cargar(IEnumerable<LineaRecetaDto> lineas)
        {
            Limpiar();
            foreach (var l in lineas)
                Agregar(l.InsumoId, l.ReemplazaInsumoId, l.ReemplazaInsumoId is null ? Ui.NumeroEditable(l.Cantidad) : "");
        }

        public void CopiarDe(BloqueLineas otro)
        {
            Limpiar();
            foreach (var e in otro._entradas)
                Agregar(otro.IdInsumo(e), _esOpcion ? otro.IdReemplaza(e) : null, e.Cantidad.Text);
        }

        private void Limpiar()
        {
            foreach (var e in _entradas) e.Fila.QueueFree();
            _entradas.Clear();
            _vacio.Visible = true;
        }

        private long IdInsumo(Entrada e) => _insumos[Math.Max(0, e.Insumo.GetSelectedId())].Id;

        private long? IdReemplaza(Entrada e) => _esOpcion && e.Modo.Selected > 0 ? _insumos[e.Modo.Selected - 1].Id : null;

        private void Agregar(long? insumoId, long? reemplazaId, string cantidadTexto)
        {
            // Insumos agrupados por categoría (el id de cada ítem es su posición en la lista).
            var insumo = new OptionButton { CustomMinimumSize = new Vector2(250, 46), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Name = "Insumo" };
            string? categoria = null;
            for (var i = 0; i < _insumos.Count; i++)
            {
                if (_insumos[i].Categoria != categoria) { categoria = _insumos[i].Categoria; insumo.AddSeparator(categoria); }
                insumo.AddItem(_insumos[i].Nombre, i);
            }
            var elegido = insumoId is { } id ? Math.Max(0, _insumos.ToList().FindIndex(x => x.Id == id)) : 0;
            insumo.Select(insumo.GetItemIndex(elegido));

            var modo = new OptionButton { CustomMinimumSize = new Vector2(220, 46), Visible = _esOpcion, Name = "Modo" };
            modo.AddItem("Suma");
            foreach (var x in _insumos) modo.AddItem($"En lugar de {x.Nombre}");
            modo.Select(reemplazaId is { } r ? _insumos.ToList().FindIndex(x => x.Id == r) + 1 : 0);

            var cantidad = new LineEdit { CustomMinimumSize = new Vector2(100, 46), Text = cantidadTexto, PlaceholderText = "Cantidad", Name = "Cantidad" };
            var unidad = Ui.Texto("", "TextoSecundario");
            var quitar = Ui.Boton("Quitar", () => { }, "BotonEnlace");
            var fila = new HFlowContainer();
            fila.AddThemeConstantOverride("h_separation", 8);
            fila.AddChild(insumo);
            fila.AddChild(modo);
            fila.AddChild(Ui.Fila(6, cantidad, unidad));
            fila.AddChild(quitar);
            void Actualizar()
            {
                unidad.Text = Ui.Unidad(_insumos[Math.Max(0, insumo.GetSelectedId())].Unidad);
                cantidad.Visible = unidad.Visible = !(_esOpcion && modo.Selected > 0);
            }
            insumo.ItemSelected += _ => Actualizar();
            modo.ItemSelected += _ => Actualizar();
            Actualizar();
            var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
            panel.AddChild(fila);
            var entrada = new Entrada(insumo, modo, cantidad, panel);
            quitar.Pressed += () =>
            {
                _entradas.Remove(entrada);
                panel.QueueFree();
                _vacio.Visible = _entradas.Count == 0;
            };
            _entradas.Add(entrada);
            _filas.AddChild(panel);
            _vacio.Visible = false;
        }

        /// <summary>Las líneas para mandar a la API, o el primer problema encontrado.</summary>
        public bool Leer(out List<PeticionLineaReceta> lineas, out string error)
        {
            lineas = [];
            error = "";
            var vistos = new HashSet<long>();
            foreach (var e in _entradas)
            {
                var insumo = _insumos[Math.Max(0, e.Insumo.GetSelectedId())];
                var reemplaza = IdReemplaza(e);
                decimal? valor = null;
                if (reemplaza is null)
                {
                    if (!Ui.LeerPrecio(e.Cantidad.Text, out var v) || v <= 0)
                    {
                        error = $"Falta la cantidad de {insumo.Nombre} (un número mayor que 0, por ejemplo 18 o 0,5).";
                        return false;
                    }
                    valor = v;
                }
                if (!vistos.Add(insumo.Id)) { error = $"{insumo.Nombre} está dos veces: dejalo en una sola fila."; return false; }
                lineas.Add(new PeticionLineaReceta(InsumoId: insumo.Id, Cantidad: valor, ReemplazaInsumoId: reemplaza));
            }
            return true;
        }

        /// <summary>Para saber si algo cambió (solo se guardan los tamaños tocados).</summary>
        public string Firma()
        {
            var actuales = new List<LineaRecetaDto>();
            foreach (var e in _entradas)
            {
                var reemplaza = IdReemplaza(e);
                Ui.LeerPrecio(e.Cantidad.Text, out var v);
                actuales.Add(new LineaRecetaDto(IdInsumo(e), "", "", reemplaza is null ? v : 0, reemplaza));
            }
            return EditorReceta.Firma(actuales);
        }
    }
}
