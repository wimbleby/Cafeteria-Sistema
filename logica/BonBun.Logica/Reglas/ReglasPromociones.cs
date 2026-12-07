namespace BonBun.Reglas;

public static class BeneficiosPromocion
{
    public const string Porcentaje = "PORCENTAJE";
    public const string Monto = "MONTO";
    public const string PrecioFijo = "PRECIO_FIJO";
    public const string SegundaUnidad = "SEGUNDA_UNIDAD";
    public const string Regalo = "REGALO";
    public static readonly IReadOnlyList<string> Todos = [Porcentaje, Monto, PrecioFijo, SegundaUnidad, Regalo];
}

public static class AplicacionesPromocion
{
    public const string Automatica = "AUTOMATICA";
    public const string Codigo = "CODIGO";
    public const string Manual = "MANUAL";
    public static readonly IReadOnlyList<string> Todas = [Automatica, Codigo, Manual];
}

public static class SegmentosPromocion
{
    public const string Todos = "TODOS";
    public const string Clientes = "CLIENTES";
    public const string Nuevos = "NUEVOS";
    public const string Premium = "PREMIUM";
    public const string Cumpleanos = "CUMPLEANOS";
    /// <summary>Primera compra de quien se registró con el código de un cliente.</summary>
    public const string Invitados = "INVITADOS";
    /// <summary>Clientes con amigos invitados que ya hicieron su primera compra (un beneficio por amigo).</summary>
    public const string Invitadores = "INVITADORES";
    public static readonly IReadOnlyList<string> Lista = [Todos, Clientes, Nuevos, Premium, Cumpleanos, Invitados, Invitadores];
}

public static class CanalesPromocion
{
    public const string Todos = "TODOS";
    public const string Local = "LOCAL";
    public const string App = "APP";
    public static readonly IReadOnlyList<string> Lista = [Todos, Local, App];

    public static bool Acepta(string canales, string canalPedido) => canales switch
    {
        Local => canalPedido is CanalesPedido.Salon or CanalesPedido.Mostrador,
        App => canalPedido is CanalesPedido.Retiro or CanalesPedido.Delivery,
        _ => true,
    };
}

/// <summary>Una unidad vendida (un ítem de cantidad 3 son tres unidades).</summary>
/// <param name="Precio">Precio de la unidad con sus opciones.</param>
/// <param name="PrecioBase">Precio de la unidad sin opciones (lo que cubren el combo y el regalo).</param>
public readonly record struct UnidadPromo(long ItemId, long ProductoId, long CategoriaId, string Nombre, decimal Precio, decimal PrecioBase);

/// <summary>Grupo de un combo: cuántas unidades y de qué productos o categorías (vacío: cualquiera).</summary>
public sealed record GrupoPromo(string Nombre, int Cantidad, IReadOnlySet<long> Productos, IReadOnlySet<long> Categorias)
{
    public bool Acepta(UnidadPromo u) =>
        (Productos.Count == 0 && Categorias.Count == 0) || Productos.Contains(u.ProductoId) || Categorias.Contains(u.CategoriaId);
}

/// <summary>Una promoción ya filtrada por vigencia, sucursal, segmento, etc. Forzada: la cargó el cliente o el personal.</summary>
public sealed record PromoParaPedido(
    long Id, string Nombre, string Beneficio, decimal Valor, decimal? Tope, int Prioridad, bool Combinable, bool Forzada,
    IReadOnlyList<GrupoPromo> Grupos);

public sealed record PromoCalculada(long PromocionId, decimal Descuento, string Detalle);

/// <summary>
/// Motor de promociones (puro, sin base de datos).
///
/// Reglas:
///  * Cada unidad recibe un solo beneficio: lo que usa una promoción ya no lo usa otra.
///  * Orden: primero las que cargó el cliente o el personal; después por prioridad
///    (mayor primero); a igual prioridad, las de productos puntuales antes que las de
///    todo el pedido y, por último, la que más descuenta.
///  * Una promoción no combinable va sola: si ya se aplicó otra, se saltea; y si ella
///    se aplicó, no entra ninguna más.
///  * Combos: se arman todos los que se puedan, eligiendo las unidades más caras primero.
///  * El total nunca supera <c>maximo</c> (lo que queda después de los cupones).
/// </summary>
public static class ReglasPromociones
{
    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Expande los ítems en unidades.</summary>
    public static List<UnidadPromo> Unidades(IEnumerable<(long ItemId, long ProductoId, long CategoriaId, string Nombre, decimal PrecioUnitario, decimal Opciones, int Cantidad)> items) =>
        items.SelectMany(i => Enumerable.Repeat(new UnidadPromo(i.ItemId, i.ProductoId, i.CategoriaId, i.Nombre, i.PrecioUnitario,
            Math.Max(0, i.PrecioUnitario - i.Opciones)), Math.Max(0, i.Cantidad))).ToList();

    /// <summary>Descuento de una promoción sobre las unidades libres (índices de <paramref name="unidades"/>).</summary>
    public static (decimal Descuento, List<int> Usadas, string Detalle) Calcular(PromoParaPedido p, IReadOnlyList<UnidadPromo> unidades, IReadOnlyCollection<int> libres)
    {
        var vacio = (0m, new List<int>(), "");
        var disponibles = libres.Where(i => unidades[i].Precio > 0).ToList();
        if (disponibles.Count == 0) return vacio;

        // Elegibles: las que entran en algún grupo (o todas si no hay grupos).
        var elegibles = p.Grupos.Count == 0 ? disponibles : disponibles.Where(i => p.Grupos.Any(g => g.Acepta(unidades[i]))).ToList();

        switch (p.Beneficio)
        {
            case BeneficiosPromocion.SegundaUnidad:
            {
                var orden = elegibles.OrderByDescending(i => unidades[i].Precio).ToList();
                var usadas = new List<int>();
                decimal d = 0;
                for (var k = 0; k + 1 < orden.Count; k += 2)
                {
                    usadas.Add(orden[k]);
                    usadas.Add(orden[k + 1]);
                    d += R(unidades[orden[k + 1]].Precio * Math.Min(p.Valor, 100) / 100);
                }
                d = Tope(d, p.Tope);
                var pares = usadas.Count / 2;
                return d <= 0 ? vacio : (d, usadas, pares == 1 ? $"2.ª unidad al {Numero(p.Valor)}%" : $"{pares} pares, 2.ª unidad al {Numero(p.Valor)}%");
            }
            case BeneficiosPromocion.Regalo:
            {
                if (elegibles.Count == 0) return vacio;
                var elegida = elegibles.OrderByDescending(x => unidades[x].PrecioBase).First();
                var d = Tope(unidades[elegida].PrecioBase, p.Tope);
                return d <= 0 ? vacio : (d, new List<int> { elegida }, $"Regalo: {unidades[elegida].Nombre}");
            }
        }

        if (p.Grupos.Count == 0)
        {
            var suma = elegibles.Sum(i => unidades[i].Precio);
            var d = p.Beneficio switch
            {
                BeneficiosPromocion.Porcentaje => Tope(R(suma * Math.Min(p.Valor, 100) / 100), p.Tope),
                BeneficiosPromocion.Monto => Math.Min(p.Valor, suma),
                _ => 0,
            };
            return d <= 0 ? vacio : (d, elegibles, p.Beneficio == BeneficiosPromocion.Porcentaje
                ? $"{Numero(p.Valor)}% en {Productos(elegibles.Count)}" : $"$ {Numero(p.Valor)} menos");
        }

        // Combos: se llenan primero los grupos con menos candidatas, con las unidades más caras.
        var libresCombo = new HashSet<int>(elegibles);
        var porPrecio = p.Beneficio == BeneficiosPromocion.PrecioFijo;
        var usadasCombos = new List<int>();
        var nombres = new List<string>();
        decimal total = 0;
        var combos = 0;
        while (true)
        {
            var combo = new List<int>();
            var completo = true;
            foreach (var g in p.Grupos.OrderBy(g => libresCombo.Count(i => g.Acepta(unidades[i]))))
            {
                var elegidas = libresCombo.Where(i => !combo.Contains(i) && g.Acepta(unidades[i]))
                    .OrderByDescending(i => porPrecio ? unidades[i].PrecioBase : unidades[i].Precio).Take(g.Cantidad).ToList();
                if (elegidas.Count < g.Cantidad) { completo = false; break; }
                combo.AddRange(elegidas);
            }
            if (!completo) break;
            var d = p.Beneficio switch
            {
                BeneficiosPromocion.Porcentaje => R(combo.Sum(i => unidades[i].Precio) * Math.Min(p.Valor, 100) / 100),
                BeneficiosPromocion.Monto => Math.Min(p.Valor, combo.Sum(i => unidades[i].Precio)),
                BeneficiosPromocion.PrecioFijo => Math.Max(0, combo.Sum(i => unidades[i].PrecioBase) - p.Valor),
                _ => 0,
            };
            if (d <= 0) break;
            combos++;
            total += d;
            usadasCombos.AddRange(combo);
            if (combos == 1) nombres.AddRange(combo.Select(i => unidades[i].Nombre));
            foreach (var i in combo) libresCombo.Remove(i);
        }
        total = Tope(total, p.Tope);
        if (total <= 0) return vacio;
        var detalle = combos == 1 ? $"Combo: {string.Join(" + ", nombres)}" : $"{combos} combos";
        return (total, usadasCombos, detalle);
    }

    /// <summary>Decide qué promociones se aplican y cuánto descuenta cada una.</summary>
    /// <returns>Las aplicadas con descuento y, además, las forzadas que no se pudieron aplicar (descuento 0 y el motivo).</returns>
    public static List<PromoCalculada> Resolver(IReadOnlyList<PromoParaPedido> candidatas, IReadOnlyList<UnidadPromo> unidades, decimal maximo)
    {
        var todas = Enumerable.Range(0, unidades.Count).ToList();
        var orden = candidatas
            .Select(p => (Promo: p, Estimado: Calcular(p, unidades, todas).Descuento))
            .OrderByDescending(x => x.Promo.Forzada).ThenByDescending(x => x.Promo.Prioridad)
            .ThenByDescending(x => x.Promo.Grupos.Count > 0) // las específicas antes que las de todo el pedido
            .ThenByDescending(x => x.Estimado).ThenBy(x => x.Promo.Id)
            .Select(x => x.Promo).ToList();

        var libres = new HashSet<int>(todas);
        var aplicadas = new List<(PromoParaPedido Promo, decimal Descuento, string Detalle)>();
        var resultado = new List<PromoCalculada>();
        foreach (var p in orden)
        {
            if (aplicadas.Count > 0 && (!p.Combinable || aplicadas.Any(a => !a.Promo.Combinable)))
            {
                if (p.Forzada)
                {
                    var otra = aplicadas.FirstOrDefault(a => !a.Promo.Combinable).Promo ?? aplicadas[0].Promo;
                    resultado.Add(new PromoCalculada(p.Id, 0, $"No se combina con «{otra.Nombre}»."));
                }
                continue;
            }
            var (d, usadas, detalle) = Calcular(p, unidades, libres.ToList());
            if (d <= 0)
            {
                if (p.Forzada) resultado.Add(new PromoCalculada(p.Id, 0, "Todavía no hay productos del pedido que entren en esta promoción."));
                continue;
            }
            foreach (var i in usadas) libres.Remove(i);
            aplicadas.Add((p, d, detalle));
        }

        // Nunca más que lo que queda por cobrar de los productos.
        var restante = Math.Max(0, maximo);
        foreach (var (promo, d, detalle) in aplicadas)
        {
            var final = Math.Min(d, restante);
            restante -= final;
            resultado.Add(new PromoCalculada(promo.Id, final, detalle));
        }
        return resultado;
    }

    /// <summary>Lunes = bit 0 … domingo = bit 6.</summary>
    public static bool DiaHabilitado(int diasSemana, DayOfWeek dia)
    {
        var bit = dia == DayOfWeek.Sunday ? 6 : (int)dia - 1;
        return (diasSemana & (1 << bit)) != 0;
    }

    /// <summary>Si la hora cae en la franja (si "hasta" es menor que "desde", cruza la medianoche).</summary>
    public static bool EnHorario(TimeOnly? desde, TimeOnly? hasta, TimeOnly hora)
    {
        if (desde is null || hasta is null || desde == hasta) return true;
        return desde < hasta ? hora >= desde && hora < hasta : hora >= desde || hora < hasta;
    }

    public static string NormalizarCodigo(string? codigo) =>
        new((codigo ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static decimal Tope(decimal d, decimal? tope) => tope is { } t && t > 0 ? Math.Min(d, t) : d;
    private static string Numero(decimal v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace(".", ",");
    private static string Productos(int n) => n == 1 ? "1 producto" : $"{n} productos";
}
