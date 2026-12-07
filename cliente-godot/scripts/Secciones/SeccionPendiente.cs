using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Sección de un módulo que todavía no está construido. Muestra qué va a
/// hacer y en qué etapa del plan llega; no tiene botones de acción para no
/// aparentar funciones que aún no existen.
/// </summary>
public partial class SeccionPendiente : VBoxContainer
{
    private ItemMenu? _item;

    public void Configurar(ItemMenu item) => _item = item;

    public override void _Ready()
    {
        if (_item is null) return;
        GetNode<Label>("%Titulo").Text = _item.Titulo;
        GetNode<Label>("%Estado").Text = $"En construcción (etapa {_item.Etapa})";
        GetNode<Label>("%Descripcion").Text = _item.Descripcion;
    }
}
