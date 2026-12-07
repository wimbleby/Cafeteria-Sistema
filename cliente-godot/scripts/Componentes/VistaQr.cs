using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>Dibuja un código QR (con su margen blanco) del tamaño pedido. Lo lee el lector de la caja o la cámara de un celular.</summary>
public partial class VistaQr : Control
{
    private const int Borde = 4;
    private bool[,] _modulos = new bool[0, 0];
    private string _texto = "";

    public VistaQr() { }

    public VistaQr(string texto, float lado)
    {
        CustomMinimumSize = new Vector2(lado, lado);
        MouseFilter = MouseFilterEnum.Ignore;
        Texto = texto;
    }

    /// <summary>Lo que lleva el QR (el código de la tarjeta o del cupón).</summary>
    public string Texto
    {
        get => _texto;
        set
        {
            _texto = value;
            _modulos = string.IsNullOrEmpty(value) ? new bool[0, 0] : CodigoQr.Generar(value);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var lado = Mathf.Min(Size.X, Size.Y);
        DrawRect(new Rect2(Vector2.Zero, new Vector2(lado, lado)), Colors.White);
        var n = _modulos.GetLength(0);
        if (n == 0) return;
        // Módulos enteros en píxeles, centrados: así el lector no ve bordes borrosos.
        var modulo = Mathf.Max(1, Mathf.FloorToInt(lado / (n + Borde * 2)));
        var inicio = new Vector2((lado - modulo * n) / 2f, (lado - modulo * n) / 2f).Floor();
        var tinta = new Color("#373536");
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                if (_modulos[y, x])
                    DrawRect(new Rect2(inicio + new Vector2(x * modulo, y * modulo), new Vector2(modulo, modulo)), tinta);
    }
}
