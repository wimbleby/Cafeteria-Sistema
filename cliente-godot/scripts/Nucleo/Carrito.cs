using System;
using System.Collections.Generic;
using System.Linq;
using BonBunCoffee.Modelos;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// El pedido que el cliente está armando en la app (en memoria). Es de una
/// sola sucursal: si cambia de sucursal, se vacía. Los precios que muestra son
/// orientativos; el total lo confirma siempre el servidor al cotizar.
/// </summary>
public static class Carrito
{
    private static readonly List<ItemElegido> _items = [];

    public static event Action? Cambio;

    public static long? SucursalId { get; private set; }
    public static IReadOnlyList<ItemElegido> Items => _items;
    public static int Cantidad => _items.Sum(i => i.Cantidad);
    public static decimal TotalEstimado => _items.Sum(i => i.Total);

    /// <summary>Devuelve false si el carrito tenía productos de otra sucursal (y no agrega).</summary>
    public static bool Agregar(long sucursalId, ItemElegido item)
    {
        if (SucursalId is { } s && s != sucursalId && _items.Count > 0) return false;
        SucursalId = sucursalId;
        var igual = _items.FindIndex(i => i.MismoProducto(item));
        if (igual >= 0)
            _items[igual] = _items[igual] with { Cantidad = _items[igual].Cantidad + item.Cantidad, Total = _items[igual].Total + item.Total };
        else
            _items.Add(item);
        Cambio?.Invoke();
        return true;
    }

    public static void Quitar(ItemElegido item)
    {
        _items.Remove(item);
        Cambio?.Invoke();
    }

    public static void Vaciar()
    {
        _items.Clear();
        SucursalId = null;
        Cambio?.Invoke();
    }
}
