using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Detalle de un pedido: productos (por ronda, en las mesas), totales, datos
/// del cliente, historial y las acciones que el servidor dice que el usuario
/// puede hacer (cambiar de estado, sumar productos, anular uno, cancelar).
/// Lo usan el salón, el tablero de pedidos y "Mis pedidos" del cliente.
/// </summary>
public static class DetallePedido
{
    public static void Abrir(long pedidoId, Action? alCambiar = null)
    {
        var contenido = Ui.Columna(14);
        var modal = Modal.Abrir("Pedido", contenido, 640);
        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        var cambio = false;
        modal.AlCerrar += () => { if (cambio) alCambiar?.Invoke(); };

        async Task Cargar()
        {
            Ui.Limpiar(contenido);
            contenido.AddChild(new Cargando());
            var r = await new controlPedidos().obtener(pedidoId);
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito)
            {
                Ui.Limpiar(contenido);
                contenido.AddChild(Ui.AvisoError(r.Error!.Mensaje));
                return;
            }
            Dibujar(r.Valor!);
        }

        void Aplicar(Resultado<PedidoDto> r, string? aviso)
        {
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(SelectorProductos.MensajeDe(r.Error!)); return; }
            cambio = true;
            modal.OcultarError();
            if (aviso is not null) Navegacion.Instancia.MostrarAviso(aviso, TipoAviso.Exito);
            Dibujar(r.Valor!);
        }

        void Dibujar(PedidoDto p)
        {
            Ui.Limpiar(contenido);
            var esPersonal = Sesion.Instancia.Perfil?.TipoCuenta != "CLIENTE";

            // ---- Encabezado
            var titulo = p.Canal == "SALON" && p.MesaNumero is { } mesa ? $"Mesa {mesa} · pedido #{p.Numero}" : $"Pedido #{p.Numero}";
            var insignias = new HFlowContainer();
            insignias.AddThemeConstantOverride("h_separation", 8);
            insignias.AddChild(Ui.Insignia(!esPersonal && p.Estado == "PENDIENTE" ? "Enviado" : TextosPedido.Estado(p.Estado), TextosPedido.Insignia(p.Estado)));
            insignias.AddChild(Ui.Insignia(TextosPedido.Canal(p.Canal), "InsigniaApagada"));
            if (p.Origen == "APP") insignias.AddChild(Ui.Insignia("Desde la app", "InsigniaApagada"));
            contenido.AddChild(Ui.Columna(6, Ui.Texto(titulo, "Titulo", true), insignias));
            if (!esPersonal)
                contenido.AddChild(Ui.Texto(TextosPedido.EstadoParaCliente(p.Estado, p.Canal), "Subtitulo", true));

            var datos = Ui.Columna(4);
            datos.AddChild(Ui.Texto($"{p.Sucursal} · {Ui.Fecha(p.CreadoEn)} ({TextosPedido.Hace(p.CreadoEn)})", "TextoSecundario", true));
            if (p.Comensales is { } com) datos.AddChild(Ui.Texto(com == 1 ? "1 persona" : $"{com} personas", "", true));
            if (esPersonal && p.NombreCliente is { } nombre)
                datos.AddChild(Ui.Texto("Cliente: " + nombre + (p.TelefonoContacto is { } tel ? $" · {tel}" : ""), "", true));
            if (p.DireccionTexto is { } dir)
                datos.AddChild(Ui.Texto($"Entregar en: {dir}" + (p.DistanciaKm is { } km ? $" ({Ui.Km(km)})" : ""), "", true));
            if (p.Notas is { } notas) datos.AddChild(Ui.Texto($"Notas: {notas}", "", true));
            if (p.MotivoCancelacion is { } motivo) datos.AddChild(Ui.Texto($"Motivo: {motivo}", "TextoError", true));
            contenido.AddChild(datos);

            // ---- Programa de puntos: el cliente identificado con su tarjeta
            if (esPersonal) DibujarCliente(p);

            // ---- Productos
            var puedeAnular = p.AccionesPosibles.Contains("ANULAR_ITEM");
            var items = Ui.Columna(6);
            var variasRondas = p.Items.Select(i => i.Ronda).Distinct().Count() > 1;
            foreach (var ronda in p.Items.GroupBy(i => i.Ronda).OrderBy(g => g.Key))
            {
                if (variasRondas) items.AddChild(Ui.Texto($"Ronda {ronda.Key}", "EtiquetaCampo"));
                foreach (var i in ronda)
                {
                    var descripcion = (i.Cantidad > 1 ? $"{i.Cantidad} × " : "") + i.Producto + (i.Variante is "Único" or "Unico" ? "" : $" ({i.Variante})");
                    var col = Ui.Columna(2, Ui.Texto(descripcion, "", true));
                    if (i.Complementos.Count > 0) col.AddChild(Ui.Texto(string.Join(", ", i.Complementos), "TextoSecundario", true));
                    if (i.Notas is { } n) col.AddChild(Ui.Texto($"«{n}»", "TextoSecundario", true));
                    if (i.Anulado) col.AddChild(Ui.Texto("Anulado" + (i.MotivoAnulacion is { } ma ? $": {ma}" : ""), "TextoError", true));
                    col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    var fila = Ui.Fila(10, col);
                    // Al equipo le sirve saber qué está listo en barra o cocina (lo de mostrador nace listo).
                    if (esPersonal && !i.Anulado && !TextosPedido.EsFinal(p.Estado))
                        fila.AddChild(Ui.Insignia(i.Estado == "LISTO" && p.Canal == "SALON" ? "Listo para llevar" : TextosPedido.EstadoItem(i.Estado),
                            i.Estado == "LISTO" ? "InsigniaRosa" : i.Estado == "EN_PREPARACION" ? "Insignia" : "InsigniaApagada"));
                    fila.AddChild(Ui.Texto(Ui.Precio(i.Subtotal), ""));
                    if (i.Anulado) fila.Modulate = new Color(1, 1, 1, 0.55f);
                    if (puedeAnular && !i.Anulado)
                    {
                        var item = i;
                        fila.AddChild(Ui.Boton("Anular", async () =>
                        {
                            var motivo = await Modal.PedirTextoAsync($"Anular {item.Producto}",
                                "Se descuenta del pedido y queda registrado quién lo anuló y por qué.", "Motivo", "Anular", peligrosa: true,
                                placeholder: "Se cargó por error");
                            if (motivo is null) return;
                            Aplicar(await new controlPedidos().anularItem(p.Id, item.Id, new PeticionAnularItem(Motivo: motivo)),
                                $"Anulaste {item.Producto}.");
                        }, "BotonEnlace"));
                    }
                    var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                    panel.AddChild(fila);
                    items.AddChild(panel);
                }
            }
            if (p.Items.Count == 0) items.AddChild(Ui.Texto("Todavía no tiene productos.", "TextoSecundario", true));
            contenido.AddChild(items);

            // ---- Totales
            var totales = Ui.Columna(2);
            var cupones = p.Cupones ?? [];
            var promos = p.Promociones ?? [];
            if (p.CostoEnvio > 0 || p.Canal == "DELIVERY" || cupones.Count > 0 || promos.Count > 0)
                totales.AddChild(Ui.Texto($"Productos: {Ui.Precio(p.Subtotal)}", "", true));
            if (p.CostoEnvio > 0 || p.Canal == "DELIVERY")
                totales.AddChild(Ui.Texto(p.CostoEnvio == 0 ? "Envío: gratis" : $"Envío: {Ui.Precio(p.CostoEnvio)}", "", true));
            var puedeQuitarCupon = p.AccionesPosibles.Contains("CUPONES");
            foreach (var c in cupones)
            {
                var cupon = c;
                var fila = Ui.Fila(8, Ui.Texto($"Cupón «{c.Nombre}»: −{Ui.Precio(c.Descuento)}"
                                               + (c.Tipo == "PRODUCTO" && c.Descuento == 0 ? " (el pedido ya no tiene ese producto)" : ""), "", true));
                if (puedeQuitarCupon)
                    fila.AddChild(Ui.Boton("Quitar", async () =>
                        Aplicar(await new controlPedidos().quitarCupon(p.Id, cupon.Id),
                            $"Se quitó el cupón «{cupon.Nombre}»: vuelve a estar disponible."), "BotonEnlace"));
                totales.AddChild(fila);
            }
            var puedeQuitarPromo = p.AccionesPosibles.Contains("PROMOCIONES");
            foreach (var pr in promos)
            {
                var promo = pr;
                var texto = pr.Descuento > 0
                    ? $"Promo «{pr.Nombre}»: −{Ui.Precio(pr.Descuento)}" + (pr.Detalle is null ? "" : $" · {pr.Detalle}")
                    : $"«{pr.Nombre}» no aplica: {pr.Detalle}";
                if (pr.Origen == "MANUAL" && esPersonal)
                    texto += $" (aplicada por {pr.AplicadaPor ?? "el personal"}: {pr.Motivo})";
                var fila = Ui.Fila(8, Ui.Texto(texto, pr.Descuento > 0 ? "" : "TextoSecundario", true));
                if (puedeQuitarPromo && pr.Origen != "AUTOMATICA")
                    fila.AddChild(Ui.Boton("Quitar", async () =>
                        Aplicar(await new controlPedidos().quitarPromocion(p.Id, promo.PromocionId),
                            $"Se quitó «{promo.Nombre}»."), "BotonEnlace"));
                totales.AddChild(fila);
            }
            totales.AddChild(Ui.Texto($"Total: {Ui.Precio(p.Total)}", "Titulo"));
            if (p.PuntosGanados is > 0 and var puntos)
                totales.AddChild(Ui.Texto(esPersonal ? $"El cliente sumó {puntos} puntos." : $"Sumaste {puntos} puntos con este pedido.", "Subtitulo", true));
            if (p.Pagado > 0)
                totales.AddChild(Ui.Texto(p.Saldo > 0 ? $"Pagado {Ui.Precio(p.Pagado)} · falta {Ui.Precio(p.Saldo)}" : "Pagado", p.Saldo > 0 ? "TextoError" : "Subtitulo", true));
            else if (esPersonal && p.Saldo > 0 && !TextosPedido.EsFinal(p.Estado) && p.Estado != "PENDIENTE")
                totales.AddChild(Ui.Texto("Sin cobrar todavía", "TextoSecundario", true));
            foreach (var pago in p.Pagos ?? [])
            {
                var linea = Ui.Texto($"{TextosPedido.Medio(pago.Medio)} {Ui.Precio(pago.Monto)} · {pago.CreadoEn.ToLocalTime():HH:mm} · {pago.Usuario}"
                                     + (pago.Estado == "ANULADO" ? $" · anulado: {pago.MotivoAnulacion}" : ""), pago.Estado == "ANULADO" ? "TextoError" : "TextoSecundario", true);
                totales.AddChild(linea);
            }
            contenido.AddChild(totales);

            // ---- Acciones
            var acciones = new HFlowContainer();
            acciones.AddThemeConstantOverride("h_separation", 10);
            acciones.AddThemeConstantOverride("v_separation", 10);
            var primero = true;
            if (esPersonal)
            {
                if (p.AccionesPosibles.Contains("COBRAR"))
                {
                    acciones.AddChild(Ui.Boton($"Cobrar {Ui.Precio(p.Saldo)}", () => VentanaCobro.Abrir(p.Id, p.SucursalId, () =>
                    {
                        cambio = true;
                        if (GodotObject.IsInstanceValid(modal)) _ = Cargar();
                    })));
                    primero = false;
                }
                if (p.AccionesPosibles.Contains("ENTREGAR_LISTOS"))
                {
                    var listos = p.Items.Where(i => !i.Anulado && i.Estado == "LISTO").Sum(i => i.Cantidad);
                    acciones.AddChild(Ui.Boton($"Ya llevé lo listo ({listos})", async () =>
                        Aplicar(await new controlPedidos().entregarListos(p.Id),
                            $"Mesa {p.MesaNumero}: entregado lo que estaba listo."), primero ? "" : "BotonSecundario"));
                    primero = false;
                }
                if (p.AccionesPosibles.Contains("AGREGAR_ITEMS"))
                    acciones.AddChild(Ui.Boton("Sumar productos", () => SelectorProductos.Abrir(
                        $"Sumar a la mesa {p.MesaNumero}", p.SucursalId, "Enviar a la mesa", async elegidos =>
                        {
                            var r = await new controlPedidos().agregarItems(p.Id, new PeticionAgregarItems(Items: elegidos.Select(e => e.ParaPeticion()).ToList()));
                            if (!r.Exito) return SelectorProductos.MensajeDe(r.Error!);
                            var unidades = elegidos.Sum(e => e.Cantidad);
                            Aplicar(r, (unidades == 1 ? "Se sumó 1 producto" : $"Se sumaron {unidades} productos") + $" a la mesa {p.MesaNumero}.");
                            return null;
                        })));
                foreach (var estado in p.AccionesPosibles.Where(a => a is not ("AGREGAR_ITEMS" or "ANULAR_ITEM" or "CANCELADO" or "RECHAZADO" or "COBRAR"
                             or "ENTREGAR_LISTOS" or "IDENTIFICAR_CLIENTE" or "CUPONES" or "PROMOCIONES")))
                {
                    var e = estado;
                    acciones.AddChild(Ui.Boton(TextosPedido.Accion(e, p.Canal), async () =>
                    {
                        if (e == "CERRADO" && !await Modal.ConfirmarAsync($"Cerrar la mesa {p.MesaNumero}",
                                $"El pedido queda cerrado con un total de {Ui.Precio(p.Total)} y la mesa vuelve a estar libre.",
                                "Cerrar mesa"))
                            return;
                        Aplicar(await new controlPedidos().cambiarEstado(p.Id, new PeticionCambioEstadoPedido(Estado: e, Motivo: null)),
                            $"Pedido #{p.Numero}: {TextosPedido.Estado(e).ToLowerInvariant()}.");
                    }, primero ? "" : "BotonSecundario"));
                    primero = false;
                }
                foreach (var estado in p.AccionesPosibles.Where(a => a is "RECHAZADO" or "CANCELADO"))
                {
                    var e = estado;
                    acciones.AddChild(Ui.Boton(TextosPedido.Accion(e, p.Canal), async () =>
                    {
                        var motivo = await Modal.PedirTextoAsync(e == "RECHAZADO" ? $"Rechazar el pedido #{p.Numero}" : $"Cancelar el pedido #{p.Numero}",
                            e == "RECHAZADO" ? "Le avisamos al cliente que el local no pudo tomarlo, con este motivo." : "Queda registrado quién lo canceló y por qué.",
                            "Motivo", e == "RECHAZADO" ? "Rechazar" : "Cancelar pedido", peligrosa: true,
                            placeholder: e == "RECHAZADO" ? "Nos quedamos sin stock" : "El cliente se fue");
                        if (motivo is null) return;
                        Aplicar(await new controlPedidos().cambiarEstado(p.Id, new PeticionCambioEstadoPedido(Estado: e, Motivo: motivo)),
                            $"Pedido #{p.Numero} {TextosPedido.Estado(e).ToLowerInvariant()}.");
                    }, "BotonPeligro"));
                }
            }
            else if (p.AccionesPosibles.Contains("CANCELADO"))
            {
                acciones.AddChild(Ui.Boton("Cancelar mi pedido", async () =>
                {
                    if (!await Modal.ConfirmarAsync("Cancelar el pedido", "El local todavía no lo aceptó, así que podés cancelarlo sin problema.",
                            "Cancelar pedido", peligrosa: true))
                        return;
                    Aplicar(await new controlMisPedidos().cancelar(p.Id), "Cancelaste el pedido.");
                }, "BotonPeligro"));
            }
            if (p.Items.Any(i => !i.Anulado) && p.Estado is not ("CANCELADO" or "RECHAZADO"))
                acciones.AddChild(Ui.Boton("Ver ticket", () => VentanaTicket.Abrir(p.Id), "BotonEnlace"));
            if (acciones.GetChildCount() > 0) contenido.AddChild(acciones);

            // ---- Historial
            var historial = Ui.Columna(4);
            historial.Visible = false;
            foreach (var h in p.Historial)
                historial.AddChild(Ui.Texto($"{Ui.Fecha(h.OcurridoEn)} · {TextosPedido.Estado(h.EstadoNuevo)}"
                                            + (h.Usuario is { } u && esPersonal ? $" · {u}" : "")
                                            + (h.Motivo is { } m ? $" · {m}" : ""), "TextoSecundario", true));
            var verHistorial = Ui.Boton("Ver historial", () => { }, "BotonEnlace");
            verHistorial.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            verHistorial.Pressed += () =>
            {
                historial.Visible = !historial.Visible;
                verHistorial.Text = historial.Visible ? "Ocultar historial" : "Ver historial";
            };
            contenido.AddChild(Ui.Columna(4, verHistorial, historial));
        }

        void DibujarCliente(PedidoDto p)
        {
            var identificar = p.AccionesPosibles.Contains("IDENTIFICAR_CLIENTE");
            var cupones = p.AccionesPosibles.Contains("CUPONES");
            if (p.ClientePrograma is null && !identificar && !cupones) return;
            var col = Ui.Columna(6, Ui.Texto("Programa de puntos", "EtiquetaCampo"));
            if (p.ClientePrograma is { } c)
            {
                var fila = Ui.Fila(8, Ui.Texto($"{c.Nombre} · {c.Saldo} puntos · tarjeta {c.Codigo}", "", true),
                    Ui.Insignia(c.Nivel == "PREMIUM" ? "Premium" : "Con puntos", c.Nivel == "PREMIUM" ? "InsigniaRosa" : "Insignia"));
                if (cupones && p.Origen != "APP" && (p.Cupones ?? []).Count == 0)
                    fila.AddChild(Ui.Boton("Quitar", async () =>
                        Aplicar(await new controlPedidos().quitarCliente(p.Id), "Se quitó el cliente del pedido."),
                        "BotonEnlace"));
                col.AddChild(fila);
                if (!TextosPedido.EsFinal(p.Estado))
                    col.AddChild(Ui.Texto("Suma los puntos cuando el pedido se entrega (o se cierra la mesa).", "TextoSecundario", true));
            }
            else if (TextosPedido.EsFinal(p.Estado))
                col.AddChild(Ui.Texto("Sin cliente identificado. Si muestra su tarjeta ahora (hasta 24 horas después), todavía suma los puntos.", "TextoSecundario", true));
            else
                col.AddChild(Ui.Texto("Pedile al cliente su tarjeta (el QR de la app) para que sume puntos.", "TextoSecundario", true));

            var botones = Ui.Fila(8);
            if (identificar)
                botones.AddChild(Ui.Boton("Identificar cliente", async () =>
                {
                    var codigo = await Modal.PedirTextoAsync("Identificar cliente",
                        "Escaneá el QR de la tarjeta con el lector (o con el celular del cliente en pantalla) o escribí el código que figura abajo del QR.",
                        "Código de la tarjeta", "Identificar", placeholder: "BB…");
                    if (codigo is null) return;
                    Aplicar(await new controlPedidos().identificarCliente(p.Id, new PeticionCodigo(Codigo: codigo)), "Cliente identificado: suma puntos con este pedido.");
                }, "BotonSecundario"));
            if (cupones) botones.AddChild(Ui.Boton("Aplicar cupón", () => AplicarCupon(p), "BotonSecundario"));
            if (p.AccionesPosibles.Contains("PROMOCIONES")) botones.AddChild(Ui.Boton("Promociones", () => _ = AplicarPromocion(p), "BotonSecundario"));
            if (botones.GetChildCount() > 0) col.AddChild(botones);
            var panel = new PanelContainer { ThemeTypeVariation = "TarjetaPlana", Name = "Programa" };
            panel.AddChild(col);
            contenido.AddChild(panel);
        }

        // Código de promoción o promoción manual (con motivo, por ejemplo la acreditación de estudiante).
        async Task AplicarPromocion(PedidoDto p)
        {
            var r = await new controlPedidos().promocionesDisponibles(p.Id);
            if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
            var (cCodigo, codigo, eCodigo) = Ui.Campo("Código de promoción", "BIENVENIDA10");
            var col = Ui.Columna(12, Ui.Texto("Las automáticas (combos, horarios, clientes premium) se aplican solas. Acá se cargan las que tienen código o las que aplica el personal.", "TextoSecundario", true));
            var ventana = Modal.Abrir("Promociones", col, 560);
            var formulario = new Formulario(ventana.ErrorGeneral, ventana.ContenedorError).Agregar("codigo", codigo, eCodigo);
            async Task Enviar(PeticionAplicarPromocion cuerpo, string aviso)
            {
                formulario.Limpiar();
                var res = await new controlPedidos().aplicarPromocion(p.Id, cuerpo);
                if (!GodotObject.IsInstanceValid(ventana)) return;
                if (!res.Exito) { formulario.Mostrar(res.Error!); return; }
                ventana.Cerrar();
                Aplicar(res, aviso);
            }
            col.AddChild(cCodigo);
            codigo.TextSubmitted += texto => { _ = Enviar(new PeticionAplicarPromocion(Codigo: texto.Trim(), PromocionId: null, Motivo: null), "Código aplicado."); };
            var manuales = (r.Valor ?? []).Where(x => x.Aplicacion == "MANUAL").ToList();
            if (manuales.Count > 0)
            {
                col.AddChild(Ui.Texto("Promociones que aplica el personal:", "EtiquetaCampo"));
                foreach (var m in manuales)
                {
                    var promo = m;
                    var datos = Ui.Columna(2, Ui.Texto(m.Nombre, "Subtitulo", true), Ui.Texto(m.Descripcion ?? m.Resumen, "TextoSecundario", true));
                    datos.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    var aplicar = Ui.Boton("Aplicar", async () =>
                    {
                        var motivo = await Modal.PedirTextoAsync($"Aplicar «{promo.Nombre}»",
                            "Queda registrado quién la aplicó y por qué.", "Motivo", "Aplicar", placeholder: "Libreta universitaria vigente");
                        if (motivo is null || !GodotObject.IsInstanceValid(ventana)) return;
                        await Enviar(new PeticionAplicarPromocion(Codigo: null, PromocionId: promo.Id, Motivo: motivo), $"Se aplicó «{promo.Nombre}».");
                    }, "BotonSecundario");
                    aplicar.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                    var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                    panel.AddChild(Ui.Fila(8, datos, aplicar));
                    col.AddChild(panel);
                }
            }
            ventana.AgregarBoton("Cancelar", ventana.Cerrar, "BotonSecundario");
            ventana.AgregarBoton("Aplicar código", () => _ = Enviar(new PeticionAplicarPromocion(Codigo: codigo.Text.Trim(), PromocionId: null, Motivo: null), "Código aplicado."));
        }

        void AplicarCupon(PedidoDto p)
        {
            var disponibles = (p.ClientePrograma?.CuponesDisponibles ?? []).Where(c => c.Tipo != "OBJETO").ToList();
            var (cCodigo, codigo, eCodigo) = Ui.Campo("Código del cupón", "C…");
            var col = Ui.Columna(12);
            var ventana = Modal.Abrir("Aplicar cupón", col, 520);
            var formulario = new Formulario(ventana.ErrorGeneral, ventana.ContenedorError).Agregar("codigo", codigo, eCodigo);
            async void Enviar()
            {
                formulario.Limpiar();
                var r = await new controlPedidos().aplicarCupon(p.Id, new PeticionCodigo(Codigo: codigo.Text.Trim()));
                if (!GodotObject.IsInstanceValid(ventana)) return;
                if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
                ventana.Cerrar();
                Aplicar(r, "Cupón aplicado.");
            }
            if (disponibles.Count > 0)
            {
                col.AddChild(Ui.Texto("Cupones del cliente:", "EtiquetaCampo"));
                foreach (var c in disponibles)
                {
                    var cupon = c;
                    var datos = Ui.Columna(2, Ui.Texto(c.Nombre, "", true), Ui.Texto($"{c.Detalle} · vence {c.VenceEn:dd/MM/yyyy}", "TextoSecundario", true));
                    datos.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    var usar = Ui.Boton("Usar", () => { codigo.Text = cupon.Codigo; Enviar(); }, "BotonSecundario");
                    usar.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                    var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                    panel.AddChild(Ui.Fila(8, datos, usar));
                    col.AddChild(panel);
                }
            }
            col.AddChild(Ui.Texto("O escaneá el QR del cupón (o escribí su código):", "TextoSecundario", true));
            col.AddChild(cCodigo);
            codigo.TextSubmitted += _ => Enviar();
            ventana.AgregarBoton("Cancelar", ventana.Cerrar, "BotonSecundario");
            ventana.AgregarBoton("Aplicar", Enviar);
        }

        _ = Cargar();
    }
}
