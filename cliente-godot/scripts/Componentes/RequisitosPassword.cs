using System.Linq;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Lista de requisitos de contraseña que se va tildando mientras se escribe.
/// Es solo una ayuda: la regla real la valida el servidor.
/// </summary>
public sealed class RequisitosPassword
{
    private readonly Label _largo;
    private readonly Label _letra;
    private readonly Label _numero;

    public RequisitosPassword(VBoxContainer contenedor, int largoMinimo = 8)
    {
        _largo = Agregar(contenedor, $"al menos {largoMinimo} caracteres");
        _letra = Agregar(contenedor, "al menos una letra");
        _numero = Agregar(contenedor, "al menos un número");
        LargoMinimo = largoMinimo;
        Actualizar("");
    }

    public int LargoMinimo { get; }

    public bool Cumple(string password) =>
        password.Length >= LargoMinimo && password.Any(char.IsLetter) && password.Any(char.IsDigit);

    public void Actualizar(string password)
    {
        Marcar(_largo, password.Length >= LargoMinimo);
        Marcar(_letra, password.Any(char.IsLetter));
        Marcar(_numero, password.Any(char.IsDigit));
    }

    private static Label Agregar(VBoxContainer contenedor, string texto)
    {
        var l = new Label { ThemeTypeVariation = "TextoSecundario", Text = texto };
        l.SetMeta("texto", texto);
        contenedor.AddChild(l);
        return l;
    }

    private static void Marcar(Label l, bool ok)
    {
        var texto = l.GetMeta("texto").AsString();
        // Texto además de color: el estado no depende solo del color.
        l.Text = (ok ? "Listo: " : "Falta: ") + texto;
        l.ThemeTypeVariation = ok ? "TextoExito" : "TextoSecundario";
    }
}
