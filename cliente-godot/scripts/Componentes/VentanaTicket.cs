using System;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Ticket no fiscal de un pedido: se ve en pantalla y se puede imprimir (se
/// abre en el navegador, listo para una impresora común o una de tickets de
/// 80 mm). La factura electrónica de ARCA es una integración aparte.
/// </summary>
public static class VentanaTicket
{
    public static void Abrir(long pedidoId) => _ = AbrirAsync(pedidoId);

    private static async Task AbrirAsync(long pedidoId)
    {
        var contenido = Ui.Columna(4);
        var modal = Modal.Abrir("Ticket", contenido, 420);
        contenido.AddChild(new Cargando());
        var r = await new controlPedidos().ticket(pedidoId);
        if (!GodotObject.IsInstanceValid(modal)) return;
        Ui.Limpiar(contenido);
        if (!r.Exito)
        {
            contenido.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            modal.AgregarBoton("Cerrar", modal.Cerrar);
            return;
        }
        var t = r.Valor!;

        var papel = new PanelContainer { ThemeTypeVariation = "TarjetaPlana" };
        var col = Ui.Columna(4);
        papel.AddChild(col);
        contenido.AddChild(papel);

        Label Centrado(string texto, string variacion = "")
        {
            var l = Ui.Texto(texto, variacion, true);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            return l;
        }
        Control Renglon(string izquierda, string derecha, string variacion = "")
        {
            var i = Ui.Texto(izquierda, variacion, true);
            var d = Ui.Texto(derecha, variacion);
            d.HorizontalAlignment = HorizontalAlignment.Right;
            return Ui.Fila(8, i, d);
        }

        col.AddChild(Centrado(t.Sucursal, "Subtitulo"));
        var lugar = string.Join(", ", new[] { t.Direccion, t.Ciudad }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (lugar.Length > 0) col.AddChild(Centrado(lugar, "TextoSecundario"));
        if (t.Telefono is { } tel) col.AddChild(Centrado(tel, "TextoSecundario"));
        col.AddChild(new HSeparator());
        col.AddChild(Renglon($"Pedido #{t.Numero}", Ui.Fecha(t.Fecha)));
        col.AddChild(Ui.Texto(Encabezado(t), "TextoSecundario", true));
        col.AddChild(new HSeparator());
        foreach (var l in t.Lineas)
        {
            col.AddChild(Renglon($"{l.Cantidad} × {l.Descripcion}", Ui.Precio(l.Importe)));
            foreach (var d in l.Detalle) col.AddChild(Ui.Texto("   " + d, "TextoSecundario", true));
        }
        col.AddChild(new HSeparator());
        var descuentos = t.Descuentos ?? [];
        if (t.CostoEnvio > 0 || descuentos.Count > 0) col.AddChild(Renglon("Subtotal", Ui.Precio(t.Subtotal)));
        if (t.CostoEnvio > 0) col.AddChild(Renglon("Envío", Ui.Precio(t.CostoEnvio)));
        foreach (var d in descuentos) col.AddChild(Renglon(d.Nombre, "−" + Ui.Precio(d.Monto)));
        col.AddChild(Renglon("TOTAL", Ui.Precio(t.Total), "Subtitulo"));
        foreach (var p in t.Pagos) col.AddChild(Renglon(p.Medio, Ui.Precio(p.Monto), "TextoSecundario"));
        if (t.Vuelto > 0) col.AddChild(Renglon("Vuelto", Ui.Precio(t.Vuelto), "TextoSecundario"));
        if (t.Saldo > 0) col.AddChild(Renglon("Falta pagar", Ui.Precio(t.Saldo), "TextoError"));
        if (t.PuntosGanados is > 0 and var puntos) col.AddChild(Centrado($"Sumaste {puntos} puntos Bon&Bun", "Subtitulo"));
        col.AddChild(new HSeparator());
        col.AddChild(Centrado(t.Leyenda, "TextoSecundario"));
        col.AddChild(Centrado("¡Gracias por elegir Bon&Bun!", "TextoSecundario"));

        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Imprimir", () =>
        {
            var ruta = $"user://tickets/ticket-{t.Numero}-{t.Fecha.ToLocalTime():yyyyMMdd-HHmm}.html";
            DirAccess.MakeDirRecursiveAbsolute("user://tickets");
            using (var archivo = FileAccess.Open(ruta, FileAccess.ModeFlags.Write))
            {
                if (archivo is null)
                {
                    modal.MostrarError("No se pudo preparar el ticket para imprimir.");
                    return;
                }
                archivo.StoreString(Html(t));
            }
            var error = OS.ShellOpen(ProjectSettings.GlobalizePath(ruta));
            if (error != Godot.Error.Ok)
                modal.MostrarError("No se pudo abrir el ticket para imprimir en este equipo.");
            else
                Navegacion.Instancia.MostrarAviso("El ticket se abrió en el navegador para imprimir.");
        });
    }

    private static string Encabezado(TicketDto t) =>
        TextosPedido.Canal(t.Canal) + (t.MesaNumero is { } m ? $" · Mesa {m}" : "") + (t.Cliente is { } c ? $" · {c}" : "");

    /// <summary>El ticket como página para imprimir (80 mm de ancho, se imprime solo al abrirse).</summary>
    public static string Html(TicketDto t)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>Ticket ").Append(t.Numero).Append("</title><style>")
          .Append("body{font-family:'Courier New',monospace;font-size:13px;width:72mm;margin:0 auto;padding:4mm 0;color:#000}")
          .Append("h1{font-size:16px;text-align:center;margin:0 0 2px}.c{text-align:center}.r{display:flex;justify-content:space-between;gap:8px}")
          .Append(".d{padding-left:12px;font-size:12px}hr{border:0;border-top:1px dashed #000;margin:6px 0}.t{font-weight:bold;font-size:15px}")
          .Append("@media print{@page{size:80mm auto;margin:0}}</style></head><body onload=\"window.print()\">");
        sb.Append("<h1>").Append(E(t.Sucursal)).Append("</h1>");
        var lugar = string.Join(", ", new[] { t.Direccion, t.Ciudad }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (lugar.Length > 0) sb.Append("<div class=c>").Append(E(lugar)).Append("</div>");
        if (t.Telefono is { } tel) sb.Append("<div class=c>").Append(E(tel)).Append("</div>");
        sb.Append("<hr><div class=r><span>Pedido #").Append(t.Numero).Append("</span><span>").Append(E(Ui.Fecha(t.Fecha))).Append("</span></div>");
        sb.Append("<div>").Append(E(Encabezado(t))).Append("</div><hr>");
        foreach (var l in t.Lineas)
        {
            sb.Append("<div class=r><span>").Append(l.Cantidad).Append(" x ").Append(E(l.Descripcion)).Append("</span><span>")
              .Append(E(Ui.Precio(l.Importe))).Append("</span></div>");
            foreach (var d in l.Detalle) sb.Append("<div class=d>").Append(E(d)).Append("</div>");
        }
        sb.Append("<hr>");
        void Renglon(string a, decimal b, string clase = "r") =>
            sb.Append("<div class=\"").Append(clase).Append("\"><span>").Append(E(a)).Append("</span><span>").Append(E(Ui.Precio(b))).Append("</span></div>");
        var cupones = t.Descuentos ?? [];
        if (t.CostoEnvio > 0 || cupones.Count > 0) Renglon("Subtotal", t.Subtotal);
        if (t.CostoEnvio > 0) Renglon("Envío", t.CostoEnvio);
        foreach (var d in cupones)
            sb.Append("<div class=r><span>").Append(E(d.Nombre)).Append("</span><span>−").Append(E(Ui.Precio(d.Monto))).Append("</span></div>");
        Renglon("TOTAL", t.Total, "r t");
        foreach (var p in t.Pagos) Renglon(p.Medio, p.Monto);
        if (t.Vuelto > 0) Renglon("Vuelto", t.Vuelto);
        if (t.Saldo > 0) Renglon("Falta pagar", t.Saldo);
        if (t.PuntosGanados is > 0 and var ganados) sb.Append("<div class=c>Sumaste ").Append(ganados).Append(" puntos Bon&amp;Bun</div>");
        sb.Append("<hr><div class=c>").Append(E(t.Leyenda)).Append("</div><div class=c>¡Gracias por elegir Bon&amp;Bun!</div></body></html>");
        return sb.ToString();
    }
}
