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
/// "Mi jornada": el turno de hoy con los botones de entrada, descanso y salida (la hora
/// la pone el servidor), mis próximos turnos, mis últimos registros, mis solicitudes
/// (cambio de horario, día libre, reemplazo y corrección) y mi disponibilidad.
/// </summary>
public partial class SeccionMiJornada : ScrollContainer
{
    private VBoxContainer _columna = null!;
    private MiJornadaDto? _datos;
    private bool _ocupado;
    private Godot.Timer? _reloj;

    public override void _Ready()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        _columna = Ui.Columna(16);
        _columna.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_columna);
        // Se actualiza sola cada minuto (para que el estado y las horas estén al día).
        _reloj = new Godot.Timer { WaitTime = 60, Autostart = true };
        _reloj.Timeout += () => { if (!_ocupado && IsVisibleInTree()) _ = CargarAsync(false); };
        AddChild(_reloj);
        _ = CargarAsync(true);
    }

    private async Task CargarAsync(bool conCargando)
    {
        if (conCargando)
        {
            Ui.Limpiar(_columna);
            _columna.AddChild(new Cargando());
        }
        var r = await new controlMiJornada().obtener();
        if (!IsInsideTree()) return;
        if (!r.Exito)
        {
            Ui.Limpiar(_columna);
            _columna.AddChild(Ui.Texto("Mi jornada", "TituloGrande"));
            _columna.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            return;
        }
        _datos = r.Valor!;
        Pintar();
    }

    private static PanelContainer Tarjeta(params Control[] hijos)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Tarjeta", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        panel.AddChild(Ui.Columna(10, hijos));
        return panel;
    }

    private void Pintar()
    {
        var d = _datos!;
        Ui.Limpiar(_columna);
        _columna.AddChild(Ui.Columna(4, Ui.Texto("Mi jornada", "TituloGrande"),
            Ui.Texto(d.Nombre + (d.Puesto is null ? "" : $" · {d.Puesto}"), "TextoSecundario")));

        // ---------------------------------------------------------- Hoy
        var hoy = d.Hoy;
        var estado = hoy.Estado switch
        {
            "EN_TURNO" => ("Trabajando", "InsigniaRosa"), "EN_DESCANSO" => ("En descanso", "Insignia"),
            "PUEDE_ENTRAR" => ("Turno de ahora", "Insignia"), "PROXIMO" => ("Sin turno ahora", "InsigniaApagada"), _ => ("Libre", "InsigniaApagada"),
        };
        var botones = new HFlowContainer();
        botones.AddThemeConstantOverride("h_separation", 10);
        botones.AddThemeConstantOverride("v_separation", 10);
        if (hoy.PuedeEntrar)
            botones.AddChild(Grande(hoy.EntradaSinTurno ? "Registrar entrada sin turno" : "Registrar entrada", Entrar, hoy.EntradaSinTurno ? "BotonSecundario" : ""));
        if (hoy.PuedeDescanso)
            botones.AddChild(Grande(hoy.Estado == "EN_DESCANSO" ? "Terminar descanso" : "Empezar descanso", () => _ = Fichar("descanso", null), "BotonSecundario"));
        if (hoy.PuedeSalir)
            botones.AddChild(Grande("Registrar salida", Salir));
        var tarjetaHoy = Tarjeta(
            Ui.Fila(10, Ui.Texto("Hoy", "Titulo"), Ui.Insignia(estado.Item1, estado.Item2), Ui.Espaciador(),
                Ui.Texto("Hora del servidor: " + Personal.Hora(hoy.Ahora), "TextoSecundario")),
            Ui.Texto(hoy.Mensaje, "Subtitulo", true));
        if (hoy.Asistencia is { } a && a.DiferenciaEntrada > 0 && hoy.Turno is not null)
            tarjetaHoy.GetChild(0).AddChild(Ui.Texto($"Entrada {Personal.Diferencia(a.DiferenciaEntrada)} respecto del turno.", "TextoSecundario"));
        tarjetaHoy.GetChild(0).AddChild(botones);
        tarjetaHoy.GetChild(0).AddChild(Ui.Texto("Se registra la hora del servidor, no la del celular. Si te equivocás, pedí una corrección más abajo.", "TextoSecundario", true));
        _columna.AddChild(tarjetaHoy);

        // ---------------------------------------------------------- Horas del mes
        _columna.AddChild(Tarjeta(Ui.Texto("Este mes", "Titulo"),
            Ui.Texto($"Trabajaste {Personal.Horas(d.MinutosTrabajadosMes)} de {Personal.Horas(d.MinutosProgramadosMes)} programadas.", "", true)));

        // ---------------------------------------------------------- Mis turnos
        var turnos = Ui.Columna(8, Ui.Fila(10, Ui.Texto("Mis turnos", "Titulo"), Ui.Espaciador(),
            Ui.Boton("Pedir un día libre", PedirDiaLibre, "BotonSecundario")));
        if (d.Turnos.Count == 0) turnos.AddChild(Ui.Texto("No tenés turnos publicados en las próximas semanas.", "TextoSecundario", true));
        foreach (var grupo in d.Turnos.GroupBy(t => t.Fecha).OrderBy(g => g.Key))
        {
            turnos.AddChild(Ui.Texto(char.ToUpperInvariant(Personal.DiaLargo(grupo.Key)[0]) + Personal.DiaLargo(grupo.Key)[1..], "Subtitulo"));
            foreach (var t in grupo.OrderBy(t => t.Inicio))
            {
                var turno = t;
                var info = Ui.Columna(3,
                    Ui.Fila(8, Ui.Texto(Personal.Horario(t.Inicio, t.Fin), "Subtitulo"), Ui.Insignia(t.Puesto, "Insignia"),
                        Ui.Insignia(Personal.NombreEstadoTurno(t.Estado), Personal.VariacionEstadoTurno(t.Estado))),
                    Ui.Texto($"{t.Sucursal} · {Personal.Horas(t.MinutosTrabajo)}" + (t.DescansoMinutos > 0 ? $" (con {t.DescansoMinutos} min de descanso)" : ""), "TextoSecundario", true));
                if (t.Observaciones is { } o) info.AddChild(Ui.Texto(o, "TextoSecundario", true));
                info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var acciones = Ui.Columna(6);
                if (t.Estado is "PROGRAMADO" or "CONFIRMADO" && t.Asistencia is null && t.Fin > DateTime.Now)
                {
                    acciones.AddChild(Ui.Boton("Pedir cambio", () => PedirCambio(turno), "BotonSecundario"));
                    acciones.AddChild(Ui.Boton("Pedir reemplazo", () => PedirReemplazo(turno), "BotonSecundario"));
                }
                turnos.AddChild(Personal.Fila(Ui.Fila(12, info, acciones)));
            }
        }
        _columna.AddChild(Tarjeta(turnos));

        // ---------------------------------------------------------- Últimos registros
        var registros = Ui.Columna(8, Ui.Texto("Mis últimos registros", "Titulo"));
        var conDatos = d.Recientes.Where(f => f.AsistenciaId is not null || f.Situacion is "SIN_REGISTRO" or "AUSENCIA").Take(14).ToList();
        if (conDatos.Count == 0) registros.AddChild(Ui.Texto("Todavía no hay registros.", "TextoSecundario"));
        foreach (var f in conDatos)
        {
            var fila = f;
            var programado = f.InicioProgramado is { } ip ? "Turno " + Personal.Horario(ip, f.FinProgramado!.Value) : "Sin turno";
            var real = f.Entrada is { } e ? $"Entrada {Personal.Hora(e)}" + (f.DiferenciaEntrada is { } de && f.TurnoId is not null ? $" ({Personal.Diferencia(de)})" : "")
                + (f.Salida is { } s ? $" · Salida {Personal.Hora(s)}" + (f.DiferenciaSalida is { } ds ? $" ({Personal.Diferencia(ds)})" : "") : " · sin salida")
                : "Sin entrada registrada";
            var info = Ui.Columna(3,
                Ui.Fila(8, Ui.Texto(Personal.DiaCorto(f.Fecha), "Subtitulo"), Ui.Insignia(Personal.NombreSituacion(f.Situacion), Personal.VariacionSituacion(f.Situacion))),
                Ui.Texto($"{programado} · {real}", "", true));
            if (f.MinutosTrabajados is { } mt) info.AddChild(Ui.Texto($"Trabajado: {Personal.Horas(mt)}" + (f.ExtraMinutos > 0 ? $" · {Personal.Horas(f.ExtraMinutos)} de más ({EstadoExtra(f.ExtraEstado)})" : ""), "TextoSecundario", true));
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var acciones = Ui.Columna(6);
            if (f.AsistenciaId is not null && f.Situacion is not ("EN_CURSO" or "EN_DESCANSO"))
                acciones.AddChild(Ui.Boton("Pedir corrección", () => PedirCorreccion(fila), "BotonSecundario"));
            registros.AddChild(Personal.Fila(Ui.Fila(12, info, acciones)));
        }
        _columna.AddChild(Tarjeta(registros));

        // ---------------------------------------------------------- Solicitudes
        var solicitudes = Ui.Columna(8, Ui.Texto("Mis solicitudes", "Titulo"));
        if (d.Solicitudes.Count == 0) solicitudes.AddChild(Ui.Texto("No hiciste solicitudes.", "TextoSecundario"));
        foreach (var s in d.Solicitudes)
        {
            var solicitud = s;
            var info = Ui.Columna(3, Ui.Fila(8, Ui.Texto(Personal.NombreSolicitud(s.Tipo), "Subtitulo"),
                Ui.Insignia(Personal.NombreEstadoSolicitud(s.Estado), Personal.VariacionSolicitud(s.Estado))));
            var detalle = DetalleSolicitud(s);
            if (detalle.Length > 0) info.AddChild(Ui.Texto(detalle, "", true));
            info.AddChild(Ui.Texto("Motivo: " + s.Motivo, "TextoSecundario", true));
            if (s.Respuesta is { } resp) info.AddChild(Ui.Texto($"Respuesta{(s.ResueltaPor is { } q ? $" de {q}" : "")}: {resp}", "", true));
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var acciones = Ui.Columna(6);
            if (s.Estado == "PENDIENTE")
                acciones.AddChild(Ui.Boton("Cancelar", async () =>
                {
                    if (!await Modal.ConfirmarAsync("Cancelar solicitud", "¿Cancelás esta solicitud?", "Cancelar solicitud")) return;
                    await Enviar(() => new controlMiJornada().cancelar(solicitud.Id), "Cancelaste la solicitud.");
                }, "BotonSecundario"));
            solicitudes.AddChild(Personal.Fila(Ui.Fila(12, info, acciones)));
        }
        _columna.AddChild(Tarjeta(solicitudes));

        // ---------------------------------------------------------- Disponibilidad
        _columna.AddChild(Tarjeta(
            Ui.Fila(10, Ui.Texto("Mi disponibilidad", "Titulo"), Ui.Espaciador(), Ui.Boton("Editar", EditarDisponibilidad, "BotonSecundario")),
            Ui.Texto(Personal.Disponibilidad(d.Disponibilidad), "", true),
            Ui.Texto("Ayuda a quien arma los turnos: te avisa si te programa fuera de estos horarios.", "TextoSecundario", true)));
    }

    private static string EstadoExtra(string? e) => e switch { "APROBADA" => "aprobadas", "RECHAZADA" => "no aprobadas", _ => "a revisar" };

    public static string DetalleSolicitud(SolicitudDto s) => s.Tipo switch
    {
        "CAMBIO_HORARIO" => $"{s.Turno} → {(s.NuevoInicio is { } i ? $"{Personal.DiaCorto(DateOnly.FromDateTime(i))} {Personal.Horario(i, s.NuevoFin!.Value)}" : "")}",
        "DIA_LIBRE" => s.Fecha is { } f ? Personal.DiaLargo(f) + (s.Turno is { } t ? $" (turno {t})" : "") : "",
        "REEMPLAZO" => (s.Turno ?? "") + (s.Reemplazo is { } r ? $" · lo cubre {r}" : " · sin compañero elegido"),
        "CORRECCION_ASISTENCIA" => string.Join(" · ", new[]
        {
            s.NuevoInicio is { } e ? $"Entrada correcta: {Personal.DiaCorto(DateOnly.FromDateTime(e))} {Personal.Hora(e)}" : null,
            s.NuevoFin is { } sl ? $"Salida correcta: {Personal.Hora(sl)}" : null,
        }.Where(x => x is not null)),
        _ => "",
    };

    private static Button Grande(string texto, Action accion, string variacion = "")
    {
        var b = Ui.Boton(texto, accion, variacion);
        b.CustomMinimumSize = new Vector2(220, 56);
        return b;
    }

    // =================================================================
    // Acciones
    // =================================================================

    private async Task Enviar(Func<Task<Resultado<SolicitudDto>>> accion, string exito)
    {
        if (_ocupado) return;
        _ocupado = true;
        var r = await accion();
        _ocupado = false;
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        Navegacion.Instancia.MostrarAviso(exito, TipoAviso.Exito);
        await CargarAsync(false);
    }

    private async Task Fichar(string accion, string? motivo)
    {
        if (_ocupado) return;
        _ocupado = true;
        var control = new controlMiJornada();
        var r = accion switch
        {
            "entrada" => await control.entrada(new PeticionFichaje(motivo)),
            "salida" => await control.salida(),
            _ => await control.descanso(),
        };
        _ocupado = false;
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? r.Error.Mensaje, TipoAviso.Error); return; }
        _datos = r.Valor!;
        Navegacion.Instancia.MostrarAviso(accion switch
        {
            "entrada" => $"Entrada registrada a las {Personal.Hora(_datos.Hoy.Ahora)}.",
            "salida" => $"Salida registrada a las {Personal.Hora(_datos.Hoy.Ahora)}. ¡Buen descanso!",
            _ => _datos.Hoy.Estado == "EN_DESCANSO" ? "Empezó tu descanso." : "Terminó tu descanso.",
        }, TipoAviso.Exito);
        Pintar();
    }

    private async void Entrar()
    {
        if (_datos?.Hoy.EntradaSinTurno == true)
        {
            var motivo = await Modal.PedirTextoAsync("Entrada sin turno",
                "No tenés un turno publicado ahora. Podés registrar la entrada igual: el encargado revisa esas horas.",
                "Motivo", "Registrar entrada", placeholder: "Por ejemplo: me pidieron cubrir a un compañero");
            if (motivo is null) return;
            await Fichar("entrada", motivo);
            return;
        }
        await Fichar("entrada", null);
    }

    private async void Salir()
    {
        if (!await Modal.ConfirmarAsync("Registrar salida", "¿Terminás tu jornada ahora?", "Registrar salida")) return;
        await Fichar("salida", null);
    }

    private async void EditarDisponibilidad()
    {
        var franjas = await Personal.EditarDisponibilidadAsync("Mi disponibilidad", _datos?.Disponibilidad ?? []);
        if (franjas is null) return;
        var r = await new controlMiJornada().disponibilidad(new PeticionFranjas(Franjas: franjas));
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? r.Error.Mensaje, TipoAviso.Error); return; }
        Navegacion.Instancia.MostrarAviso("Guardamos tu disponibilidad.", TipoAviso.Exito);
        await CargarAsync(false);
    }

    /// <summary>Ventana con campos y motivo; "enviar" arma el cuerpo o devuelve null si algo está mal (y ya marcó el error).</summary>
    private void Solicitar(string titulo, Control campos, Func<Formulario, LineEdit, PeticionSolicitud?> armar, string exito)
    {
        var (cMotivo, motivo, eMotivo) = Personal.Campo("Motivo", "Contale al encargado por qué");
        motivo.MaxLength = 250;
        var modal = Modal.Abrir(titulo, Ui.Columna(12, campos, cMotivo), 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("motivo", motivo, eMotivo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Enviar solicitud", async () =>
        {
            formulario.Limpiar();
            if (string.IsNullOrWhiteSpace(motivo.Text)) { formulario.MarcarCampo("motivo", "Contá el motivo."); return; }
            var cuerpo = armar(formulario, motivo);
            if (cuerpo is null) return;
            var r = await new controlMiJornada().solicitar(cuerpo);
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(exito, TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync(false);
        });
    }

    private void PedirDiaLibre()
    {
        var (cFecha, fecha, eFecha) = Personal.Campo("Día", "dd/mm/aaaa", Personal.Fecha(Personal.Hoy.AddDays(1)));
        Solicitar("Pedir un día libre", Ui.Columna(8,
                Ui.Texto("Si ese día tenés un turno, queda pendiente hasta que el encargado responda.", "TextoSecundario", true), cFecha, eFecha),
            (f, motivo) =>
            {
                if (!Personal.LeerFecha(fecha.Text, out var dia)) { eFecha.Text = "Escribí la fecha como dd/mm/aaaa."; eFecha.Visible = true; return null; }
                return new PeticionSolicitud(Tipo: "DIA_LIBRE", TurnoId: null, AsistenciaId: null, Fecha: dia, NuevoInicio: null, NuevoFin: null, ReemplazoEmpleadoId: null, Motivo: motivo.Text.Trim());
            }, "Pediste el día libre. Te avisamos acá cuando lo resuelvan.");
    }

    private void PedirCambio(TurnoTrabajoDto t)
    {
        var (cFecha, fecha, eFecha) = Personal.Campo("Día", "dd/mm/aaaa", Personal.Fecha(t.Fecha));
        var (cDesde, desde, eDesde) = Personal.Campo("Desde", "08:00", Personal.Hora(t.Inicio));
        var (cHasta, hasta, eHasta) = Personal.Campo("Hasta", "14:00", Personal.Hora(t.Fin));
        Solicitar("Pedir cambio de horario", Ui.Columna(8,
                Ui.Texto($"Turno actual: {Personal.DiaLargo(t.Fecha)} {Personal.Horario(t.Inicio, t.Fin)} ({t.Puesto}).", "", true),
                Personal.Linea(cFecha, cDesde, cHasta), eFecha, eDesde, eHasta),
            (f, motivo) =>
            {
                var ok = true;
                if (!Personal.LeerFecha(fecha.Text, out var dia)) { eFecha.Text = "Fecha dd/mm/aaaa."; eFecha.Visible = true; ok = false; }
                if (!Personal.LeerHora(desde.Text, out var d)) { eDesde.Text = "Hora de inicio (08:00)."; eDesde.Visible = true; ok = false; }
                if (!Personal.LeerHora(hasta.Text, out var h)) { eHasta.Text = "Hora de fin (14:00)."; eHasta.Visible = true; ok = false; }
                if (!ok) return null;
                var inicio = dia.ToDateTime(Personal.AHora(d));
                var fin = h == "24:00" ? dia.AddDays(1).ToDateTime(TimeOnly.MinValue) : dia.ToDateTime(Personal.AHora(h));
                if (fin <= inicio) fin = fin.AddDays(1);
                return new PeticionSolicitud(Tipo: "CAMBIO_HORARIO", TurnoId: t.Id, AsistenciaId: null, Fecha: null, NuevoInicio: inicio, NuevoFin: fin, ReemplazoEmpleadoId: null, Motivo: motivo.Text.Trim());
            }, "Pediste el cambio de horario.");
    }

    private void PedirReemplazo(TurnoTrabajoDto t)
    {
        var companeros = _datos?.Companeros ?? [];
        var selector = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        selector.AddItem("Que lo decida el encargado", 0);
        for (var i = 0; i < companeros.Count; i++) selector.AddItem(companeros[i].Nombre + (companeros[i].Puesto is { } p ? $" ({p})" : ""), i + 1);
        Solicitar("Pedir reemplazo", Ui.Columna(8,
                Ui.Texto($"Turno: {Personal.DiaLargo(t.Fecha)} {Personal.Horario(t.Inicio, t.Fin)} ({t.Puesto}).", "", true),
                Ui.Texto("¿Quién te cubre? (si ya lo hablaste con alguien)", "EtiquetaCampo"), selector),
            (f, motivo) =>
            {
                long? reemplazo = selector.Selected > 0 ? companeros[selector.Selected - 1].EmpleadoId : null;
                return new PeticionSolicitud(Tipo: "REEMPLAZO", TurnoId: t.Id, AsistenciaId: null, Fecha: null, NuevoInicio: null, NuevoFin: null, ReemplazoEmpleadoId: reemplazo, Motivo: motivo.Text.Trim());
            }, "Pediste el reemplazo.");
    }

    private void PedirCorreccion(FilaAsistenciaDto fila)
    {
        var (cEntrada, entrada, eEntrada) = Personal.Campo("Entrada correcta", "Dejala vacía si está bien", fila.Entrada is { } e ? Personal.Hora(e) : "");
        var (cSalida, salida, eSalida) = Personal.Campo("Salida correcta", "Dejala vacía si está bien", fila.Salida is { } s ? Personal.Hora(s) : "");
        var entradaOriginal = entrada.Text;
        var salidaOriginal = salida.Text;
        var diaEntrada = fila.Entrada is { } en ? DateOnly.FromDateTime(en) : fila.Fecha;
        Solicitar("Pedir corrección", Ui.Columna(8,
                Ui.Texto($"{Personal.DiaLargo(fila.Fecha)}. Registrado: entrada {(fila.Entrada is { } x ? Personal.Hora(x) : "—")}, salida {(fila.Salida is { } y ? Personal.Hora(y) : "—")}.", "", true),
                Personal.Linea(cEntrada, cSalida), eEntrada, eSalida,
                Ui.Texto("Cambiá solo lo que está mal. El encargado ve el valor original y el nuevo.", "TextoSecundario", true)),
            (f, motivo) =>
            {
                DateTime? nuevaEntrada = null, nuevaSalida = null;
                if (entrada.Text.Trim() != entradaOriginal && entrada.Text.Trim().Length > 0)
                {
                    if (!Personal.LeerHora(entrada.Text, out var h)) { eEntrada.Text = "Hora (08:00)."; eEntrada.Visible = true; return null; }
                    nuevaEntrada = diaEntrada.ToDateTime(Personal.AHora(h));
                }
                if (salida.Text.Trim() != salidaOriginal && salida.Text.Trim().Length > 0)
                {
                    if (!Personal.LeerHora(salida.Text, out var h)) { eSalida.Text = "Hora (14:00)."; eSalida.Visible = true; return null; }
                    var dia = fila.Salida is { } sl ? DateOnly.FromDateTime(sl) : diaEntrada;
                    var momento = dia.ToDateTime(Personal.AHora(h));
                    if (fila.Entrada is { } ent && momento <= ent) momento = momento.AddDays(1);
                    nuevaSalida = momento;
                }
                if (nuevaEntrada is null && nuevaSalida is null) { f.MostrarGeneral("Cambiá la entrada o la salida."); return null; }
                return new PeticionSolicitud(Tipo: "CORRECCION_ASISTENCIA", TurnoId: null, AsistenciaId: fila.AsistenciaId, Fecha: null, NuevoInicio: nuevaEntrada, NuevoFin: nuevaSalida, ReemplazoEmpleadoId: null, Motivo: motivo.Text.Trim());
            }, "Pediste la corrección.");
    }
}
