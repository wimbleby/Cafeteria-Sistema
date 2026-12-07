using System.Globalization;
using System.Security.Cryptography;

namespace BonBun.Reglas;

public static class TiposRecompensa
{
    public const string Producto = "PRODUCTO";
    public const string Descuento = "DESCUENTO";
    public const string Objeto = "OBJETO";

    public static bool EsValido(string? tipo) => tipo is Producto or Descuento or Objeto;

    /// <summary>Los que se aplican a un pedido (el objeto se entrega en mano).</summary>
    public static bool SeAplicaAPedido(string tipo) => tipo is Producto or Descuento;
}

public static class EstadosCupon
{
    public const string Disponible = "DISPONIBLE";
    public const string Usado = "USADO";
    public const string Anulado = "ANULADO";
    public const string Vencido = "VENCIDO";
}

public static class OrigenesCupon
{
    public const string Puntos = "PUNTOS";
    public const string Cumpleanos = "CUMPLEANOS";
}

public static class TiposMovimientoPuntos
{
    public const string Ganados = "GANADOS";
    public const string Canje = "CANJE";
    public const string Vencidos = "VENCIDOS";
    public const string Devolucion = "DEVOLUCION";
    public const string Cumpleanos = "CUMPLEANOS";
    public const string Ajuste = "AJUSTE";
}

public static class OrigenesPremium
{
    public const string Automatico = "AUTOMATICO";
    public const string Manual = "MANUAL";
}

/// <summary>Un lote de puntos (una acreditación) con lo que le queda y cuándo vence.</summary>
public readonly record struct LotePuntos(long Id, int Restante, DateOnly VenceEn);

/// <summary>Un producto del pedido, para calcular el descuento de un cupón.</summary>
public readonly record struct ItemParaCupon(long ItemId, long VarianteId, decimal PrecioBase, int Cantidad);

/// <summary>Un cupón aplicado al pedido.</summary>
public readonly record struct CuponParaPedido(long Id, string Tipo, long? VarianteId, decimal? Porcentaje, decimal? Tope);

/// <summary>
/// Reglas del programa de fidelización (puntos, vencimientos, premium,
/// cumpleaños y cupones). Sin acceso a datos: se prueban solas.
/// </summary>
public static class ReglasFidelizacion
{
    /// <summary>Solo suman los pedidos propios: la app (retiro o delivery) y el local (caja o mozo). Nunca PedidosYa, Rappi u otras.</summary>
    public static bool OrigenSumaPuntos(string origen) => origen is OrigenesPedido.App or OrigenesPedido.Caja or OrigenesPedido.Mozo;

    /// <summary>Puntos por lo gastado: 1 cada <paramref name="pesosPorPunto"/>, sin redondear para arriba.</summary>
    public static int PuntosPorMonto(decimal monto, decimal pesosPorPunto) =>
        monto <= 0 || pesosPorPunto <= 0 ? 0 : (int)Math.Floor(monto / pesosPorPunto);

    /// <summary>Lo que cuenta para los puntos: lo que pagó por los productos (sin el envío, con los descuentos).</summary>
    public static decimal MontoQueSuma(decimal total, decimal costoEnvio) => Math.Max(0, total - costoEnvio);

    public static DateOnly VenceEn(DateOnly acreditado, int meses) => acreditado.AddMonths(meses);

    /// <summary>Saldo vigente: lo que queda de los lotes que no vencieron.</summary>
    public static int Saldo(IEnumerable<LotePuntos> lotes, DateOnly hoy) => lotes.Where(l => l.VenceEn >= hoy).Sum(l => l.Restante);

    /// <summary>
    /// De qué lotes salen <paramref name="puntos"/>: primero los que vencen antes.
    /// Devuelve null si no alcanzan los puntos vigentes.
    /// </summary>
    public static IReadOnlyList<(long LoteId, int Puntos)>? Consumir(IEnumerable<LotePuntos> lotes, int puntos, DateOnly hoy)
    {
        if (puntos <= 0) return [];
        var resultado = new List<(long, int)>();
        var falta = puntos;
        foreach (var l in lotes.Where(l => l.Restante > 0 && l.VenceEn >= hoy).OrderBy(l => l.VenceEn).ThenBy(l => l.Id))
        {
            var toma = Math.Min(falta, l.Restante);
            resultado.Add((l.Id, toma));
            falta -= toma;
            if (falta == 0) return resultado;
        }
        return null;
    }

    public static bool EsPremium(DateTime? desde, DateOnly? hasta, DateOnly hoy) => desde is not null && (hasta is null || hasta >= hoy);

    /// <summary>Premium automático: tantas compras (con puntos) en los últimos días.</summary>
    public static bool CalificaPremium(int comprasEnPeriodo, int comprasNecesarias) => comprasNecesarias > 0 && comprasEnPeriodo >= comprasNecesarias;

    /// <summary>
    /// El cumpleaños que cae cerca de hoy (desde <paramref name="dias"/> antes hasta <paramref name="dias"/> después),
    /// o null si hoy no está en ese período. El 29 de febrero se festeja el 28 en los años no bisiestos.
    /// </summary>
    public static DateOnly? CumpleanosCercano(DateOnly nacimiento, DateOnly hoy, int dias)
    {
        foreach (var anio in new[] { hoy.Year - 1, hoy.Year, hoy.Year + 1 })
        {
            var dia = Math.Min(nacimiento.Day, DateTime.DaysInMonth(anio, nacimiento.Month));
            var cumple = new DateOnly(anio, nacimiento.Month, dia);
            if (hoy >= cumple.AddDays(-dias) && hoy <= cumple.AddDays(dias)) return cumple;
        }
        return null;
    }

    /// <summary>Precio de un producto sin las opciones (lo que cubre un cupón de producto).</summary>
    public static decimal PrecioBase(decimal precioUnitario, decimal opciones) => Math.Max(0, precioUnitario - opciones);

    /// <summary>
    /// Descuento de cada cupón aplicado: el de producto cubre una unidad de ese tamaño (sin opciones; cada unidad
    /// la cubre un solo cupón); el de descuento, un porcentaje de los productos (con tope, y sin pasar de lo que
    /// queda después de los cupones de producto). Si el producto ya no está en el pedido, ese cupón descuenta 0.
    /// </summary>
    public static IReadOnlyDictionary<long, decimal> Descuentos(IReadOnlyList<CuponParaPedido> cupones, IReadOnlyList<ItemParaCupon> items)
    {
        var resultado = new Dictionary<long, decimal>();
        var unidadesLibres = items.ToDictionary(i => i.ItemId, i => i.Cantidad);
        var subtotal = items.Sum(i => i.PrecioBase * i.Cantidad);
        decimal cubierto = 0;
        foreach (var c in cupones.Where(c => c.Tipo == TiposRecompensa.Producto).OrderBy(c => c.Id))
        {
            // La unidad más cara de ese tamaño que siga libre.
            var item = items.Where(i => i.VarianteId == c.VarianteId && unidadesLibres[i.ItemId] > 0)
                .OrderByDescending(i => i.PrecioBase).Cast<ItemParaCupon?>().FirstOrDefault();
            if (item is { } x)
            {
                unidadesLibres[x.ItemId]--;
                resultado[c.Id] = Redondear(x.PrecioBase);
                cubierto += resultado[c.Id];
            }
            else resultado[c.Id] = 0;
        }
        var resto = Math.Max(0, subtotal - cubierto);
        foreach (var c in cupones.Where(c => c.Tipo == TiposRecompensa.Descuento).OrderBy(c => c.Id))
        {
            var d = Redondear(resto * (c.Porcentaje ?? 0) / 100m);
            if (c.Tope is { } tope) d = Math.Min(d, tope);
            d = Math.Min(d, resto);
            resultado[c.Id] = d;
            resto -= d;
        }
        foreach (var c in cupones.Where(c => !TiposRecompensa.SeAplicaAPedido(c.Tipo))) resultado[c.Id] = 0;
        return resultado;
    }

    // Formato argentino sin depender de la cultura instalada: 5.000 y 12,5.
    private static string Miles(decimal v) => v.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", ".");
    private static string Numero(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture).Replace(".", ",");

    /// <summary>Qué da un cupón, en palabras: "Cubre un Latte (Mediano)", "10 % de descuento (hasta $ 5.000)", "Se retira en el local".</summary>
    public static string Detalle(string tipo, string? producto, decimal? porcentaje, decimal? tope) => tipo switch
    {
        TiposRecompensa.Producto => $"Cubre {producto ?? "el producto"} sin opciones extra",
        TiposRecompensa.Descuento => $"{Numero(porcentaje ?? 0)} % de descuento"
                                     + (tope is { } t ? $" (hasta $ {Miles(t)})" : ""),
        _ => "Se retira en el local",
    };

    private static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    // Sin letras ni números que se confunden al dictarlos o leerlos (0/O, 1/I/L, 5/S, 2/Z, 8/B).
    private const string Alfabeto = "34679ACDEFGHJKMNPQRTUVWXY";

    /// <summary>Código al azar con prefijo: "BB" + 8 para la tarjeta, "C" + 7 para los cupones.</summary>
    public static string NuevoCodigo(string prefijo, int largo)
    {
        Span<char> c = stackalloc char[largo];
        for (var i = 0; i < largo; i++) c[i] = Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)];
        return prefijo + new string(c);
    }

    /// <summary>Normaliza lo que escribe o escanea la caja: sin espacios, guiones ni minúsculas.</summary>
    public static string NormalizarCodigo(string? codigo) =>
        new((codigo ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
