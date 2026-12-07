using System;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Interruptor de modo claro / oscuro: una pastilla con un sol o una luna que
/// se desliza. Está a la vista en el ingreso, el registro y la barra de la app
/// (en celulares, arriba a la derecha). Recuerda la elección en el equipo.
/// </summary>
public partial class InterruptorTema : Button
{
    private float _posicion;
    private Tween? _animacion;

    public InterruptorTema()
    {
        Flat = true;
        FocusMode = FocusModeEnum.All;
        CustomMinimumSize = new Vector2(64, 34);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        AddThemeStyleboxOverride("hover_pressed", new StyleBoxEmpty());
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    public override void _Ready()
    {
        _posicion = Apariencia.Oscuro ? 1 : 0;
        Actualizar();
        Pressed += () => Configuracion.Instancia.GuardarModoOscuro(!Apariencia.Oscuro);
        Apariencia.Cambio += AlCambiar;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    public override void _ExitTree() => Apariencia.Cambio -= AlCambiar;

    private void AlCambiar()
    {
        Actualizar();
        _animacion?.Kill();
        var destino = Apariencia.Oscuro ? 1f : 0f;
        if (Configuracion.Instancia.ReducirAnimaciones || !IsInsideTree())
        {
            _posicion = destino;
            QueueRedraw();
            return;
        }
        _animacion = CreateTween();
        _animacion.TweenMethod(Callable.From<float>(p => { _posicion = p; QueueRedraw(); }), _posicion, destino, 0.18f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void Actualizar() =>
        TooltipText = Apariencia.Oscuro ? "Modo oscuro activado (tocá para volver al claro)" : "Activar el modo oscuro";

    public override void _Draw()
    {
        var alto = Size.Y;
        var pista = new Rect2(0, (Size.Y - alto) / 2, Size.X, alto);
        var fondoPista = new Color("#E4D9E2").Lerp(new Color("#9E4F80"), _posicion);
        var caja = new StyleBoxFlat { BgColor = fondoPista };
        caja.SetCornerRadiusAll((int)(alto / 2));
        if (HasFocus() || IsHovered())
        {
            caja.BorderColor = new Color("#C075A2");
            caja.SetBorderWidthAll(2);
        }
        DrawStyleBox(caja, pista);

        var radio = alto / 2 - 4;
        var centro = new Vector2(Mathf.Lerp(alto / 2, Size.X - alto / 2, _posicion), Size.Y / 2);
        var perilla = new Color("#FFFFFF").Lerp(new Color("#171416"), _posicion);
        DrawCircle(centro, radio, perilla, true, -1, true);

        if (_posicion < 0.5f)
        {
            // Sol.
            var sol = new Color("#C075A2");
            DrawCircle(centro, radio * 0.38f, sol, true, -1, true);
            for (var i = 0; i < 8; i++)
            {
                var dir = Vector2.FromAngle(Mathf.Tau * i / 8);
                DrawLine(centro + dir * radio * 0.55f, centro + dir * radio * 0.78f, sol, 2, true);
            }
        }
        else
        {
            // Luna: un círculo claro tapado en parte por otro del color de la perilla.
            DrawCircle(centro, radio * 0.6f, new Color("#E4D9E2"), true, -1, true);
            DrawCircle(centro + new Vector2(radio * 0.32f, -radio * 0.24f), radio * 0.5f, perilla, true, -1, true);
        }
    }

    /// <summary>Fila "Modo oscuro" + interruptor, alineada a la derecha (para la parte de arriba de una tarjeta).</summary>
    public static HBoxContainer FilaArriba(string variacion = "TextoSecundario")
    {
        var fila = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        fila.AddThemeConstantOverride("separation", 8);
        var texto = Ui.Texto("Modo oscuro", variacion);
        texto.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        fila.AddChild(texto);
        fila.AddChild(new InterruptorTema());
        return fila;
    }
}
