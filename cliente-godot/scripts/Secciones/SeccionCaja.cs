using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Caja y cobros: abrir la caja con el efectivo inicial, cobrar lo pendiente
/// (mesas con la cuenta pedida primero), registrar ingresos y egresos de
/// efectivo y cerrarla contando el efectivo. Quien cobra cuenta "a ciegas"
/// (sin ver cuánto debería haber); el encargado ve el esperado y puede anular
/// cobros con motivo.
/// </summary>
public partial class SeccionCaja : VBoxContainer
{
    private OptionButton _sucursal = null!;
    private OptionButton _caja = null!;
    private Label _estado = null!;
    private HFlowContainer _acciones = null!;
    private VBoxContainer _contenido = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private List<CajaDto> _cajas = [];
    private long? _sucursalId;
    private long? _cajaId;
    private TurnoDto? _turno;
    private int _consulta;

    private static bool Supervisa => Sesion.Instancia.Tiene("caja.supervisar");
    private static bool Opera => Sesion.Instancia.Tiene("caja.operar");

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _caja = GetNode<OptionButton>("%Caja");
        _estado = GetNode<Label>("%Estado");
        _acciones = GetNode<HFlowContainer>("%Acciones");
        _contenido = GetNode<VBoxContainer>("%Contenido");
        var nueva = GetNode<Button>("%NuevaCaja");
        nueva.Visible = Supervisa;
        nueva.Pressed += NuevaCaja;
        GetNode<Button>("%Historial").Pressed += Historial;
        _sucursal.ItemSelected += indice =>
        {
            _sucursalId = SucursalesDeTrabajo.Ultima = _sucursales[(int)indice].Id;
            _cajaId = null;
            _ = CargarAsync(true);
        };
        _caja.ItemSelected += indice =>
        {
            _cajaId = _cajas[(int)indice].Id;
            _ = CargarAsync(true);
        };
        var reloj = new Timer { WaitTime = 15, Autostart = true };
        reloj.Timeout += () => { if (_sucursalId is not null) _ = CargarAsync(false); };
        AddChild(reloj);
        _ = IniciarAsync();
    }

    private async Task IniciarAsync()
    {
        _sucursales = await SucursalesDeTrabajo.CargarAsync();
        if (!IsInsideTree()) return;
        _sucursalId = SucursalesDeTrabajo.Llenar(_sucursal, _sucursales);
        if (_sucursalId is null)
        {
            _contenido.AddChild(Ui.Texto("No tenés ninguna sucursal asignada.", "Subtitulo", true));
            return;
        }
        await CargarAsync(true);
    }

    private async Task CargarAsync(bool mostrarCarga)
    {
        if (_sucursalId is not { } sucursalId) return;
        var consulta = ++_consulta;
        if (mostrarCarga)
        {
            Ui.Limpiar(_contenido);
            _contenido.AddChild(new Cargando());
        }
        var rCajas = await new controlCaja().listarCajas(sucursalId);
        if (consulta != _consulta || !IsInsideTree()) return;
        if (!rCajas.Exito)
        {
            if (!mostrarCarga) return;
            Ui.Limpiar(_contenido);
            _contenido.AddChild(Ui.AvisoError(rCajas.Error!.Mensaje));
            return;
        }
        _cajas = rCajas.Valor!.Where(c => c.Activa).ToList();
        // Por defecto, la caja abierta por esta persona; si no, cualquier abierta; si no, la primera.
        var miNombre = Sesion.Instancia.Perfil?.NombreCompleto;
        _cajaId = _cajas.Any(c => c.Id == _cajaId) ? _cajaId
            : (_cajas.FirstOrDefault(c => c.AbiertoPor == miNombre && c.TurnoAbiertoId is not null)
               ?? _cajas.FirstOrDefault(c => c.TurnoAbiertoId is not null) ?? _cajas.FirstOrDefault())?.Id;
        _caja.Clear();
        for (var i = 0; i < _cajas.Count; i++)
        {
            _caja.AddItem(_cajas[i].Nombre + (_cajas[i].TurnoAbiertoId is null ? " (cerrada)" : " (abierta)"), i);
            if (_cajas[i].Id == _cajaId) _caja.Select(i);
        }
        _caja.Visible = _cajas.Count > 1;
        var caja = _cajas.FirstOrDefault(c => c.Id == _cajaId);

        TurnoDto? turno = null;
        IReadOnlyList<PorCobrarDto> porCobrar = [];
        if (caja?.TurnoAbiertoId is { } turnoId)
        {
            var rTurno = await new controlCaja().obtenerTurno(turnoId);
            var rCobrar = Opera ? await new controlCaja().porCobrar(sucursalId) : null;
            if (consulta != _consulta || !IsInsideTree()) return;
            turno = rTurno.Valor;
            porCobrar = rCobrar?.Valor ?? [];
        }
        _turno = turno;
        Dibujar(caja, turno, porCobrar);
    }

    private void Dibujar(CajaDto? caja, TurnoDto? turno, IReadOnlyList<PorCobrarDto> porCobrar)
    {
        Ui.Limpiar(_acciones);
        Ui.Limpiar(_contenido);
        if (caja is null)
        {
            _estado.Text = "Esta sucursal no tiene cajas." + (Supervisa ? " Creá una con «Nueva caja»." : "");
            return;
        }
        if (turno is null)
        {
            _estado.Text = $"{caja.Nombre} está cerrada.";
            if (Opera) _acciones.AddChild(Ui.Boton($"Abrir {caja.Nombre}", () => AbrirCaja(caja)));
            _contenido.AddChild(Ui.Texto("Para cobrar, abrí la caja indicando con cuánto efectivo arranca (el cambio). Al cerrarla vas a contar el efectivo.",
                "Subtitulo", true));
            return;
        }

        _estado.Text = $"{caja.Nombre} abierta por {turno.AbiertoPor} desde las {turno.AbiertoEn.ToLocalTime():HH:mm} · fondo inicial {Ui.Precio(turno.FondoInicial)}"
                       + $" · actualizado {DateTime.Now:HH:mm:ss}";
        if (Opera)
        {
            _acciones.AddChild(Ui.Boton("Ingreso o egreso de efectivo", () => Movimiento(turno), "BotonSecundario"));
            _acciones.AddChild(Ui.Boton("Cerrar caja", () => CerrarCaja(turno), "BotonSecundario"));
        }

        // ---- Por cobrar
        if (Opera)
        {
            var tarjeta = Tarjeta($"Por cobrar ({porCobrar.Count})");
            if (porCobrar.Count == 0) tarjeta.AddChild(Ui.Texto("No hay nada pendiente de cobro.", "TextoSecundario", true));
            foreach (var p in porCobrar)
            {
                var quien = p.Canal == "SALON" && p.MesaNumero is { } mesa ? $"Mesa {mesa}" : p.Nombre ?? TextosPedido.Canal(p.Canal);
                var datos = Ui.Columna(2,
                    Ui.Fila(8, Ui.Texto($"#{p.Numero} · {quien}", "Subtitulo"),
                        Ui.Insignia(TextosPedido.Estado(p.Estado), TextosPedido.Insignia(p.Estado)),
                        Ui.Insignia(TextosPedido.Canal(p.Canal), "InsigniaApagada")),
                    Ui.Texto($"Falta {Ui.Precio(p.Saldo)}" + (p.Pagado > 0 ? $" (pagó {Ui.Precio(p.Pagado)} de {Ui.Precio(p.Total)})" : "")
                             + $" · {TextosPedido.Hace(p.CreadoEn)}", "", true));
                datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var pedido = p;
                var fila = Ui.Fila(10, datos,
                    Ui.Boton("Ver", () => DetallePedido.Abrir(pedido.PedidoId, () => _ = CargarAsync(false)), "BotonSecundario"),
                    Ui.Boton("Cobrar", () => VentanaCobro.Abrir(pedido.PedidoId, _sucursalId!.Value, () => _ = CargarAsync(false))));
                foreach (var b in fila.GetChildren().OfType<Button>()) b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                tarjeta.AddChild(Panel(fila, p.Estado == "CUENTA_PEDIDA" ? "Tarjeta" : "FilaLista"));
            }
        }

        // ---- Resumen del turno
        var resumen = Tarjeta("Este turno");
        var grilla = new GridContainer { Columns = 2 };
        grilla.AddThemeConstantOverride("h_separation", 24);
        grilla.AddThemeConstantOverride("v_separation", 6);
        void Dato(string a, string b, string variacion = "")
        {
            grilla.AddChild(Ui.Texto(a, "EtiquetaCampo"));
            grilla.AddChild(Ui.Texto(b, variacion));
        }
        Dato("Fondo inicial", Ui.Precio(turno.FondoInicial));
        foreach (var t in turno.Totales)
            Dato(TextosPedido.Medio(t.Medio), $"{Ui.Precio(t.Total)} ({t.Cantidad} {(t.Cantidad == 1 ? "cobro" : "cobros")})");
        if (turno.Ingresos > 0) Dato("Ingresos de efectivo", Ui.Precio(turno.Ingresos));
        if (turno.Egresos > 0) Dato("Egresos de efectivo", Ui.Precio(turno.Egresos));
        Dato("Total cobrado", Ui.Precio(turno.TotalCobrado), "Subtitulo");
        if (turno.EfectivoEsperado is { } esperado) Dato("Efectivo que debería haber", Ui.Precio(esperado), "Subtitulo");
        resumen.AddChild(grilla);
        if (turno.EfectivoEsperado is null)
            resumen.AddChild(Ui.Texto("Al cerrar vas a contar el efectivo sin ver cuánto debería haber: así el arqueo es confiable.", "TextoSecundario", true));

        // ---- Cobros
        var cobros = Tarjeta($"Cobros del turno ({turno.Pagos.Count(p => p.Estado == "APROBADO")})");
        if (turno.Pagos.Count == 0) cobros.AddChild(Ui.Texto("Todavía no hay cobros.", "TextoSecundario", true));
        foreach (var p in turno.Pagos.Take(50))
        {
            var anulado = p.Estado == "ANULADO";
            var texto = $"{p.CreadoEn.ToLocalTime():HH:mm} · pedido #{p.PedidoNumero} · {TextosPedido.Medio(p.Medio)} {Ui.Precio(p.Monto)}"
                        + (p.Vuelto > 0 ? $" (recibió {Ui.Precio(p.Recibido ?? 0)}, vuelto {Ui.Precio(p.Vuelto)})" : "")
                        + (p.Referencia is { } r ? $" · op. {r}" : "") + $" · {p.Usuario}";
            var col = Ui.Columna(2, Ui.Texto(texto, "", true));
            if (anulado) col.AddChild(Ui.Texto($"Anulado: {p.MotivoAnulacion}", "TextoError", true));
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var fila = Ui.Fila(10, col);
            if (anulado) fila.Modulate = new Color(1, 1, 1, 0.55f);
            var pago = p;
            fila.AddChild(Ui.Boton("Ticket", () => VentanaTicket.Abrir(pago.PedidoId), "BotonEnlace"));
            if (Supervisa && !anulado)
                fila.AddChild(Ui.Boton("Anular", () => _ = AnularPagoAsync(pago), "BotonEnlace"));
            cobros.AddChild(Panel(fila, "FilaLista"));
        }

        // ---- Movimientos
        if (turno.Movimientos.Count > 0)
        {
            var movs = Tarjeta("Ingresos y egresos de efectivo");
            foreach (var m in turno.Movimientos)
                movs.AddChild(Panel(Ui.Texto($"{m.CreadoEn.ToLocalTime():HH:mm} · {(m.Tipo == "INGRESO" ? "Ingreso" : "Egreso")} {Ui.Precio(m.Monto)} · {m.Motivo} · {m.Usuario}",
                    "", true), "FilaLista"));
        }
    }

    private VBoxContainer Tarjeta(string titulo)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Tarjeta" };
        var col = Ui.Columna(10, Ui.Texto(titulo, "Titulo"));
        panel.AddChild(col);
        _contenido.AddChild(panel);
        return col;
    }

    private static PanelContainer Panel(Control contenido, string variacion)
    {
        var p = new PanelContainer { ThemeTypeVariation = variacion };
        p.AddChild(contenido);
        return p;
    }

    // =================================================================

    private void AbrirCaja(CajaDto caja)
    {
        var (cFondo, fondo, eFondo) = Ui.Campo("Efectivo con el que arranca (cambio)", "0");
        fondo.Text = "0";
        var modal = Modal.Abrir($"Abrir {caja.Nombre}", Ui.Columna(12, cFondo,
            Ui.Texto("Contá el cambio que dejás en la caja. Todo lo que se cobre desde ahora queda en este turno a tu nombre.", "TextoSecundario", true)), 460);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("fondoInicial", fondo, eFondo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Abrir caja", async () =>
        {
            formulario.Limpiar();
            if (!Ui.LeerPrecio(fondo.Text, out var monto)) { formulario.MarcarCampo("fondoInicial", "Escribí un monto (puede ser 0)."); return; }
            var r = await new controlCaja().abrirTurno(new PeticionAbrirTurno(CajaId: caja.Id, FondoInicial: monto));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            VentanaCobro.UltimoTurno = r.Valor!.Id;
            Navegacion.Instancia.MostrarAviso($"{caja.Nombre} abierta con {Ui.Precio(monto)}.", TipoAviso.Exito);
            await CargarAsync(true);
        });
    }

    private void Movimiento(TurnoDto turno)
    {
        var grupo = new ButtonGroup();
        var egreso = new CheckBox { Text = "Sale efectivo (pago a un proveedor, retiro)", ButtonGroup = grupo, ButtonPressed = true };
        var ingreso = new CheckBox { Text = "Entra efectivo (más cambio)", ButtonGroup = grupo };
        var (cMonto, monto, eMonto) = Ui.Campo("Monto");
        var (cMotivo, motivo, eMotivo) = Ui.Campo("Motivo", "Compra de leche");
        motivo.MaxLength = 200;
        var modal = Modal.Abrir("Ingreso o egreso de efectivo", Ui.Columna(12, egreso, ingreso, cMonto, cMotivo,
            Ui.Texto("Para cobrar un pedido usá «Cobrar»; esto es para el efectivo que entra o sale por otros motivos.", "TextoSecundario", true)), 480);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("monto", monto, eMonto).Agregar("motivo", motivo, eMotivo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Registrar", async () =>
        {
            formulario.Limpiar();
            if (!Ui.LeerPrecio(monto.Text, out var valor)) { formulario.MarcarCampo("monto", "Escribí un monto."); return; }
            var r = await new controlCaja().movimiento(turno.Id, new PeticionMovimientoCaja(Tipo: ingreso.ButtonPressed ? "INGRESO" : "EGRESO", Monto: valor, Motivo: motivo.Text.Trim()));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"{(ingreso.ButtonPressed ? "Ingreso" : "Egreso")} de {Ui.Precio(valor)} registrado.", TipoAviso.Exito);
            await CargarAsync(false);
        });
    }

    private void CerrarCaja(TurnoDto turno)
    {
        var (cContado, contado, eContado) = Ui.Campo("Efectivo contado", "Contá billetes y monedas");
        var (cObs, observaciones, eObs) = Ui.Campo("Observaciones (si no coincide, explicá por qué)");
        observaciones.MaxLength = 300;
        var otros = turno.Totales.Where(t => t.Medio != "EFECTIVO").ToList();
        var contenido = Ui.Columna(12,
            Ui.Texto("Contá el efectivo que hay en la caja (incluido el cambio del inicio) y escribí el total.", "", true), cContado, cObs);
        if (otros.Count > 0)
            contenido.AddChild(Ui.Texto("Además se cobró: " + string.Join(", ", otros.Select(t => $"{TextosPedido.Medio(t.Medio)} {Ui.Precio(t.Total)}"))
                                        + ". Conciliálo con los comprobantes de la terminal o del banco.", "TextoSecundario", true));
        if (turno.PedidosPorCobrar > 0)
            contenido.AddChild(Ui.Texto($"Quedan {turno.PedidosPorCobrar} pedidos sin cobrar: los puede cobrar otra caja o el próximo turno.", "TextoError", true));
        var modal = Modal.Abrir($"Cerrar {turno.Caja}", contenido, 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("efectivoContado", contado, eContado).Agregar("observaciones", observaciones, eObs);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Cerrar caja", async () =>
        {
            formulario.Limpiar();
            if (!Ui.LeerPrecio(contado.Text, out var valor)) { formulario.MarcarCampo("efectivoContado", "Escribí cuánto contaste (puede ser 0)."); return; }
            var r = await new controlCaja().cerrarTurno(turno.Id, new PeticionCerrarTurno(EfectivoContado: valor, Observaciones: string.IsNullOrWhiteSpace(observaciones.Text) ? null : observaciones.Text.Trim()));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            MostrarCierre(r.Valor!);
            await CargarAsync(true);
        });
    }

    private static void MostrarCierre(TurnoDto t)
    {
        var contenido = Ui.Columna(8);
        var grilla = new GridContainer { Columns = 2 };
        grilla.AddThemeConstantOverride("h_separation", 24);
        grilla.AddThemeConstantOverride("v_separation", 6);
        void Dato(string a, string b, string variacion = "")
        {
            grilla.AddChild(Ui.Texto(a, "EtiquetaCampo"));
            grilla.AddChild(Ui.Texto(b, variacion));
        }
        Dato("Abrió", $"{t.AbiertoPor} · {Ui.Fecha(t.AbiertoEn)}");
        if (t.CerradoEn is { } cerrado) Dato("Cerró", $"{t.CerradoPor} · {Ui.Fecha(cerrado)}");
        Dato("Fondo inicial", Ui.Precio(t.FondoInicial));
        foreach (var x in t.Totales) Dato(TextosPedido.Medio(x.Medio), $"{Ui.Precio(x.Total)} ({x.Cantidad})");
        if (t.Ingresos > 0) Dato("Ingresos", Ui.Precio(t.Ingresos));
        if (t.Egresos > 0) Dato("Egresos", Ui.Precio(t.Egresos));
        Dato("Total cobrado", Ui.Precio(t.TotalCobrado), "Subtitulo");
        if (t.EfectivoEsperado is { } e) Dato("Efectivo esperado", Ui.Precio(e));
        if (t.EfectivoContado is { } c) Dato("Efectivo contado", Ui.Precio(c));
        if (t.Diferencia is { } d)
            Dato("Diferencia", d == 0 ? "Sin diferencia" : d > 0 ? $"Sobran {Ui.Precio(d)}" : $"Faltan {Ui.Precio(-d)}", d == 0 ? "Subtitulo" : "TextoError");
        contenido.AddChild(grilla);
        if (t.Observaciones is { } o) contenido.AddChild(Ui.Texto($"Observaciones: {o}", "", true));
        var modal = Modal.Abrir(t.Estado == "CERRADO" ? $"{t.Caja} cerrada" : t.Caja, contenido, 520);
        modal.AgregarBoton("Listo", modal.Cerrar);
    }

    private async Task AnularPagoAsync(PagoDto pago)
    {
        var motivo = await Modal.PedirTextoAsync($"Anular cobro de {Ui.Precio(pago.Monto)}",
            $"El pedido #{pago.PedidoNumero} vuelve a tener ese saldo. Si fue en efectivo, devolvé el dinero; si fue con tarjeta o QR, anulalo también en la terminal.",
            "Motivo", "Anular cobro", peligrosa: true, placeholder: "Se cobró dos veces");
        if (motivo is null) return;
        var r = await new controlCaja().anularPago(pago.Id, new PeticionAnularPago(Motivo: motivo));
        if (!IsInsideTree()) return;
        if (!r.Exito) Navegacion.Instancia.MostrarAviso(SelectorProductos.MensajeDe(r.Error!), TipoAviso.Error);
        else Navegacion.Instancia.MostrarAviso("Cobro anulado.", TipoAviso.Exito);
        await CargarAsync(false);
    }

    private void NuevaCaja()
    {
        if (_sucursalId is not { } sucursalId) return;
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Caja 2");
        nombre.MaxLength = 40;
        var modal = Modal.Abrir("Nueva caja", Ui.Columna(12, cNombre,
            Ui.Texto("Cada caja se abre y se cierra por separado (por ejemplo, una en el mostrador y otra en el salón).", "TextoSecundario", true)), 460);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("nombre", nombre, eNombre);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Crear caja", async () =>
        {
            formulario.Limpiar();
            var r = await new controlCaja().crearCaja(new PeticionCaja(SucursalId: sucursalId, Nombre: nombre.Text.Trim()));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            _cajaId = r.Valor!.Id;
            Navegacion.Instancia.MostrarAviso($"\"{r.Valor.Nombre}\" creada.", TipoAviso.Exito);
            await CargarAsync(true);
        });
    }

    private async void Historial()
    {
        if (_sucursalId is not { } sucursalId) return;
        var contenido = Ui.Columna(8);
        var modal = Modal.Abrir("Turnos de caja", contenido, 640);
        modal.AgregarBoton("Cerrar", modal.Cerrar);
        contenido.AddChild(new Cargando());
        var r = await new controlCaja().listarTurnos(sucursalId, null, 50);
        if (!IsInstanceValid(modal)) return;
        Ui.Limpiar(contenido);
        if (!r.Exito) { contenido.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        if (r.Valor!.Elementos.Count == 0) contenido.AddChild(Ui.Texto("Todavía no hubo turnos.", "TextoSecundario"));
        foreach (var t in r.Valor.Elementos)
        {
            var diferencia = t.Diferencia is { } d && d != 0 ? (d > 0 ? $" · sobraron {Ui.Precio(d)}" : $" · faltaron {Ui.Precio(-d)}") : "";
            var datos = Ui.Columna(2,
                Ui.Fila(8, Ui.Texto($"{t.Caja} · {Ui.Fecha(t.AbiertoEn)}", "Subtitulo"),
                    Ui.Insignia(t.Estado == "ABIERTO" ? "Abierta" : "Cerrada", t.Estado == "ABIERTO" ? "InsigniaRosa" : "InsigniaApagada")),
                Ui.Texto($"{t.AbiertoPor} · cobrado {Ui.Precio(t.TotalCobrado)}{diferencia}", t.Diferencia is { } x && x != 0 ? "TextoError" : "TextoSecundario", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var turno = t;
            var ver = Ui.Boton("Ver", async () =>
            {
                var rt = await new controlCaja().obtenerTurno(turno.Id);
                if (rt.Exito) MostrarCierre(rt.Valor!);
                else Navegacion.Instancia.MostrarAviso(rt.Error!.Mensaje, TipoAviso.Error);
            }, "BotonSecundario");
            ver.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            contenido.AddChild(Panel(Ui.Fila(10, datos, ver), "FilaLista"));
        }
    }
}
