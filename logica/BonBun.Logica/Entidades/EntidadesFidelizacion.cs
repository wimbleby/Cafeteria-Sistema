namespace BonBun.Entidades;

/// <summary>Reglas del programa (una sola fila, editable).</summary>
public sealed class ProgramaFidelizacion
{
    public decimal PesosPorPunto { get; set; }
    public int MesesVigencia { get; set; }
    public int PremiumCompras { get; set; }
    public int PremiumDias { get; set; }
    public int PremiumMeses { get; set; }
    public int CumpleanosPuntos { get; set; }
    public int CumpleanosDias { get; set; }
    public int CuponDias { get; set; }
    public bool Activo { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

/// <summary>La tarjeta del cliente: su código (va en el QR) y su nivel.</summary>
public sealed class CuentaFidelizacion
{
    public long UsuarioId { get; set; }
    public string Codigo { get; set; } = "";
    public DateTime? PremiumDesde { get; set; }
    public DateTime? PremiumHasta { get; set; }
    public string? PremiumOrigen { get; set; }
    public bool PremiumAutomaticoBloqueado { get; set; }
    public int? UltimoCumpleanos { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}

public sealed class Recompensa
{
    public long Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string Tipo { get; set; } = "";
    public int Puntos { get; set; }
    public long? VarianteId { get; set; }
    public decimal? Porcentaje { get; set; }
    public decimal? Tope { get; set; }
    public int? Stock { get; set; }
    public bool SoloPremium { get; set; }
    public bool RegaloCumpleanos { get; set; }
    public bool Activa { get; set; }
    public int Orden { get; set; }
}

/// <summary>Lo que el cliente canjeó (o eligió de regalo): se usa con su código.</summary>
public sealed class Cupon
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    public long UsuarioId { get; set; }
    public long RecompensaId { get; set; }
    public string Nombre { get; set; } = "";
    public string Tipo { get; set; } = "";
    public long? VarianteId { get; set; }
    public decimal? Porcentaje { get; set; }
    public decimal? Tope { get; set; }
    public int Puntos { get; set; }
    public string Origen { get; set; } = "";
    public string Estado { get; set; } = "";
    public DateTime VenceEn { get; set; }
    public long? PedidoId { get; set; }
    public decimal? Descuento { get; set; }
    public long? SucursalId { get; set; }
    public DateTime? UsadoEn { get; set; }
    public long? UsadoPorId { get; set; }
    public string? MotivoAnulacion { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
}
