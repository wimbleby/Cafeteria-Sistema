using System.Text.RegularExpressions;

namespace BonBun.Reglas;

public static class MediosPago
{
    public const string Efectivo = "EFECTIVO";
    public const string Debito = "DEBITO";
    public const string Credito = "CREDITO";
    public const string Transferencia = "TRANSFERENCIA";
    public const string Qr = "QR";
    public const string Nfc = "NFC";

    public static readonly IReadOnlyList<string> Todos = [Efectivo, Debito, Credito, Transferencia, Qr, Nfc];

    public static bool EsValido(string? medio) => medio is not null && Todos.Contains(medio);

    public static string Nombre(string medio) => medio switch
    {
        Efectivo => "Efectivo",
        Debito => "Débito",
        Credito => "Crédito",
        Transferencia => "Transferencia",
        Qr => "QR",
        Nfc => "NFC (sin contacto)",
        _ => medio,
    };
}

public static class EstadosPago
{
    public const string Aprobado = "APROBADO";
    public const string Anulado = "ANULADO";
}

public static class EstadosTurno
{
    public const string Abierto = "ABIERTO";
    public const string Cerrado = "CERRADO";
}

public static class TiposMovimientoCaja
{
    public const string Ingreso = "INGRESO";
    public const string Egreso = "EGRESO";

    public static bool EsValido(string? tipo) => tipo is Ingreso or Egreso;
}

public static class ReglasCaja
{
    public const decimal MontoMaximo = 9_999_999.99m;

    /// <summary>Vuelto de un pago en efectivo (lo recibido menos lo que se aplica al pedido).</summary>
    public static decimal Vuelto(decimal monto, decimal? recibido) => recibido is { } r && r > monto ? r - monto : 0;

    /// <summary>Efectivo que tiene que haber en la caja al cerrar.</summary>
    public static decimal EfectivoEsperado(decimal fondoInicial, decimal cobrosEfectivo, decimal ingresos, decimal egresos) =>
        fondoInicial + cobrosEfectivo + ingresos - egresos;

    /// <summary>Positivo: sobra; negativo: falta.</summary>
    public static decimal Diferencia(decimal contado, decimal esperado) => contado - esperado;

    /// <summary>
    /// La referencia es para el número de operación o comprobante. Nunca un número de tarjeta:
    /// se rechaza cualquier secuencia de 13 o más dígitos seguidos (aunque tenga espacios o guiones).
    /// </summary>
    public static bool ReferenciaValida(string? referencia)
    {
        if (string.IsNullOrWhiteSpace(referencia)) return true;
        if (referencia.Trim().Length > 60) return false;
        return !PareceTarjeta.IsMatch(referencia.Replace(" ", "").Replace("-", ""));
    }

    private static readonly Regex PareceTarjeta = new(@"\d{13,}", RegexOptions.CultureInvariant);

    /// <summary>Para cerrar una mesa o entregar un pedido tiene que estar cobrado completo.</summary>
    public static bool ExigeCobroCompleto(string estadoNuevo) => estadoNuevo is EstadosPedido.Cerrado or EstadosPedido.Entregado;

    public static decimal Saldo(decimal total, decimal pagado) => total > pagado ? total - pagado : 0;
}

/// <summary>Estados de cada producto en las comandas.</summary>
public static class EstadosItem
{
    public const string Pendiente = "PENDIENTE";
    public const string EnPreparacion = "EN_PREPARACION";
    public const string Listo = "LISTO";
    public const string Entregado = "ENTREGADO";

    /// <summary>Barra y cocina avanzan de a un paso, o lo vuelven atrás si se equivocaron (de listo a preparación).</summary>
    public static bool PuedePasar(string desde, string hacia) => (desde, hacia) switch
    {
        (Pendiente, EnPreparacion) or (Pendiente, Listo) or (EnPreparacion, Listo) => true,
        (EnPreparacion, Pendiente) or (Listo, EnPreparacion) => true,
        _ => false,
    };

    /// <summary>Lo de mostrador no se prepara: nace listo.</summary>
    public static string Inicial(string sector) => sector == "MOSTRADOR" ? Listo : Pendiente;
}
