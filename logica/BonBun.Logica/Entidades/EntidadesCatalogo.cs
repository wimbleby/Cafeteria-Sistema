namespace BonBun.Entidades;

// Entidades que reflejan las tablas de la migración V003 (catálogo).
// Los precios son DECIMAL(12,2): en C# siempre decimal, nunca double.

public sealed class Categoria
{
    public long Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    /// <summary>Los productos se venden en tamaños (bebidas). Si no, tienen un solo precio.</summary>
    public bool UsaTamanos { get; set; }
    public int Orden { get; set; }
    public bool Activa { get; set; }
}

public sealed class Producto
{
    public long Id { get; set; }
    public long CategoriaId { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string Sector { get; set; } = "";
    public long? ImagenId { get; set; }
    public int Orden { get; set; }
    public bool Activo { get; set; }
}

public sealed class VarianteProducto
{
    public long Id { get; set; }
    public long ProductoId { get; set; }
    public string Nombre { get; set; } = "";
    public decimal PrecioLista { get; set; }
    public int Orden { get; set; }
    public bool Activa { get; set; }
}

public sealed class GrupoComplemento
{
    public long Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public int Minimo { get; set; }
    public int Maximo { get; set; }
    public int Orden { get; set; }
    public bool Activo { get; set; }
}

public sealed class Complemento
{
    public long Id { get; set; }
    public long GrupoId { get; set; }
    public string Nombre { get; set; } = "";
    public decimal PrecioLista { get; set; }
    public int Orden { get; set; }
    public bool Activo { get; set; }
}

public sealed class Imagen
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    public string TipoMime { get; set; } = "";
    public int Ancho { get; set; }
    public int Alto { get; set; }
    public int TamanoBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public byte[] Contenido { get; set; } = [];
    public DateTime CreadoEn { get; set; }
    public long? CreadoPorId { get; set; }
}
