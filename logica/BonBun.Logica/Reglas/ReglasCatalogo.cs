using System.Buffers.Binary;

namespace BonBun.Reglas;

/// <summary>Límites de precios y textos del catálogo.</summary>
public static class ReglasPrecio
{
    public const decimal Maximo = 9_999_999.99m;

    /// <summary>Precio con a lo sumo dos decimales, dentro del rango. Las variantes no pueden valer 0; los complementos sí.</summary>
    public static bool Valido(decimal? precio, bool permiteCero) =>
        precio is { } p
        && p >= (permiteCero ? 0m : 0.01m)
        && p <= Maximo
        && decimal.Round(p, 2) == p;

    public static decimal Redondear(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
}

public static class ReglasCatalogo
{
    public static bool TextoValido(string? valor, int maximo) =>
        !string.IsNullOrWhiteSpace(valor) && valor.Trim().Length <= maximo;

    public static bool OpcionalValido(string? valor, int maximo) =>
        valor is null || valor.Trim().Length <= maximo;

    public static bool OrdenValido(int orden) => orden is >= 0 and <= 100_000;

    /// <summary>Clave para comparar nombres sin importar mayúsculas ni espacios de más.</summary>
    public static string ClaveNombre(string nombre) =>
        string.Join(' ', nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}

// ---------------------------------------------------------------------
// Cálculo de precios. Puro: recibe los precios ya resueltos para la
// sucursal (propio de la sucursal o, si no tiene, el de lista).
// ---------------------------------------------------------------------

public sealed record ReglaGrupo(long Id, string Nombre, int Minimo, int Maximo);

public sealed record OpcionElegida(long Id, long GrupoId, string Nombre, decimal Precio);

public sealed record LineaPrecio(string Concepto, decimal Importe);

public sealed record Cotizacion(decimal PrecioUnitario, int Cantidad, decimal Total, IReadOnlyList<LineaPrecio> Lineas);

public static class CalculadoraPrecios
{
    public const int CantidadMaxima = 50;

    /// <summary>
    /// Precio unitario = variante + complementos elegidos. Total = unitario × cantidad.
    /// Valida que cada grupo respete su mínimo y su máximo, y que las opciones
    /// pertenezcan a grupos que el producto ofrece.
    /// </summary>
    public static (Cotizacion? Cotizacion, IReadOnlyList<string> Errores) Cotizar(
        string producto, string variante, decimal precioVariante,
        IReadOnlyList<ReglaGrupo> gruposDelProducto, IReadOnlyList<OpcionElegida> elegidas, int cantidad)
    {
        var errores = new List<string>();
        if (cantidad < 1 || cantidad > CantidadMaxima)
            errores.Add($"La cantidad debe estar entre 1 y {CantidadMaxima}.");
        if (precioVariante <= 0)
            errores.Add("El producto no tiene un precio válido.");

        var porGrupo = elegidas.GroupBy(o => o.GrupoId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var grupoId in porGrupo.Keys.Where(id => gruposDelProducto.All(g => g.Id != id)))
            errores.Add($"\"{porGrupo[grupoId][0].Nombre}\" no se puede agregar a este producto.");
        if (elegidas.Select(o => o.Id).Distinct().Count() != elegidas.Count)
            errores.Add("Elegiste la misma opción más de una vez.");

        foreach (var grupo in gruposDelProducto)
        {
            var cuantas = porGrupo.GetValueOrDefault(grupo.Id)?.Count ?? 0;
            if (cuantas < grupo.Minimo)
                errores.Add(grupo.Minimo == 1
                    ? $"Elegí una opción de \"{grupo.Nombre}\"."
                    : $"Elegí al menos {grupo.Minimo} opciones de \"{grupo.Nombre}\".");
            if (cuantas > grupo.Maximo)
                errores.Add(grupo.Maximo == 1
                    ? $"En \"{grupo.Nombre}\" se puede elegir una sola opción."
                    : $"En \"{grupo.Nombre}\" se pueden elegir hasta {grupo.Maximo} opciones.");
        }
        if (errores.Count > 0)
            return (null, errores);

        var lineas = new List<LineaPrecio> { new($"{producto} ({variante})", ReglasPrecio.Redondear(precioVariante)) };
        lineas.AddRange(elegidas.Select(o => new LineaPrecio(o.Nombre, ReglasPrecio.Redondear(o.Precio))));
        var unitario = lineas.Sum(l => l.Importe);
        return (new Cotizacion(unitario, cantidad, ReglasPrecio.Redondear(unitario * cantidad), lineas), errores);
    }
}

// ---------------------------------------------------------------------
// Imágenes: se identifica el formato por su contenido (no por la
// extensión ni por lo que diga el cliente) y se leen las medidas del
// encabezado. Solo PNG, JPEG y WebP.
// ---------------------------------------------------------------------

public sealed record InfoImagen(string TipoMime, int Ancho, int Alto);

public static class ValidadorImagen
{
    public const int TamanoMaximoBytes = 1_572_864; // 1,5 MB
    public const int LadoMinimo = 64;
    public const int LadoMaximo = 4096;

    /// <summary>Devuelve el formato y las medidas, o un mensaje de error.</summary>
    public static (InfoImagen? Info, string? Error) Validar(ReadOnlySpan<byte> datos)
    {
        if (datos.Length == 0)
            return (null, "El archivo está vacío.");
        if (datos.Length > TamanoMaximoBytes)
            return (null, "La imagen pesa más de 1,5 MB. Achicala o guardala con más compresión.");
        var info = Analizar(datos);
        if (info is null)
            return (null, "El archivo no es una imagen PNG, JPG o WebP válida.");
        if (info.Ancho < LadoMinimo || info.Alto < LadoMinimo)
            return (null, $"La imagen es muy chica: tiene que medir al menos {LadoMinimo}×{LadoMinimo} píxeles.");
        if (info.Ancho > LadoMaximo || info.Alto > LadoMaximo)
            return (null, $"La imagen es muy grande: puede medir hasta {LadoMaximo}×{LadoMaximo} píxeles.");
        return (info, null);
    }

    public static InfoImagen? Analizar(ReadOnlySpan<byte> d)
    {
        try
        {
            if (d.Length >= 24 && d[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })
                && d.Slice(12, 4).SequenceEqual("IHDR"u8))
                return Crear("image/png", (int)BinaryPrimitives.ReadUInt32BigEndian(d.Slice(16, 4)), (int)BinaryPrimitives.ReadUInt32BigEndian(d.Slice(20, 4)));

            if (d.Length >= 4 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF)
                return AnalizarJpeg(d);

            if (d.Length >= 30 && d[..4].SequenceEqual("RIFF"u8) && d.Slice(8, 4).SequenceEqual("WEBP"u8))
                return AnalizarWebp(d);
        }
        catch (ArgumentOutOfRangeException)
        {
            // Encabezado cortado o mal formado.
        }
        return null;
    }

    private static InfoImagen? AnalizarJpeg(ReadOnlySpan<byte> d)
    {
        var i = 2;
        while (i + 4 <= d.Length)
        {
            if (d[i] != 0xFF) return null;
            var marcador = d[i + 1];
            if (marcador == 0xFF) { i++; continue; } // relleno
            i += 2;
            if (marcador is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7)) continue; // sin largo
            if (marcador is 0xD9 or 0xDA) return null; // fin o datos sin haber encontrado medidas
            var largo = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(i, 2));
            if (largo < 2) return null;
            // SOF0..SOF15, salvo DHT (C4), JPG (C8) y DAC (CC).
            if (marcador is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return Crear("image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(d.Slice(i + 5, 2)), BinaryPrimitives.ReadUInt16BigEndian(d.Slice(i + 3, 2)));
            i += largo;
        }
        return null;
    }

    private static InfoImagen? AnalizarWebp(ReadOnlySpan<byte> d)
    {
        var fragmento = d.Slice(12, 4);
        if (fragmento.SequenceEqual("VP8X"u8))
            return Crear("image/webp", 1 + (d[24] | d[25] << 8 | d[26] << 16), 1 + (d[27] | d[28] << 8 | d[29] << 16));
        if (fragmento.SequenceEqual("VP8L"u8))
        {
            if (d[20] != 0x2F) return null;
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(21, 4));
            return Crear("image/webp", (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }
        if (fragmento.SequenceEqual("VP8 "u8))
        {
            if (d[23] != 0x9D || d[24] != 0x01 || d[25] != 0x2A) return null;
            return Crear("image/webp", BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(26, 2)) & 0x3FFF,
                BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(28, 2)) & 0x3FFF);
        }
        return null;
    }

    private static InfoImagen? Crear(string tipo, int ancho, int alto) =>
        ancho > 0 && alto > 0 ? new InfoImagen(tipo, ancho, alto) : null;
}
