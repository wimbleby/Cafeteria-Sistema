using System.Collections.Generic;
using System.Linq;

namespace BonBunCoffee.Modelos;

// Clases propias de las pantallas (los datos del sistema vienen de BonBun.Contratos).

/// <summary>Cómo saludar a la persona: su apodo si eligió uno; si no, su nombre.</summary>
public static class Saludo
{
    public static string NombrePara(PerfilUsuario p) => string.IsNullOrWhiteSpace(p.Cliente?.Apodo) ? p.Nombre : p.Cliente!.Apodo!;
}

/// <summary>
/// Un producto armado (tamaño, opciones, cantidad), listo para mandar en un pedido.
/// Detalle: el producto sin la cantidad ("Latte (Mediano) · Avena"). Total: el de todas las unidades.
/// </summary>
public sealed record ItemElegido(long ProductoId, long VarianteId, List<long> ComplementoIds, int Cantidad, string? Notas,
    string Detalle, decimal Total)
{
    public string Descripcion => (Cantidad > 1 ? $"{Cantidad} × " : "") + Detalle;

    public bool MismoProducto(ItemElegido otro) =>
        ProductoId == otro.ProductoId && VarianteId == otro.VarianteId && Notas == otro.Notas
        && ComplementoIds.Order().SequenceEqual(otro.ComplementoIds.Order());

    /// <summary>El ítem como lo recibe la clase control del pedido.</summary>
    public PeticionItemPedido ParaPeticion() => new(ProductoId, VarianteId, ComplementoIds, Cantidad, Notas);
}
