using System;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using BonBunCoffee.Pantallas;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Los puntos del cliente: su tarjeta con QR (para mostrar en la caja), el
/// saldo y lo que vence, el regalo de cumpleaños, las recompensas para
/// canjear, sus cupones y el historial de movimientos.
/// </summary>
public partial class SeccionMisPuntos : VBoxContainer
{
    private enum Pestana { Tarjeta, Recompensas, Cupones, Movimientos }

    private HBoxContainer _pestanas = null!;
    private Label _ayuda = null!;
    private HFlowContainer _barra = null!;
    private VBoxContainer _filas = null!;
    private Pestana _pestana = Pestana.Tarjeta;
    private MiFidelizacionDto? _datos;

    public override void _Ready()
    {
        GetNode<OptionButton>("%Sucursal").Visible = false;
        _pestanas = GetNode<HBoxContainer>("%Pestanas");
        _ayuda = GetNode<Label>("%Ayuda");
        _barra = GetNode<HFlowContainer>("%Barra");
        _filas = GetNode<VBoxContainer>("%Filas");
        var grupo = new ButtonGroup();
        foreach (var (p, texto) in new[] { (Pestana.Tarjeta, "Mi tarjeta"), (Pestana.Recompensas, "Canjear"), (Pestana.Cupones, "Mis cupones"),
                     (Pestana.Movimientos, "Movimientos") })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = p == _pestana };
            var pestana = p;
            b.Pressed += () => { _pestana = pestana; Dibujar(); };
            _pestanas.AddChild(b);
        }
        _ = CargarAsync();
    }

    /// <summary>Va a una pestaña (desde una prueba o después de un canje).</summary>
    public void IrA(string pestana)
    {
        _pestana = Enum.Parse<Pestana>(pestana);
        foreach (var b in _pestanas.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.GetIndex() == (int)_pestana);
        Dibujar();
    }

    private async Task CargarAsync()
    {
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        var r = await Muestra.O("/api/v1/mi-fidelizacion", () => new controlMiFidelizacion().obtener());
        if (!IsInsideTree()) return;
        Ui.Limpiar(_filas);
        if (!r.Exito) { _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        Mostrar(r.Valor!);
    }

    private void Mostrar(MiFidelizacionDto datos)
    {
        _datos = datos;
        Dibujar();
    }

    private void Dibujar()
    {
        if (_datos is not { } d) return;
        Ui.Limpiar(_barra);
        Ui.Limpiar(_filas);
        switch (_pestana)
        {
            case Pestana.Tarjeta: DibujarTarjeta(d); break;
            case Pestana.Recompensas: DibujarRecompensas(d); break;
            case Pestana.Cupones: DibujarCupones(d); break;
            case Pestana.Movimientos: DibujarMovimientos(d); break;
        }
    }

    private static PanelContainer Panel(Control contenido, string variacion = "FilaLista")
    {
        var p = new PanelContainer { ThemeTypeVariation = variacion };
        p.AddChild(contenido);
        return p;
    }

    // =================================================================
    // Mi tarjeta
    // =================================================================

    private void DibujarTarjeta(MiFidelizacionDto d)
    {
        var p = d.Programa;
        _ayuda.Text = "Mostrá el QR en la caja o al mozo cada vez que comprás: así sumás puntos y podés usar tus cupones.";
        var nombre = d.Apodo is { Length: > 0 } apodo ? apodo : d.Nombre;
        var tarjeta = TarjetaFidelizacion.Crear(nombre, d.Codigo, d.Nivel, d.Saldo);
        tarjeta.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        tarjeta.CustomMinimumSize = new Vector2(Mathf.Min(560, Mathf.Max(320, _filas.Size.X)), tarjeta.CustomMinimumSize.Y);
        _filas.AddChild(tarjeta);

        var info = Ui.Columna(6);
        info.AddChild(Ui.Texto(d.ProximoVencimiento is { } v
            ? $"{Ui.Entero(v.Puntos)} {(v.Puntos == 1 ? "punto vence" : "puntos vencen")} el {v.VenceEn:dd/MM/yyyy}: usalos antes."
            : "No tenés puntos por vencer.", "", true));
        info.AddChild(Ui.Texto(d.Nivel == "PREMIUM"
            ? d.PremiumHasta is { } hasta ? $"Sos cliente premium hasta el {hasta:dd/MM/yyyy}: tenés recompensas exclusivas." : "Sos cliente premium: tenés recompensas exclusivas."
            : $"Para ser cliente premium: {p.PremiumCompras} compras en {p.PremiumDias} días (llevás {d.ComprasEnPeriodo}). Los premium tienen recompensas exclusivas.",
            "TextoSecundario", true));
        _filas.AddChild(Panel(info, "TarjetaPlana"));

        DibujarCumpleanos(d);

        var como = Ui.Columna(6, Ui.Texto("Cómo funciona", "Subtitulo"),
            Ui.Texto($"• Cada {Ui.Precio(p.PesosPorPunto)} que gastás en Bon&Bun suman 1 punto: en el local (mostrando tu QR) o pidiendo por esta app. "
                     + "El envío no suma, y los pedidos por otras apps (PedidosYa, Rappi…) tampoco.", "", true),
            Ui.Texto($"• Los puntos duran {p.MesesVigencia} meses. Cuando canjeás, se usan primero los que vencen antes.", "", true),
            Ui.Texto($"• Canjear te da un cupón con código que vale {p.CuponDias} días. Si no lo usás, lo podés devolver y recuperás los puntos.", "", true));
        if (!p.Activo) como.AddChild(Ui.Texto("El programa está en pausa: por ahora no se suman puntos ni se puede canjear.", "TextoError", true));
        _filas.AddChild(Panel(como, "TarjetaPlana"));

        var invitar = Ui.Columna(8, Ui.Texto("Invitá a un amigo", "Subtitulo"), new Cargando());
        _filas.AddChild(Panel(invitar, "TarjetaPlana"));
        _ = DibujarInvitacionAsync(invitar);
    }

    // "Trae a un amigo": tu código para compartir y, si todavía no compraste, el de quien te invitó.
    private async Task DibujarInvitacionAsync(VBoxContainer col)
    {
        var r = await Muestra.O("/api/v1/mi-fidelizacion/invitacion", () => new controlMiInvitacion().obtener());
        if (!GodotObject.IsInstanceValid(col)) return;
        while (col.GetChildCount() > 1) col.GetChild(1).Free();
        if (!r.Exito) { col.AddChild(Ui.Texto(r.Error!.Mensaje, "TextoError", true)); return; }
        var i = r.Valor!;
        col.AddChild(Ui.Texto(i.BeneficioActivo
            ? "Compartí tu código: tu amigo tiene un descuento en su primera compra y, cuando la retira, vos ganás un descuento para tu próxima compra."
            : "Compartí tu código con tus amigos. (Por ahora el beneficio de invitar está en pausa: te avisamos cuando se active.)", "", true));
        var codigo = Ui.Texto(i.Codigo, "TituloGrande");
        var copiar = Ui.Boton("Copiar invitación", () =>
        {
            DisplayServer.ClipboardSet(i.Mensaje);
            Navegacion.Instancia.MostrarAviso("Invitación copiada: pegala en WhatsApp o donde quieras.", TipoAviso.Exito);
        }, "BotonSecundario");
        copiar.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        col.AddChild(Ui.Fila(12, codigo, copiar));
        col.AddChild(Ui.Texto(i.Invitados == 0 ? "Todavía no invitaste a nadie."
            : $"Invitaste a {i.Invitados} {(i.Invitados == 1 ? "amigo" : "amigos")} · {i.Completadas} ya {(i.Completadas == 1 ? "hizo" : "hicieron")} su primera compra"
              + (i.BeneficiosDisponibles > 0 ? $" · tenés {i.BeneficiosDisponibles} {(i.BeneficiosDisponibles == 1 ? "descuento" : "descuentos")} para usar (se aplica solo en tu próxima compra)." : "."),
            "TextoSecundario", true));
        if (i.InvitadoPor is { } quien)
            col.AddChild(Ui.Texto($"Te invitó {quien}.", "TextoSecundario", true));
        else if (i.PuedeUsarCodigo)
        {
            var (cCampo, campo, error) = Ui.Campo("¿Te invitó alguien? Cargá su código antes de tu primera compra", "AMIGO…");
            cCampo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var usar = Ui.Boton("Usar código", async () =>
            {
                error.Visible = false;
                var u = await new controlMiInvitacion().usarCodigo(new PeticionCodigoInvitacion(Codigo: campo.Text.Trim()));
                if (!GodotObject.IsInstanceValid(col)) return;
                if (!u.Exito)
                {
                    error.Text = u.Error!.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? u.Error.Mensaje;
                    error.Visible = true;
                    return;
                }
                Navegacion.Instancia.MostrarAviso("¡Listo! Tu primera compra tiene el descuento de invitado.", TipoAviso.Exito);
                await DibujarInvitacionAsync(col);
            }, "BotonSecundario");
            usar.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            col.AddChild(Ui.Fila(8, cCampo, usar));
        }
    }

    private void DibujarCumpleanos(MiFidelizacionDto d)
    {
        var c = d.Cumpleanos;
        var col = Ui.Columna(8, Ui.Texto("Tu regalo de cumpleaños", "Subtitulo"));
        switch (c.Estado)
        {
            case "SIN_FECHA":
                col.AddChild(Ui.Texto("Cargá tu fecha de nacimiento en Mi cuenta y, cuando se acerque tu cumple, elegís un regalo.", "", true));
                var ir = Ui.Boton("Ir a Mi cuenta", () => PantallaInicio.Actual?.Abrir("mi-cuenta"), "BotonSecundario");
                ir.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                col.AddChild(ir);
                break;
            case "FUERA_DE_FECHA":
                col.AddChild(Ui.Texto(c.Desde is { } desde && c.Hasta is { } hasta
                    ? $"Lo vas a poder elegir del {desde:dd/MM} al {hasta:dd/MM}: {OpcionesTexto(c)}."
                    : "Todavía no es la fecha.", "", true));
                break;
            case "YA_ELEGIDO":
                col.AddChild(Ui.Texto("Ya elegiste tu regalo de este cumpleaños. ¡Feliz cumple!", "", true));
                break;
            default:
                col.AddChild(Ui.Texto($"¡Feliz cumpleaños! Elegí tu regalo (hasta el {c.Hasta:dd/MM}):", "", true));
                var opciones = new HFlowContainer { Name = "RegalosCumpleanos" };
                opciones.AddThemeConstantOverride("h_separation", 10);
                opciones.AddThemeConstantOverride("v_separation", 10);
                foreach (var o in c.Opciones)
                {
                    var opcion = o;
                    opciones.AddChild(Ui.Boton(o.Nombre, () => _ = ElegirRegaloAsync(opcion.Nombre, new PeticionCumpleanos(opcion.Id, null), true), "BotonSecundario"));
                }
                if (c.Puntos > 0)
                    opciones.AddChild(Ui.Boton($"{Ui.Entero(c.Puntos)} puntos", () => _ = ElegirRegaloAsync($"{c.Puntos} puntos", new PeticionCumpleanos(null, true), false), "BotonSecundario"));
                col.AddChild(opciones);
                break;
        }
        _filas.AddChild(Panel(col, "TarjetaPlana"));
    }

    private static string OpcionesTexto(CumpleanosDto c)
    {
        var nombres = c.Opciones.Select(o => o.Nombre.ToLowerInvariant()).ToList();
        if (c.Puntos > 0) nombres.Add($"{c.Puntos} puntos");
        return nombres.Count == 0 ? "un regalo" : nombres.Count == 1 ? nombres[0] : string.Join(", ", nombres.Take(nombres.Count - 1)) + " o " + nombres[^1];
    }

    private async Task ElegirRegaloAsync(string regalo, PeticionCumpleanos cuerpo, bool esCupon)
    {
        if (!await Modal.ConfirmarAsync("Tu regalo de cumpleaños", $"¿Elegís {regalo}? Se elige una sola vez por cumpleaños.", "Elegir")) return;
        var r = await new controlMiFidelizacion().cumpleanos(cuerpo);
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error); return; }
        Mostrar(r.Valor!);
        Navegacion.Instancia.MostrarAviso("¡Feliz cumpleaños! Tu regalo ya está en tu cuenta.", TipoAviso.Exito);
        var cupon = r.Valor!.Cupones.FirstOrDefault(x => x.Origen == "CUMPLEANOS" && x.Estado == "DISPONIBLE");
        if (esCupon && cupon is not null) TarjetaFidelizacion.MostrarCupon(cupon);
    }

    // =================================================================
    // Recompensas
    // =================================================================

    private void DibujarRecompensas(MiFidelizacionDto d)
    {
        _ayuda.Text = $"Tenés {Ui.Entero(d.Saldo)} puntos. Canjear te da un cupón con código: lo usás en la caja o al pedir por la app.";
        foreach (var grupo in d.Recompensas.GroupBy(r => r.Tipo))
        {
            _filas.AddChild(Ui.Texto(grupo.Key switch { "PRODUCTO" => "Productos", "DESCUENTO" => "Descuentos", _ => "Objetos de colección" }, "Subtitulo"));
            foreach (var r in grupo)
            {
                var titulo = Ui.Fila(8, Ui.Texto(r.Nombre, "", true), Ui.Insignia($"{Ui.Entero(r.Puntos)} puntos", "InsigniaRosa"));
                if (r.SoloPremium) titulo.AddChild(Ui.Insignia("Premium", "Insignia"));
                if (r.Stock is { } stock and <= 10) titulo.AddChild(Ui.Insignia(stock == 0 ? "Agotado" : $"Quedan {stock}", "InsigniaApagada"));
                var col = Ui.Columna(2, titulo);
                if (r.Descripcion is { } desc) col.AddChild(Ui.Texto(desc, "TextoSecundario", true));
                if (!r.PuedeCanjear && r.MotivoNoCanjeable is { } motivo) col.AddChild(Ui.Texto(motivo, "TextoSecundario", true));
                col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var recompensa = r;
                var canjear = Ui.Boton("Canjear", () => _ = CanjearAsync(recompensa));
                canjear.Disabled = !r.PuedeCanjear;
                canjear.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                var panel = Panel(Ui.Fila(10, col, canjear));
                panel.Name = "Recompensa" + r.Id;
                _filas.AddChild(panel);
            }
        }
        if (d.Recompensas.Count == 0) _filas.AddChild(Ui.Texto("Todavía no hay recompensas para canjear.", "TextoSecundario", true));
    }

    private async Task CanjearAsync(RecompensaDto r)
    {
        if (!await Modal.ConfirmarAsync($"Canjear {r.Nombre}",
                $"Se descuentan {Ui.Entero(r.Puntos)} puntos y te damos un cupón que vale {_datos?.Programa.CuponDias ?? 30} días.", "Canjear"))
            return;
        var c = await new controlMiFidelizacion().canjear(new PeticionCanje(RecompensaId: r.Id));
        if (!IsInsideTree()) return;
        if (!c.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(c.Error!), TipoAviso.Error); return; }
        Navegacion.Instancia.MostrarAviso($"¡Listo! Canjeaste {r.Nombre}.", TipoAviso.Exito);
        TarjetaFidelizacion.MostrarCupon(c.Valor!);
        _pestana = Pestana.Cupones;
        foreach (var b in _pestanas.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.GetIndex() == (int)_pestana);
        await CargarAsync();
    }

    // =================================================================
    // Cupones y movimientos
    // =================================================================

    private void DibujarCupones(MiFidelizacionDto d)
    {
        _ayuda.Text = "Mostrá el código (o su QR) en la caja o al mozo, o elegilo al confirmar un pedido por la app. Los objetos se retiran en la caja.";
        var disponibles = d.Cupones.Where(c => c.Estado == "DISPONIBLE").ToList();
        _filas.AddChild(Ui.Texto(disponibles.Count == 0 ? "No tenés cupones para usar." : $"Para usar ({disponibles.Count})", "Subtitulo"));
        foreach (var c in d.Cupones)
        {
            var cupon = c;
            var activo = c.Estado == "DISPONIBLE";
            var titulo = Ui.Fila(8, Ui.Texto(c.Nombre, "", true), Ui.Insignia(TarjetaFidelizacion.NombreEstadoCupon(c.Estado), activo ? "InsigniaRosa" : "InsigniaApagada"));
            if (c.Origen == "CUMPLEANOS") titulo.AddChild(Ui.Insignia("Cumpleaños", "Insignia"));
            var detalle = activo ? $"{c.Detalle} · código {c.Codigo} · vence el {c.VenceEn:dd/MM/yyyy}"
                : c.Estado == "USADO" ? $"Usado el {c.UsadoEn?.ToLocalTime():dd/MM/yyyy}" + (c.PedidoNumero is { } n ? $" en el pedido #{n}" : "")
                    + (c.Descuento is > 0 and var desc ? $" (−{Ui.Precio(desc)})" : "")
                : c.Estado == "VENCIDO" ? $"Venció el {c.VenceEn:dd/MM/yyyy}" : "Devuelto: recuperaste los puntos.";
            var col = Ui.Columna(2, titulo, Ui.Texto(detalle, "TextoSecundario", true));
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var fila = Ui.Fila(8, col);
            if (activo)
            {
                fila.AddChild(Ui.Boton("Ver código", () => TarjetaFidelizacion.MostrarCupon(cupon), "BotonSecundario"));
                if (c.Origen == "PUNTOS")
                    fila.AddChild(Ui.Boton("Devolver", () => _ = DevolverAsync(cupon), "BotonEnlace"));
            }
            foreach (var b in fila.GetChildren().OfType<Button>()) b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var panel = Panel(fila);
            panel.Name = "Cupon" + c.Id;
            if (!activo) panel.Modulate = new Color(1, 1, 1, 0.65f);
            _filas.AddChild(panel);
        }
    }

    private async Task DevolverAsync(CuponDto c)
    {
        if (!await Modal.ConfirmarAsync("Devolver el cupón", $"Recuperás los {Ui.Entero(c.Puntos)} puntos de «{c.Nombre}» (los que todavía no vencieron).",
                "Devolver"))
            return;
        var r = await new controlMiFidelizacion().devolver(c.Id);
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error); return; }
        Mostrar(r.Valor!);
        Navegacion.Instancia.MostrarAviso("Cupón devuelto: recuperaste los puntos.", TipoAviso.Exito);
    }

    private void DibujarMovimientos(MiFidelizacionDto d)
    {
        _ayuda.Text = "Lo que sumaste y usaste, del más nuevo al más viejo.";
        if (d.Movimientos.Count == 0) _filas.AddChild(Ui.Texto("Todavía no tenés movimientos. ¡Mostrá tu QR en tu próxima compra!", "TextoSecundario", true));
        foreach (var m in d.Movimientos)
        {
            var origen = m.PedidoNumero is { } n ? $"Pedido #{n}" : m.Cupon ?? m.Motivo ?? "";
            var col = Ui.Columna(2, Ui.Texto($"{TarjetaFidelizacion.NombreMovimiento(m.Tipo)}" + (origen.Length > 0 ? $" · {origen}" : ""), "", true),
                Ui.Texto($"{Ui.Fecha(m.CreadoEn)} · te quedaron {Ui.Entero(m.SaldoDespues)}", "TextoSecundario", true));
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var puntos = Ui.Texto((m.Puntos > 0 ? "+" : "−") + Ui.Entero(Math.Abs(m.Puntos)), "Subtitulo");
            if (m.Puntos < 0) puntos.AddThemeColorOverride("font_color", Apariencia.Acento);
            _filas.AddChild(Panel(Ui.Fila(10, col, puntos)));
        }
    }
}
