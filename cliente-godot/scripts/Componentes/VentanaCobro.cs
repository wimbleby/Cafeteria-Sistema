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
/// Cobro de un pedido en una caja abierta: todo o una parte, con uno o varios
/// medios (efectivo con vuelto, débito, crédito, transferencia, QR, NFC).
/// Los montos los valida el servidor; nunca se pide ni se guarda el número
/// de una tarjeta (solo, si se quiere, el número de operación).
/// </summary>
public static class VentanaCobro
{
    /// <summary>La caja en la que se cobró la última vez (si hay varias abiertas).</summary>
    public static long? UltimoTurno { get; set; }

    private sealed class Linea
    {
        public required OptionButton Medio;
        public required LineEdit Monto;
        public required LineEdit Recibido;
        public required LineEdit Referencia;
        public required Label Vuelto;
        public required Control Fila;
        public required Control CampoRecibido;
        public required Control CampoReferencia;
        public string MedioElegido => TextosPedido.Medios[Math.Max(0, Medio.Selected)];
    }

    public static void Abrir(long pedidoId, long sucursalId, Action? alCobrar = null) => _ = AbrirAsync(pedidoId, sucursalId, alCobrar);

    private static async Task AbrirAsync(long pedidoId, long sucursalId, Action? alCobrar)
    {
        var contenido = Ui.Columna(14);
        var modal = Modal.Abrir("Cobrar", contenido, 640);
        contenido.AddChild(new Cargando());
        var rPedido = await new controlPedidos().obtener(pedidoId);
        var rCajas = await new controlCaja().listarCajas(sucursalId);
        if (!GodotObject.IsInstanceValid(modal)) return;
        Ui.Limpiar(contenido);
        if (!rPedido.Exito || !rCajas.Exito)
        {
            contenido.AddChild(Ui.AvisoError((rPedido.Error ?? rCajas.Error)!.Mensaje));
            modal.AgregarBoton("Cerrar", modal.Cerrar);
            return;
        }
        var pedido = rPedido.Valor!;
        var abiertas = rCajas.Valor!.Where(c => c.TurnoAbiertoId is not null).ToList();
        if (abiertas.Count == 0)
        {
            contenido.AddChild(Ui.Texto("No hay ninguna caja abierta en esta sucursal. Abrila en «Caja y cobros» (con el efectivo con que arranca) y volvé a cobrar.", "", true));
            modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
            modal.AgregarBoton("Ir a la caja", () => { Modal.CerrarTodos(); PantallaInicio.Actual?.Abrir("caja"); });
            return;
        }
        if (pedido.Saldo <= 0)
        {
            contenido.AddChild(Ui.Texto("Este pedido ya está cobrado.", "Subtitulo", true));
            modal.AgregarBoton("Cerrar", modal.Cerrar);
            return;
        }

        var clave = Guid.NewGuid();
        var titulo = pedido.Canal == "SALON" && pedido.MesaNumero is { } mesa ? $"Mesa {mesa} · pedido #{pedido.Numero}" : $"Pedido #{pedido.Numero}"
            + (pedido.NombreCliente is { } n ? $" · {n}" : "");
        contenido.AddChild(Ui.Texto(titulo, "Subtitulo", true));
        var importes = Ui.Columna(2, Ui.Texto($"Total {Ui.Precio(pedido.Total)}" + (pedido.Pagado > 0 ? $" · ya pagado {Ui.Precio(pedido.Pagado)}" : ""), "TextoSecundario", true));
        var saldo = Ui.Texto($"A cobrar: {Ui.Precio(pedido.Saldo)}", "Titulo");
        importes.AddChild(saldo);
        contenido.AddChild(importes);

        // Caja (si hay más de una abierta)
        var selectorCaja = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        for (var i = 0; i < abiertas.Count; i++)
        {
            selectorCaja.AddItem($"{abiertas[i].Nombre} (abrió {abiertas[i].AbiertoPor})", i);
            if (abiertas[i].TurnoAbiertoId == UltimoTurno) selectorCaja.Select(i);
        }
        if (abiertas.Count > 1) contenido.AddChild(Ui.Columna(6, Ui.Texto("Caja", "EtiquetaCampo"), selectorCaja));

        var lineas = new List<Linea>();
        var columnaLineas = Ui.Columna(10);
        contenido.AddChild(columnaLineas);
        var resumen = Ui.Texto("", "", true);
        var vueltoTotal = Ui.Texto("", "Subtitulo");
        var agregar = Ui.Boton("Pagar con otro medio también", () => { }, "BotonEnlace");
        agregar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        contenido.AddChild(agregar);
        contenido.AddChild(Ui.Columna(4, resumen, vueltoTotal));
        contenido.AddChild(Ui.Texto("Con tarjeta, transferencia, QR o NFC podés anotar el número de operación. Nunca escribas el número de la tarjeta.",
            "TextoSecundario", true));

        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        var cobrar = modal.AgregarBoton("Cobrar", () => { });

        decimal Leer(LineEdit campo) => Ui.LeerPrecio(campo.Text, out var v) ? v : 0;
        decimal Asignado(Linea? excepto = null) => lineas.Where(l => l != excepto).Sum(l => Leer(l.Monto));

        void Recalcular()
        {
            var total = Asignado();
            var resta = pedido.Saldo - total;
            decimal vuelto = 0;
            foreach (var l in lineas)
            {
                var efectivo = l.MedioElegido == "EFECTIVO";
                l.CampoRecibido.Visible = efectivo;
                l.CampoReferencia.Visible = !efectivo;
                var v = efectivo && Ui.LeerPrecio(l.Recibido.Text, out var recibido) && recibido > Leer(l.Monto) ? recibido - Leer(l.Monto) : 0;
                l.Vuelto.Text = v > 0 ? $"Vuelto: {Ui.Precio(v)}" : "";
                vuelto += v;
            }
            resumen.Text = resta > 0 ? $"Cobrás {Ui.Precio(total)}: queda {Ui.Precio(resta)} por cobrar (se puede cobrar en partes)."
                : resta < 0 ? $"Estás cobrando {Ui.Precio(-resta)} de más. En efectivo, poné lo que te dieron en «Recibido» y se calcula el vuelto."
                : $"Cobrás todo: {Ui.Precio(total)}.";
            vueltoTotal.Text = vuelto > 0 ? $"Vuelto a entregar: {Ui.Precio(vuelto)}" : "";
            cobrar.Disabled = total <= 0 || resta < 0;
            agregar.Visible = lineas.Count < 6 && resta > 0;
        }

        void AgregarLinea(decimal monto, string medio = "EFECTIVO")
        {
            var selector = new OptionButton { CustomMinimumSize = new Vector2(190, 46) };
            for (var i = 0; i < TextosPedido.Medios.Length; i++)
            {
                selector.AddItem(TextosPedido.Medio(TextosPedido.Medios[i]), i);
                if (TextosPedido.Medios[i] == medio) selector.Select(i);
            }
            var (cMonto, campoMonto, _) = Ui.Campo("Monto");
            campoMonto.Text = Ui.PrecioEditable(monto);
            var (cRecibido, recibido, _) = Ui.Campo("Recibido (opcional)", "Para el vuelto");
            var (cReferencia, referencia, _) = Ui.Campo("N° de operación (opcional)");
            referencia.MaxLength = 60;
            var vuelto = Ui.Texto("", "Subtitulo");
            var fila = new HFlowContainer();
            fila.AddThemeConstantOverride("h_separation", 10);
            fila.AddThemeConstantOverride("v_separation", 8);
            cMonto.CustomMinimumSize = new Vector2(140, 0);
            cRecibido.CustomMinimumSize = cReferencia.CustomMinimumSize = new Vector2(170, 0);
            fila.AddChild(Ui.Columna(6, Ui.Texto("Medio", "EtiquetaCampo"), selector));
            fila.AddChild(cMonto);
            fila.AddChild(cRecibido);
            fila.AddChild(cReferencia);
            var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
            var columna = Ui.Columna(4, fila, vuelto);
            panel.AddChild(columna);
            var linea = new Linea
            {
                Medio = selector, Monto = campoMonto, Recibido = recibido, Referencia = referencia, Vuelto = vuelto, Fila = panel,
                CampoRecibido = cRecibido, CampoReferencia = cReferencia,
            };
            if (lineas.Count > 0)
            {
                var quitar = Ui.Boton("Quitar", () => { lineas.Remove(linea); panel.QueueFree(); Recalcular(); }, "BotonEnlace");
                quitar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                columna.AddChild(quitar);
            }
            selector.ItemSelected += _ => Recalcular();
            campoMonto.TextChanged += _ => Recalcular();
            recibido.TextChanged += _ => Recalcular();
            lineas.Add(linea);
            columnaLineas.AddChild(panel);
            Recalcular();
        }

        agregar.Pressed += () => AgregarLinea(Math.Max(0, pedido.Saldo - Asignado()), "DEBITO");
        AgregarLinea(pedido.Saldo);

        cobrar.Pressed += async () =>
        {
            modal.OcultarError();
            foreach (var l in lineas)
                if (!Ui.LeerPrecio(l.Monto.Text, out _) || (l.Recibido.Text.Trim().Length > 0 && !Ui.LeerPrecio(l.Recibido.Text, out _)))
                {
                    modal.MostrarError("Revisá los montos: escribí solo números (por ejemplo 12.500 o 12500,50).");
                    return;
                }
            cobrar.Disabled = true;
            var turnoId = abiertas[Math.Max(0, selectorCaja.Selected)].TurnoAbiertoId!.Value;
            var pagos = lineas.Select(l => new PeticionPago(
                Medio: l.MedioElegido,
                Monto: Leer(l.Monto),
                Recibido: l.MedioElegido == "EFECTIVO" && Ui.LeerPrecio(l.Recibido.Text, out var r) ? r : (decimal?)null,
                Referencia: l.MedioElegido != "EFECTIVO" && !string.IsNullOrWhiteSpace(l.Referencia.Text) ? l.Referencia.Text.Trim() : null)).ToList();
            var vuelto = lineas.Sum(l => l.MedioElegido == "EFECTIVO" && Ui.LeerPrecio(l.Recibido.Text, out var r) && r > Leer(l.Monto) ? r - Leer(l.Monto) : 0);
            var cobrado = pagos.Sum(x => x.Monto ?? 0);
            var resultado = await new controlCaja().cobrar(new PeticionCobro(PedidoId: pedidoId, TurnoId: turnoId, Pagos: pagos, ClaveIdempotencia: clave));
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!resultado.Exito)
            {
                cobrar.Disabled = false;
                modal.MostrarError(SelectorProductos.MensajeDe(resultado.Error!));
                return;
            }
            UltimoTurno = turnoId;
            modal.Cerrar();
            alCobrar?.Invoke();
            Cobrado(resultado.Valor!, cobrado, vuelto);
        };
    }

    /// <summary>Confirmación después de cobrar, con el vuelto bien visible y el ticket a mano.</summary>
    private static void Cobrado(PedidoDto pedido, decimal cobrado, decimal vuelto)
    {
        var contenido = Ui.Columna(10, Ui.Texto($"Cobraste {Ui.Precio(cobrado)}.", "Subtitulo", true));
        if (vuelto > 0) contenido.AddChild(Ui.Texto($"Vuelto: {Ui.Precio(vuelto)}", "TituloGrande"));
        contenido.AddChild(Ui.Texto(pedido.Saldo > 0 ? $"Queda {Ui.Precio(pedido.Saldo)} por cobrar." : "El pedido quedó pagado.", "", true));
        if (pedido.Saldo <= 0 && pedido.Canal == "SALON")
            contenido.AddChild(Ui.Texto("Ya podés cerrar la mesa desde su pedido.", "TextoSecundario", true));
        var modal = Modal.Abrir(pedido.Saldo > 0 ? "Cobro parcial registrado" : "¡Cobrado!", contenido, 440);
        modal.AgregarBoton("Ver ticket", () => { modal.Cerrar(); VentanaTicket.Abrir(pedido.Id); }, "BotonSecundario");
        modal.AgregarBoton("Listo", modal.Cerrar);
    }
}
