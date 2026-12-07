using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using BonBunCoffee.Pantallas;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// El pedido del cliente antes de confirmarlo: productos, retiro o delivery
/// (con una de sus direcciones), notas y el total que calcula el servidor
/// (con el envío). Confirmar manda una clave única para que un reintento no
/// duplique el pedido.
/// </summary>
public static class VentanaCarrito
{
    public static void Abrir() => _ = AbrirAsync();

    private static async Task AbrirAsync()
    {
        if (Carrito.SucursalId is not { } sucursalId || Carrito.Items.Count == 0)
        {
            Navegacion.Instancia.MostrarAviso("Tu pedido está vacío: sumá productos desde la carta.");
            return;
        }

        var contenido = Ui.Columna(16);
        var modal = Modal.Abrir("Tu pedido", contenido, 600);
        contenido.AddChild(new Cargando());
        var rSucursales = await Muestra.O("/api/v1/carta/sucursales", () => new controlCarta().sucursales());
        var rDirecciones = await Muestra.O("/api/v1/mi-cuenta/direcciones", () => new controlDirecciones().listar());
        var rPuntos = Sesion.Instancia.Tiene("fidelizacion.propia")
            ? await Muestra.O("/api/v1/mi-fidelizacion", () => new controlMiFidelizacion().obtener()) : null;
        if (!GodotObject.IsInstanceValid(modal)) return;
        Ui.Limpiar(contenido);
        var sucursal = rSucursales.Valor?.FirstOrDefault(s => s.Id == sucursalId);
        if (sucursal is null)
        {
            contenido.AddChild(Ui.AvisoError(rSucursales.Error?.Mensaje ?? "La sucursal de tu pedido ya no está disponible."));
            modal.AgregarBoton("Vaciar el pedido", () => { Carrito.Vaciar(); modal.Cerrar(); }, "BotonSecundario");
            return;
        }
        var direcciones = (rDirecciones.Valor ?? []).ToList();
        var clave = Guid.NewGuid();

        contenido.AddChild(Ui.Texto($"En {sucursal.Nombre}" + (sucursal.Direccion is { } d ? $" · {d}" : ""), "TextoSecundario", true));

        // ---- Productos
        var lista = Ui.Columna(8);
        contenido.AddChild(lista);

        // ---- Retiro o delivery
        var grupoTipo = new ButtonGroup();
        var retiro = new CheckBox { Text = "Lo retiro en el local", ButtonGroup = grupoTipo, Disabled = !sucursal.RetiroActivo };
        var delivery = new CheckBox { Text = "Delivery", ButtonGroup = grupoTipo, Disabled = !sucursal.DeliveryActivo };
        (sucursal.RetiroActivo ? retiro : delivery).ButtonPressed = true;
        var reglasEnvio = $"Hasta {Ui.Km(sucursal.DeliveryRadioKm)} · envío {Ui.Precio(sucursal.DeliveryCosto)}"
                          + (sucursal.DeliveryGratisDesde is { } g ? $", gratis desde {Ui.Precio(g)}" : "");
        var tipoCol = Ui.Columna(6, Ui.Texto("¿Cómo lo querés?", "EtiquetaCampo"), Ui.Fila(20, retiro, delivery),
            Ui.Texto(sucursal.DeliveryActivo ? reglasEnvio : "Esta sucursal no hace delivery por ahora.", "TextoSecundario", true));
        contenido.AddChild(tipoCol);

        var selectorDireccion = new OptionButton { CustomMinimumSize = new Vector2(0, 46), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var nuevaDireccion = Ui.Boton("Agregar dirección", () => { }, "BotonSecundario");
        var errorDireccion = Ui.Texto("", "TextoError", true);
        var colDireccion = Ui.Columna(6, Ui.Texto("¿A dónde?", "EtiquetaCampo"), Ui.Fila(8, selectorDireccion, nuevaDireccion), errorDireccion);
        contenido.AddChild(colDireccion);

        void LlenarDirecciones(long? elegir = null)
        {
            selectorDireccion.Clear();
            for (var i = 0; i < direcciones.Count; i++)
            {
                var x = direcciones[i];
                selectorDireccion.AddItem($"{x.Alias}: {x.CalleNumero}" + (x.PisoDepto is { } pd ? $" {pd}" : "") + $", {x.Ciudad}", i);
                if (x.Id == elegir) selectorDireccion.Select(i);
            }
            selectorDireccion.Visible = direcciones.Count > 0;
            if (direcciones.Count == 0) errorDireccion.Text = "Todavía no guardaste ninguna dirección.";
        }
        LlenarDirecciones();

        var (cNotas, notas, _) = Ui.Campo("Notas para el local (opcional)", "Timbre 2B, sin cubiertos…");
        notas.MaxLength = 300;
        contenido.AddChild(cNotas);

        // ---- Cupones del programa de puntos (los de producto o de descuento)
        var casillasCupones = new List<(CheckBox Casilla, CuponDto Cupon)>();
        var cuponesParaUsar = (rPuntos?.Valor?.Cupones ?? []).Where(c => c.Estado == "DISPONIBLE" && c.Tipo != "OBJETO").ToList();
        if (cuponesParaUsar.Count > 0)
        {
            var colCupones = Ui.Columna(6, Ui.Texto("Usar un cupón", "EtiquetaCampo"));
            foreach (var c in cuponesParaUsar)
            {
                var casilla = new CheckBox { Text = $"{c.Nombre} · {c.Detalle} (vence {c.VenceEn:dd/MM})", Name = "Cupon" + c.Id };
                casillasCupones.Add((casilla, c));
                colCupones.AddChild(casilla);
            }
            contenido.AddChild(colCupones);
        }

        // ---- Código de promoción (por ejemplo BIENVENIDA10). Las promociones automáticas se aplican solas.
        var (cCodigoPromo, codigoPromo, _) = Ui.Campo("¿Tenés un código de promoción? (opcional)", "BIENVENIDA10");
        codigoPromo.MaxLength = 30;
        var aplicarCodigo = Ui.Boton("Aplicar", () => { }, "BotonSecundario");
        aplicarCodigo.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        cCodigoPromo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        contenido.AddChild(Ui.Fila(8, cCodigoPromo, aplicarCodigo));

        // ---- Totales (del servidor)
        var subtotal = Ui.Texto("", "");
        var envio = Ui.Texto("", "TextoSecundario", true);
        var descuento = Ui.Texto("", "", true);
        var total = Ui.Texto("", "Titulo");
        var aviso = Ui.Texto("", "TextoError", true);
        contenido.AddChild(Ui.Columna(4, subtotal, envio, descuento, total, aviso));

        modal.AgregarBoton("Seguir eligiendo", modal.Cerrar, "BotonSecundario");
        var confirmar = modal.AgregarBoton("Confirmar pedido", () => { });
        confirmar.Disabled = true;

        string Tipo() => delivery.ButtonPressed ? "DELIVERY" : "RETIRO";
        long? DireccionId() => Tipo() == "DELIVERY" && selectorDireccion.Selected >= 0 && direcciones.Count > 0
            ? direcciones[selectorDireccion.Selected].Id : null;
        PeticionPedidoCliente Peticion() => new PeticionPedidoCliente(SucursalId: sucursalId, Tipo: Tipo(), DireccionId: DireccionId(), Notas: string.IsNullOrWhiteSpace(notas.Text) ? null : notas.Text.Trim(), Items: Carrito.Items.Select(i => i.ParaPeticion()).ToList(), ClaveIdempotencia: clave, Cupones: casillasCupones.Where(c => c.Casilla.ButtonPressed).Select(c => c.Cupon.Codigo).ToList(), CodigosPromocion: string.IsNullOrWhiteSpace(codigoPromo.Text) ? new List<string>() : new List<string> { codigoPromo.Text.Trim() });

        var secuencia = 0;
        async void Cotizar()
        {
            var mia = ++secuencia;
            confirmar.Disabled = true;
            colDireccion.Visible = Tipo() == "DELIVERY";
            errorDireccion.Text = Tipo() == "DELIVERY" && direcciones.Count == 0 ? "Todavía no guardaste ninguna dirección." : "";
            if (Carrito.Items.Count == 0) { modal.Cerrar(); return; }
            var r = await new controlMisPedidos().cotizar(Peticion());
            if (mia != secuencia || !GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito)
            {
                subtotal.Text = envio.Text = descuento.Text = total.Text = "";
                var porDireccion = r.Error!.Campos.TryGetValue("direccionId", out var md) ? string.Join(" ", md) : null;
                errorDireccion.Text = porDireccion ?? errorDireccion.Text;
                aviso.Text = porDireccion is null ? r.Error.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? r.Error.Mensaje : "";
                return;
            }
            var c = r.Valor!;
            aviso.Text = "";
            subtotal.Text = $"Productos: {Ui.Precio(c.Subtotal)}";
            envio.Text = Tipo() != "DELIVERY" ? "Sin costo de envío: lo retirás vos."
                : c.CostoEnvio == 0 ? $"Envío: gratis ({Ui.Km(c.DistanciaKm ?? 0)})"
                : $"Envío: {Ui.Precio(c.CostoEnvio)} ({Ui.Km(c.DistanciaKm ?? 0)})"
                  + (c.EnvioGratisDesde is { } gd && gd > c.Subtotal ? $" · Te faltan {Ui.Precio(gd - c.Subtotal)} para el envío gratis" : "");
            // Cada promoción con su descuento (o por qué el código no aplica todavía), y los cupones.
            var lineas = new List<string>();
            var descCupones = (c.Cupones ?? []).Sum(x => x.Descuento);
            if (descCupones > 0) lineas.Add($"Cupones: −{Ui.Precio(descCupones)}");
            foreach (var pr in c.Promociones ?? [])
                lineas.Add(pr.Descuento > 0 ? $"{pr.Nombre}: −{Ui.Precio(pr.Descuento)}" + (pr.Detalle is null ? "" : $" ({pr.Detalle})")
                    : $"{pr.Nombre}: no aplica — {pr.Detalle}");
            descuento.Text = string.Join("\n", lineas);
            descuento.Visible = lineas.Count > 0;
            total.Text = $"Total: {Ui.Precio(c.Total)}";
            confirmar.Disabled = false;
        }

        void DibujarProductos()
        {
            Ui.Limpiar(lista);
            foreach (var item in Carrito.Items.ToList())
            {
                var texto = Ui.Texto(item.Descripcion, "", true);
                var fila = Ui.Fila(10, texto, Ui.Texto(Ui.Precio(item.Total), ""),
                    Ui.Boton("Quitar", () => { Carrito.Quitar(item); DibujarProductos(); Cotizar(); }, "BotonEnlace"));
                var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                panel.AddChild(fila);
                lista.AddChild(panel);
            }
        }

        DibujarProductos();
        retiro.Toggled += _ => Cotizar();
        delivery.Toggled += _ => Cotizar();
        selectorDireccion.ItemSelected += _ => Cotizar();
        foreach (var (casilla, _) in casillasCupones) casilla.Toggled += _ => Cotizar();
        aplicarCodigo.Pressed += Cotizar;
        codigoPromo.TextSubmitted += _ => Cotizar();
        nuevaDireccion.Pressed += () => EditorDireccion.Abrir(null, guardada =>
        {
            if (!GodotObject.IsInstanceValid(modal)) return;
            direcciones.Add(guardada);
            LlenarDirecciones(guardada.Id);
            delivery.ButtonPressed = sucursal.DeliveryActivo;
            Cotizar();
        });
        Cotizar();

        confirmar.Pressed += async () =>
        {
            confirmar.Disabled = true;
            modal.OcultarError();
            var r = await new controlMisPedidos().crear(Peticion());
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito)
            {
                confirmar.Disabled = false;
                modal.MostrarError(r.Error!.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? r.Error.Mensaje);
                return;
            }
            Carrito.Vaciar();
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"¡Listo! Tu pedido #{r.Valor!.Numero} llegó a {sucursal.Nombre}. Te avisamos acá cuando lo acepten.", TipoAviso.Exito);
            PantallaInicio.Actual?.Abrir("pedidos");
        };
    }
}

/// <summary>Alta y edición de una dirección de entrega del cliente.</summary>
public static class EditorDireccion
{
    public static void Abrir(DireccionDto? d, Action<DireccionDto> alGuardar)
    {
        var (cAlias, alias, eAlias) = Ui.Campo("Nombre", "Casa, Trabajo…");
        alias.Text = d?.Alias ?? (d is null ? "Casa" : "");
        var (cCalle, calle, eCalle) = Ui.Campo("Calle y número", "Alsina 123");
        calle.Text = d?.CalleNumero ?? "";
        var (cPiso, piso, ePiso) = Ui.Campo("Piso y departamento (opcional)", "2° B");
        piso.Text = d?.PisoDepto ?? "";
        var (cCiudad, ciudad, eCiudad) = Ui.Campo("Ciudad", "Bahía Blanca");
        ciudad.Text = d?.Ciudad ?? "";
        var (cRef, referencias, eRef) = Ui.Campo("Referencias (opcional)", "Portón verde, entre Brown y Chiclana");
        referencias.Text = d?.Referencias ?? "";
        var contenido = Ui.Columna(12, cAlias, cCalle, Ui.Fila(12, cPiso, cCiudad), cRef,
            Ui.Texto("La ubicamos en el mapa para saber si llega el delivery y cuánto cuesta el envío.", "TextoSecundario", true));
        var modal = Modal.Abrir(d is null ? "Nueva dirección" : "Editar dirección", contenido, 540);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("alias", alias, eAlias).Agregar("calleNumero", calle, eCalle).Agregar("pisoDepto", piso, ePiso)
            .Agregar("ciudad", ciudad, eCiudad).Agregar("referencias", referencias, eRef);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        Button? guardar = null;
        guardar = modal.AgregarBoton("Guardar dirección", async () =>
        {
            formulario.Limpiar();
            guardar!.Disabled = true;
            static string? Opcional(LineEdit c) => string.IsNullOrWhiteSpace(c.Text) ? null : c.Text.Trim();
            var cuerpo = new PeticionDireccion(Alias: alias.Text.Trim(), CalleNumero: calle.Text.Trim(), PisoDepto: Opcional(piso), Ciudad: ciudad.Text.Trim(), Referencias: Opcional(referencias));
            var r = d is null
                ? await new controlDirecciones().crear(cuerpo)
                : await new controlDirecciones().actualizar(d.Id, cuerpo);
            if (!GodotObject.IsInstanceValid(modal)) return;
            guardar.Disabled = false;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(r.Valor!.Ubicada
                ? "Dirección guardada."
                : "Guardamos la dirección, pero no la encontramos en el mapa: revisá la calle, el número y la ciudad para poder pedir delivery.",
                r.Valor.Ubicada ? TipoAviso.Exito : TipoAviso.Informacion);
            alGuardar(r.Valor);
        });
    }
}
