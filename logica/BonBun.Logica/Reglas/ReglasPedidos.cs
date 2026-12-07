namespace BonBun.Reglas;

public static class CanalesPedido
{
    public const string Salon = "SALON";
    public const string Mostrador = "MOSTRADOR";
    public const string Retiro = "RETIRO";
    public const string Delivery = "DELIVERY";
}

public static class OrigenesPedido
{
    public const string App = "APP";
    public const string Caja = "CAJA";
    public const string Mozo = "MOZO";
}

public static class EstadosPedido
{
    public const string Abierto = "ABIERTO";
    public const string CuentaPedida = "CUENTA_PEDIDA";
    public const string Pendiente = "PENDIENTE";
    public const string Confirmado = "CONFIRMADO";
    public const string EnPreparacion = "EN_PREPARACION";
    public const string Listo = "LISTO";
    public const string EnCamino = "EN_CAMINO";
    public const string Entregado = "ENTREGADO";
    public const string Cerrado = "CERRADO";
    public const string Cancelado = "CANCELADO";
    public const string Rechazado = "RECHAZADO";

    public static readonly IReadOnlySet<string> Finales = new HashSet<string> { Entregado, Cerrado, Cancelado, Rechazado };

    public static bool EsFinal(string estado) => Finales.Contains(estado);
}

/// <summary>
/// Qué cambios de estado se permiten según el canal.
///
///  SALON:      ABIERTO ⇄ CUENTA_PEDIDA → CERRADO
///  MOSTRADOR:  CONFIRMADO → EN_PREPARACION → LISTO → ENTREGADO
///  RETIRO:     PENDIENTE → CONFIRMADO → EN_PREPARACION → LISTO → ENTREGADO
///  DELIVERY:   PENDIENTE → CONFIRMADO → EN_PREPARACION → LISTO → EN_CAMINO → ENTREGADO
///
/// Hacia adelante se puede saltar pasos (por ejemplo, de CONFIRMADO a LISTO), salvo
/// desde PENDIENTE: un pedido de la app primero se acepta (CONFIRMADO) o se rechaza.
/// Cualquier estado no final se puede CANCELAR; RECHAZADO solo desde PENDIENTE.
/// </summary>
public static class MaquinaEstadosPedido
{
    private static readonly Dictionary<string, string[]> Secuencias = new()
    {
        [CanalesPedido.Salon] = [EstadosPedido.Abierto, EstadosPedido.CuentaPedida, EstadosPedido.Cerrado],
        [CanalesPedido.Mostrador] = [EstadosPedido.Confirmado, EstadosPedido.EnPreparacion, EstadosPedido.Listo, EstadosPedido.Entregado],
        [CanalesPedido.Retiro] = [EstadosPedido.Pendiente, EstadosPedido.Confirmado, EstadosPedido.EnPreparacion, EstadosPedido.Listo, EstadosPedido.Entregado],
        [CanalesPedido.Delivery] = [EstadosPedido.Pendiente, EstadosPedido.Confirmado, EstadosPedido.EnPreparacion, EstadosPedido.Listo,
            EstadosPedido.EnCamino, EstadosPedido.Entregado],
    };

    public static string EstadoInicial(string canal) => Secuencias[canal][0];

    public static bool CanalValido(string? canal) => canal is not null && Secuencias.ContainsKey(canal);

    public static IReadOnlyList<string> Siguientes(string canal, string estado)
    {
        if (!Secuencias.TryGetValue(canal, out var secuencia) || EstadosPedido.EsFinal(estado)) return [];
        var resultado = new List<string>();
        if (estado == EstadosPedido.Pendiente)
        {
            resultado.Add(EstadosPedido.Confirmado);
            resultado.Add(EstadosPedido.Rechazado);
        }
        else
        {
            var i = Array.IndexOf(secuencia, estado);
            if (i >= 0) resultado.AddRange(secuencia.Skip(i + 1));
            if (canal == CanalesPedido.Salon && estado == EstadosPedido.CuentaPedida)
                resultado.Insert(0, EstadosPedido.Abierto); // se reabre para pedir algo más
        }
        resultado.Add(EstadosPedido.Cancelado);
        return resultado;
    }

    public static bool PuedePasar(string canal, string desde, string hacia) => Siguientes(canal, desde).Contains(hacia);
}

public readonly record struct Coordenadas(decimal Latitud, decimal Longitud);

public static class ReglasDelivery
{
    public const decimal RadioMinimoKm = 0.5m;
    public const decimal RadioMaximoKm = 50m;

    /// <summary>Distancia en línea recta (fórmula de Haversine), en km con dos decimales.</summary>
    public static decimal DistanciaKm(Coordenadas a, Coordenadas b) =>
        new Punto(a.Latitud, a.Longitud).distancia(new Punto(b.Latitud, b.Longitud));

    /// <summary>Envío fijo; gratis si el subtotal llega al monto configurado (si hay).</summary>
    public static decimal CostoEnvio(decimal subtotal, decimal costoFijo, decimal? gratisDesde) =>
        gratisDesde is { } umbral && subtotal >= umbral ? 0 : costoFijo;

    public static bool CoordenadasValidas(decimal? latitud, decimal? longitud) =>
        latitud is { } la && longitud is { } lo && la is >= -90 and <= 90 && lo is >= -180 and <= 180 && !(la == 0 && lo == 0);
}
