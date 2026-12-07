using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>Indicador de carga: un arco rosa que gira.</summary>
public partial class Cargando : Control
{
	private float _angulo;

	public Cargando()
	{
		CustomMinimumSize = new Vector2(36, 36);
		MouseFilter = MouseFilterEnum.Ignore;
		SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		SizeFlagsVertical = SizeFlags.ShrinkCenter;
	}

	public override void _Process(double delta)
	{
		if (!IsVisibleInTree()) return;
		_angulo = (_angulo + (float)delta * 5.5f) % Mathf.Tau;
		QueueRedraw();
	}

	public override void _Draw()
	{
		var centro = Size / 2;
		var radio = Mathf.Min(Size.X, Size.Y) / 2 - 4;
		DrawArc(centro, radio, 0, Mathf.Tau, 48, Apariencia.Borde, 4, true);
		DrawArc(centro, radio, _angulo, _angulo + Mathf.Pi * 0.6f, 24, Apariencia.Acento, 4, true);
	}
}
