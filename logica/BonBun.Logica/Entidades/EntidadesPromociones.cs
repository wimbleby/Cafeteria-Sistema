namespace BonBun.Entidades;

// Entidades de la migración V014 (promociones).

public sealed class Promocion
{
    public long Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string Beneficio { get; set; } = "";
    public decimal Valor { get; set; }
    public decimal? Tope { get; set; }
    public string Aplicacion { get; set; } = "";
    public string? Codigo { get; set; }
    public string Segmento { get; set; } = "TODOS";
    public string Canales { get; set; } = "TODOS";
    public decimal? MontoMinimo { get; set; }
    public DateTime? VigenteDesde { get; set; }
    public DateTime? VigenteHasta { get; set; }
    public int DiasSemana { get; set; } = 127;
    public TimeSpan? HoraDesde { get; set; }
    public TimeSpan? HoraHasta { get; set; }
    public int? LimiteUsos { get; set; }
    public int? LimitePorCliente { get; set; }
    public bool LimiteClienteAnual { get; set; }
    public int Prioridad { get; set; }
    public bool Combinable { get; set; }
    public bool CombinaConCupones { get; set; }
    public bool Activa { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
    public long? ActualizadoPorId { get; set; }
}

public sealed class GrupoPromocion
{
    public long Id { get; set; }
    public long PromocionId { get; set; }
    public string Nombre { get; set; } = "";
    public int Cantidad { get; set; } = 1;
    public int Orden { get; set; }
    public List<long> ProductoIds { get; set; } = [];
    public List<long> CategoriaIds { get; set; } = [];
}

public sealed class PedidoPromocion
{
    public long Id { get; set; }
    public long PedidoId { get; set; }
    public long PromocionId { get; set; }
    public string Nombre { get; set; } = "";
    public string Origen { get; set; } = "";
    public decimal Descuento { get; set; }
    public string? Detalle { get; set; }
    public string? Motivo { get; set; }
    public long? ClienteUsuarioId { get; set; }
    public long? AplicadaPorId { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime ActualizadoEn { get; set; }
    /// <summary>Nombre de quien la aplicó (solo al listar).</summary>
    public string? AplicadaPor { get; set; }
}
