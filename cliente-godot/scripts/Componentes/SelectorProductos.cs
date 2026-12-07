using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Toma de pedidos del equipo (mozo o caja): la carta de la sucursal en
/// botones, con búsqueda y categorías. Un producto sin opciones se suma con
/// un toque; si tiene tamaños o complementos se arma en un diálogo. Abajo,
/// lo que se va sumando, con su total estimado (el definitivo lo calcula el
/// servidor al enviar).
/// </summary>
public static class SelectorProductos
{
    /// <param name="enviar">Recibe los productos elegidos; devuelve null si salió bien o el mensaje de error.</param>
    /// <param name="encabezado">Controles extra arriba (por ejemplo, el nombre del cliente en el mostrador).</param>
    public static void Abrir(string titulo, long sucursalId, string textoEnviar,
        Func<List<ItemElegido>, Task<string?>> enviar, Control? encabezado = null)
    {
        var elegidos = new List<ItemElegido>();
        var contenido = Ui.Columna(12);
        if (encabezado is not null) contenido.AddChild(encabezado);

        var busqueda = new LineEdit { PlaceholderText = "Buscar producto", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(0, 46) };
        var categorias = new HFlowContainer();
        categorias.AddThemeConstantOverride("h_separation", 8);
        categorias.AddThemeConstantOverride("v_separation", 8);
        var productos = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        productos.AddThemeConstantOverride("h_separation", 8);
        productos.AddThemeConstantOverride("v_separation", 8);
        var desplazable = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 280),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        desplazable.AddChild(productos);
        contenido.AddChild(busqueda);
        contenido.AddChild(categorias);
        contenido.AddChild(desplazable);

        contenido.AddChild(new HSeparator());
        var tituloElegidos = Ui.Texto("En este pedido", "Subtitulo");
        var listaElegidos = Ui.Columna(6);
        var total = Ui.Texto("", "Subtitulo");
        contenido.AddChild(tituloElegidos);
        contenido.AddChild(listaElegidos);
        contenido.AddChild(total);

        var modal = Modal.Abrir(titulo, contenido, 860);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        var boton = modal.AgregarBoton(textoEnviar, () => { });

        CartaDto? carta = null;
        long? categoria = null;

        void DibujarElegidos()
        {
            Ui.Limpiar(listaElegidos);
            if (elegidos.Count == 0)
                listaElegidos.AddChild(Ui.Texto("Tocá un producto para sumarlo.", "TextoSecundario", true));
            foreach (var item in elegidos.ToList())
            {
                var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                panel.AddChild(Ui.Fila(10, Ui.Texto(item.Descripcion, "", true), Ui.Texto(Ui.Precio(item.Total), ""),
                    Ui.Boton("Quitar", () => { elegidos.Remove(item); DibujarElegidos(); }, "BotonEnlace")));
                listaElegidos.AddChild(panel);
            }
            var cantidad = elegidos.Sum(i => i.Cantidad);
            tituloElegidos.Text = cantidad == 0 ? "En este pedido" : $"En este pedido ({TextosPedido.Productos(cantidad)})";
            total.Text = elegidos.Count == 0 ? "" : $"Total estimado: {Ui.Precio(elegidos.Sum(i => i.Total))}";
            boton.Disabled = elegidos.Count == 0;
        }

        void Sumar(ItemElegido item)
        {
            // Lo mismo dos veces suma unidades en la misma línea.
            var igual = elegidos.FindIndex(e => e.MismoProducto(item));
            if (igual >= 0)
                elegidos[igual] = elegidos[igual] with { Cantidad = elegidos[igual].Cantidad + item.Cantidad, Total = elegidos[igual].Total + item.Total };
            else
                elegidos.Add(item);
            DibujarElegidos();
        }

        void Armar(ProductoCartaDto p)
        {
            var armador = new ArmadorProducto(p, sucursalId, conNotas: true);
            var detalle = Modal.Abrir(p.Nombre, armador.Vista, 540);
            detalle.AgregarBoton("Cancelar", detalle.Cerrar, "BotonSecundario");
            var agregar = detalle.AgregarBoton("Sumar", () => { Sumar(armador.Elegido()); detalle.Cerrar(); });
            agregar.Disabled = true;
            armador.Cotizado += () => { if (GodotObject.IsInstanceValid(agregar)) agregar.Disabled = !armador.Valido; };
        }

        void DibujarProductos()
        {
            if (carta is null) return;
            Ui.Limpiar(productos);
            var filtro = Normalizar(busqueda.Text);
            foreach (var c in carta.Categorias.Where(c => categoria is null || c.Id == categoria))
            foreach (var p in c.Productos.Where(p => filtro.Length == 0 || Normalizar(p.Nombre).Contains(filtro)))
            {
                var b = new Button
                {
                    // Espacios que no se cortan: el precio queda entero en su renglón.
                    Text = p.Nombre + "\n" + ((p.Variantes.Count > 1 ? "desde " : "") + Ui.Precio(p.PrecioDesde)).Replace(' ', '\u00A0'),
                    CustomMinimumSize = new Vector2(150, 64),
                    ThemeTypeVariation = "BotonSecundario",
                    Disabled = !p.Disponible,
                    TooltipText = p.Disponible ? (ArmadorProducto.EsSimple(p) ? "Un toque y se suma" : "Tiene opciones para elegir") : "Agotado",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                };
                var producto = p;
                b.Pressed += () =>
                {
                    if (ArmadorProducto.EsSimple(producto)) Sumar(ArmadorProducto.Directo(producto));
                    else Armar(producto);
                };
                productos.AddChild(b);
            }
            if (productos.GetChildCount() == 0)
                productos.AddChild(Ui.Texto("No hay productos que coincidan.", "TextoSecundario"));
        }

        void DibujarCategorias()
        {
            Ui.Limpiar(categorias);
            var grupo = new ButtonGroup();
            void Chip(string texto, long? id)
            {
                var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = id == categoria };
                b.Pressed += () => { categoria = id; DibujarProductos(); };
                categorias.AddChild(b);
            }
            Chip("Todo", null);
            foreach (var c in carta!.Categorias) Chip(c.Nombre, c.Id);
        }

        busqueda.TextChanged += _ => DibujarProductos();
        boton.Pressed += async () =>
        {
            boton.Disabled = true;
            modal.OcultarError();
            var error = await enviar(elegidos);
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (error is not null)
            {
                boton.Disabled = false;
                modal.MostrarError(error);
                return;
            }
            modal.Cerrar();
        };
        DibujarElegidos();

        async void Cargar()
        {
            productos.AddChild(new Cargando());
            var r = await Muestra.O($"/api/v1/carta?sucursalId={sucursalId}", () => new controlCarta().obtener(sucursalId));
            if (!GodotObject.IsInstanceValid(modal)) return;
            Ui.Limpiar(productos);
            if (!r.Exito) { productos.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
            carta = r.Valor!;
            DibujarCategorias();
            DibujarProductos();
        }
        Cargar();
    }

    /// <summary>Primer mensaje de error útil de una respuesta de la API.</summary>
    public static string MensajeDe(ErrorControl error) => error.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? error.Mensaje;

    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sb = new StringBuilder();
        foreach (var c in texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}
