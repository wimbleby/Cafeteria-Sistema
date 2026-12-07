namespace BonBun.Reglas;

public static class UnidadesInsumo
{
    public const string Gramos = "G";
    public const string Mililitros = "ML";
    public const string Unidad = "UNIDAD";

    public static readonly IReadOnlyList<string> Todas = [Gramos, Mililitros, Unidad];

    public static bool EsValida(string? unidad) => unidad is Gramos or Mililitros or Unidad;
}

public static class TiposMovimientoInventario
{
    public const string Compra = "COMPRA";
    public const string Venta = "VENTA";
    public const string Merma = "MERMA";
    public const string Ajuste = "AJUSTE";
}

public static class EstadosOrdenCompra
{
    public const string Borrador = "BORRADOR";
    public const string Pendiente = "PENDIENTE";
    public const string Aprobada = "APROBADA";
    public const string Rechazada = "RECHAZADA";
    public const string RecibidaParcial = "RECIBIDA_PARCIAL";
    public const string Recibida = "RECIBIDA";
    public const string Cancelada = "CANCELADA";

    public static bool Editable(string estado) => estado is Borrador or Rechazada;
    public static bool Recibible(string estado) => estado is Aprobada or RecibidaParcial;
    public static bool Cancelable(string estado) => estado is Borrador or Pendiente or Rechazada or Aprobada;
}

/// <summary>Una línea de receta de un tamaño: cuánto insumo lleva una unidad del producto.</summary>
public readonly record struct LineaReceta(long InsumoId, decimal Cantidad);

/// <summary>Lo que hace una opción: suma insumo, o reemplaza uno de la receta por otro en la misma cantidad.</summary>
public readonly record struct LineaRecetaComplemento(long InsumoId, decimal Cantidad, long? ReemplazaInsumoId);

public static class ReglasInventario
{
    public const decimal CantidadMaxima = 99_999_999m;

    /// <summary>Cantidades con hasta tres decimales, mayores a 0 (o desde 0 si se permite).</summary>
    public static bool CantidadValida(decimal? cantidad, bool permiteCero = false) =>
        cantidad is { } c && (permiteCero ? c >= 0 : c > 0) && c <= CantidadMaxima && decimal.Round(c, 3) == c;

    /// <summary>
    /// Insumos que consume <paramref name="cantidad"/> unidades de un producto: su receta,
    /// con los reemplazos de las opciones elegidas (por ejemplo, avena en lugar de leche
    /// entera) y lo que suman las demás (un shot extra).
    /// Un reemplazo de algo que la receta no tiene no hace nada.
    /// </summary>
    public static IReadOnlyDictionary<long, decimal> Consumo(
        IEnumerable<LineaReceta> receta, IEnumerable<LineaRecetaComplemento> opciones, int cantidad)
    {
        var total = new Dictionary<long, decimal>();
        foreach (var l in receta) total[l.InsumoId] = total.GetValueOrDefault(l.InsumoId) + l.Cantidad;
        var lista = opciones.ToList();
        foreach (var o in lista.Where(o => o.ReemplazaInsumoId is not null))
        {
            if (!total.Remove(o.ReemplazaInsumoId!.Value, out var reemplazada)) continue;
            total[o.InsumoId] = total.GetValueOrDefault(o.InsumoId) + reemplazada;
        }
        foreach (var o in lista.Where(o => o.ReemplazaInsumoId is null))
            total[o.InsumoId] = total.GetValueOrDefault(o.InsumoId) + o.Cantidad;
        return total.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value * cantidad);
    }

    /// <summary>OK, BAJO (en el mínimo o menos), SIN_STOCK (0) o NEGATIVO (se vendió sin stock cargado).</summary>
    public static string Estado(decimal cantidad, decimal minimo) =>
        cantidad < 0 ? "NEGATIVO" : cantidad == 0 ? "SIN_STOCK" : minimo > 0 && cantidad <= minimo ? "BAJO" : "OK";

    /// <summary>Cuánto pedir para quedar holgado: hasta el doble del mínimo.</summary>
    public static decimal CantidadSugerida(decimal cantidad, decimal minimo) =>
        minimo <= 0 ? 0 : Math.Max(minimo, minimo * 2 - Math.Max(cantidad, 0));

    /// <summary>Días de anticipación para avisar un vencimiento.</summary>
    public const int DiasAvisoVencimiento = 3;
}
