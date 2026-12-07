using System;
using BonBunCoffee.Modelos;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// La tarjeta Bon&amp;Bun del cliente: nombre, nivel, saldo y el QR con su
/// código (lo escanea la caja o el mozo). Rosa para el cliente con puntos,
/// carbón para el premium (la tarjeta de cliente recurrente).
/// </summary>
public static class TarjetaFidelizacion
{
    public static readonly Color Carbon = new("#373536");
    public static readonly Color Rosa = new("#C075A2");
    public static readonly Color Lila = new("#E4D9E2");

    public static Control Crear(string nombre, string codigo, string nivel, int saldo, float ladoQr = 168)
    {
        var premium = nivel == "PREMIUM";
        var fondo = new StyleBoxFlat
        {
            BgColor = premium ? Carbon : Rosa,
            CornerRadiusTopLeft = 20, CornerRadiusTopRight = 20, CornerRadiusBottomLeft = 20, CornerRadiusBottomRight = 20,
            ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 20, ContentMarginBottom = 20,
            BorderColor = premium ? Rosa : Lila, BorderWidthBottom = 4, BorderWidthTop = 4, BorderWidthLeft = 4, BorderWidthRight = 4,
        };
        var tarjeta = new PanelContainer { Name = "Tarjeta", CustomMinimumSize = new Vector2(0, ladoQr + 40) };
        tarjeta.AddThemeStyleboxOverride("panel", fondo);
        var texto = premium ? Lila : Colors.White;

        Label Etiqueta(string t, string variacion, Color color)
        {
            var l = Ui.Texto(t, variacion, true);
            l.AddThemeColorOverride("font_color", color);
            return l;
        }

        var datos = Ui.Columna(4,
            Etiqueta("Bon&Bun Coffee", "TextoSecundario", texto),
            Etiqueta(nombre, "Titulo", Colors.White),
            Etiqueta(premium ? "Cliente premium" : "Cliente con puntos", "Subtitulo", texto));
        var espacio = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        datos.AddChild(espacio);
        var numero = Etiqueta(Ui.Entero(saldo), "TituloGrande", Colors.White);
        numero.Name = "Saldo";
        datos.AddChild(numero);
        datos.AddChild(Etiqueta(saldo == 1 ? "punto" : "puntos", "Subtitulo", texto));
        datos.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var marcoQr = new PanelContainer();
        marcoQr.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = Colors.White, CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 6,
        });
        var qr = new VistaQr(codigo, ladoQr) { Name = "Qr" };
        var codigoTexto = Ui.Texto(Agrupar(codigo), "Subtitulo");
        codigoTexto.HorizontalAlignment = HorizontalAlignment.Center;
        codigoTexto.AddThemeColorOverride("font_color", Carbon);
        codigoTexto.Name = "Codigo";
        marcoQr.AddChild(Ui.Columna(2, qr, codigoTexto));
        marcoQr.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        var fila = Ui.Fila(18, datos, marcoQr);
        tarjeta.AddChild(fila);
        return tarjeta;
    }

    /// <summary>"BB7K3P9QXA" → "BB 7K3P 9QXA" (más fácil de dictar).</summary>
    public static string Agrupar(string codigo) =>
        codigo.Length == 10 && codigo.StartsWith("BB", StringComparison.Ordinal) ? $"{codigo[..2]} {codigo[2..6]} {codigo[6..]}" : codigo;

    public static string NombreNivel(string nivel) => nivel == "PREMIUM" ? "Premium" : "Con puntos";

    public static string NombreTipo(string tipo) => tipo switch
    {
        "PRODUCTO" => "Producto",
        "DESCUENTO" => "Descuento",
        "OBJETO" => "Objeto de colección",
        _ => tipo,
    };

    public static string NombreMovimiento(string tipo) => tipo switch
    {
        "GANADOS" => "Compra",
        "CANJE" => "Canje",
        "VENCIDOS" => "Vencieron",
        "DEVOLUCION" => "Devolución",
        "CUMPLEANOS" => "Regalo de cumpleaños",
        "AJUSTE" => "Ajuste",
        _ => tipo,
    };

    public static string NombreEstadoCupon(string estado) => estado switch
    {
        "DISPONIBLE" => "Para usar",
        "USADO" => "Usado",
        "ANULADO" => "Devuelto",
        "VENCIDO" => "Vencido",
        _ => estado,
    };

    /// <summary>Un cupón con su código en grande y su QR, para mostrar en la caja.</summary>
    public static void MostrarCupon(CuponDto c)
    {
        var marco = new PanelContainer();
        marco.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = Colors.White, CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 10, ContentMarginBottom = 10,
        });
        var codigo = Ui.Texto(c.Codigo, "TituloGrande");
        codigo.HorizontalAlignment = HorizontalAlignment.Center;
        codigo.AddThemeColorOverride("font_color", Carbon);
        codigo.Name = "Codigo";
        marco.AddChild(Ui.Columna(4, new VistaQr(c.Codigo, 200) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }, codigo));
        marco.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var uso = c.Tipo == "OBJETO"
            ? "Pedilo en la caja de cualquier sucursal: te lo entregan en mano."
            : "Mostralo en la caja o al mozo, o elegilo al hacer tu pedido por la app.";
        var modal = Modal.Abrir(c.Nombre, Ui.Columna(12, Ui.Texto(c.Detalle, "Subtitulo", true), marco,
            Ui.Texto($"{uso} Vale hasta el {c.VenceEn:dd/MM/yyyy}.", "", true)), 460);
        modal.AgregarBoton("Listo", modal.Cerrar);
    }
}
