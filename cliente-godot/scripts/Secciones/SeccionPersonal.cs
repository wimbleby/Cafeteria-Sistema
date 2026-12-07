using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Personal: planificación semanal de turnos (borrador → publicado → confirmado),
/// asistencia (planificado contra real, correcciones, horas de más e incidencias),
/// solicitudes del personal, horas trabajadas con su costo, y el equipo
/// (puestos, datos laborales, disponibilidad y cobertura mínima).
/// Las reglas y los permisos los controla el servidor; acá se muestran sus avisos.
/// </summary>
public partial class SeccionPersonal : VBoxContainer
{
    private enum Vista { Semana, Asistencia, Solicitudes, Horas, Equipo }

    private OptionButton _sucursal = null!;
    private HFlowContainer _pestanas = null!;
    private VBoxContainer _contenido = null!;
    private List<(long Id, string Nombre)> _sucursales = [];
    private long? _sucursalId;
    private Vista _vista;

    private DateOnly _lunes = Personal.Lunes(Personal.Hoy);
    private DateOnly _desde = Personal.Hoy, _hasta = Personal.Hoy;
    private DateOnly _horasDesde = new(Personal.Hoy.Year, Personal.Hoy.Month, 1), _horasHasta = Personal.Hoy;
    private bool _verCancelados;
    private bool _soloPendientes = true;
    private SemanaDto? _semana;
    private EquipoDto? _equipo;

    private static bool Planifica => Sesion.Instancia.Tiene("turnos.gestionar");
    private static bool Revisa => Sesion.Instancia.Tiene("asistencia.revisar");

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 14);
        _sucursal = new OptionButton { CustomMinimumSize = new Vector2(220, 46) };
        var encabezado = new HFlowContainer();
        encabezado.AddThemeConstantOverride("h_separation", 12);
        var titulo = Ui.Texto("Personal", "TituloGrande");
        titulo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        encabezado.AddChild(titulo);
        encabezado.AddChild(_sucursal);
        AddChild(encabezado);

        _pestanas = new HFlowContainer();
        _pestanas.AddThemeConstantOverride("h_separation", 8);
        _pestanas.AddThemeConstantOverride("v_separation", 8);
        AddChild(_pestanas);
        var grupo = new ButtonGroup();
        var vistas = new List<(Vista, string)>();
        if (Planifica) vistas.Add((Vista.Semana, "Semana"));
        if (Revisa) vistas.AddRange([(Vista.Asistencia, "Asistencia"), (Vista.Solicitudes, "Solicitudes"), (Vista.Horas, "Horas")]);
        vistas.Add((Vista.Equipo, "Equipo"));
        _vista = vistas[0].Item1;
        foreach (var (v, texto) in vistas)
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = v == _vista };
            var vista = v;
            b.Pressed += () => { _vista = vista; _ = CargarAsync(); };
            _pestanas.AddChild(b);
        }

        var desplazable = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        _contenido = Ui.Columna(12);
        _contenido.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        desplazable.AddChild(_contenido);
        AddChild(desplazable);

        _sucursal.ItemSelected += i =>
        {
            _sucursalId = _sucursales[(int)i].Id;
            SucursalesDeTrabajo.Ultima = _sucursalId;
            _equipo = null;
            _ = CargarAsync();
        };
        _ = IniciarAsync();
    }

    private async Task IniciarAsync()
    {
        _sucursales = await SucursalesDeTrabajo.CargarAsync();
        if (!IsInsideTree()) return;
        _sucursalId = SucursalesDeTrabajo.Llenar(_sucursal, _sucursales);
        await CargarAsync();
    }

    private void MostrarCargando()
    {
        Ui.Limpiar(_contenido);
        _contenido.AddChild(new Cargando());
    }

    private void MostrarError(string mensaje)
    {
        Ui.Limpiar(_contenido);
        _contenido.AddChild(Ui.AvisoError(mensaje));
    }

    private async Task CargarAsync()
    {
        if (_sucursalId is null) { MostrarError("No tenés sucursales asignadas."); return; }
        MostrarCargando();
        switch (_vista)
        {
            case Vista.Semana: await CargarSemanaAsync(); break;
            case Vista.Asistencia: await CargarAsistenciaAsync(); break;
            case Vista.Solicitudes: await CargarSolicitudesAsync(); break;
            case Vista.Horas: await CargarHorasAsync(); break;
            default: await CargarEquipoAsync(); break;
        }
    }

    private static HFlowContainer Barra(params Control[] hijos)
    {
        var f = new HFlowContainer();
        f.AddThemeConstantOverride("h_separation", 10);
        f.AddThemeConstantOverride("v_separation", 8);
        foreach (var h in hijos) f.AddChild(h);
        return f;
    }

    private static PanelContainer Tarjeta(params Control[] hijos)
    {
        var p = new PanelContainer { ThemeTypeVariation = "Tarjeta", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        p.AddChild(Ui.Columna(8, hijos));
        return p;
    }

    private static string PrimerError(ErrorControl e) => e.Campos.Values.SelectMany(x => x).FirstOrDefault() ?? e.Mensaje;

    private async Task<bool> Ejecutar<T>(Task<Resultado<T>> llamada, string exito)
    {
        var r = await llamada;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(PrimerError(r.Error!), TipoAviso.Error); return false; }
        Navegacion.Instancia.MostrarAviso(exito, TipoAviso.Exito);
        if (IsInsideTree()) await CargarAsync();
        return true;
    }

    private async Task<EquipoDto?> EquipoAsync()
    {
        if (_equipo is not null) return _equipo;
        var r = await new controlTurnos().equipo(_sucursalId);
        return _equipo = r.Valor;
    }

    // =================================================================
    // Semana
    // =================================================================

    private async Task CargarSemanaAsync()
    {
        var r = await new controlTurnos().semana(_sucursalId, _lunes);
        if (!IsInsideTree() || _vista != Vista.Semana) return;
        if (!r.Exito) { MostrarError(r.Error!.Mensaje); return; }
        _semana = r.Valor!;
        PintarSemana();
    }

    private void PintarSemana()
    {
        var s = _semana!;
        Ui.Limpiar(_contenido);
        var titulo = Ui.Texto(Personal.Semana(s.Desde), "Titulo");
        _contenido.AddChild(Barra(
            Ui.Boton("◀", () => { _lunes = _lunes.AddDays(-7); _ = CargarAsync(); }, "BotonSecundario"),
            titulo,
            Ui.Boton("▶", () => { _lunes = _lunes.AddDays(7); _ = CargarAsync(); }, "BotonSecundario"),
            Ui.Boton("Esta semana", () => { _lunes = Personal.Lunes(Personal.Hoy); _ = CargarAsync(); }, "BotonSecundario")));

        var acciones = Barra(Ui.Boton("Nuevo turno", () => EditarTurno(null, null, null)));
        if (s.Borradores > 0)
            acciones.AddChild(Ui.Boton($"Publicar ({s.Borradores})", async () =>
            {
                if (!await Modal.ConfirmarAsync("Publicar la semana", $"Los {s.Borradores} turnos en borrador pasan a verse en \"Mi jornada\" de cada empleado.", "Publicar")) return;
                await SemanaAccionAsync("publicar", "publicados");
            }));
        if (s.SinConfirmar > 0)
            acciones.AddChild(Ui.Boton($"Confirmar ({s.SinConfirmar})", async () =>
            {
                if (!await Modal.ConfirmarAsync("Confirmar la semana", $"Marcás como revisados y confirmados los {s.SinConfirmar} turnos publicados.", "Confirmar")) return;
                await SemanaAccionAsync("confirmar", "confirmados");
            }, "BotonSecundario"));
        acciones.AddChild(Ui.Boton("Copiar a la semana siguiente", async () =>
        {
            if (!await Modal.ConfirmarAsync("Copiar la semana", $"Se copian los turnos de esta semana a la {Personal.Semana(s.Desde.AddDays(7)).ToLowerInvariant()}, como borrador. Los que chocarían con turnos ya cargados se saltean.", "Copiar")) return;
            var r = await new controlTurnos().duplicar(new PeticionDuplicarSemana(SucursalId: _sucursalId ?? 0, Desde: s.Desde, Hacia: s.Desde.AddDays(7)));
            if (!r.Exito) { Navegacion.Instancia.MostrarAviso(PrimerError(r.Error!), TipoAviso.Error); return; }
            MostrarResultado("Semana copiada", $"Se copiaron {r.Valor!.Afectados} turnos como borrador.", r.Valor);
            _lunes = s.Desde.AddDays(7);
            if (IsInsideTree()) await CargarAsync();
        }, "BotonSecundario"));
        var cancelados = new CheckBox { Text = "Ver cancelados", ButtonPressed = _verCancelados };
        cancelados.Toggled += v => { _verCancelados = v; PintarSemana(); };
        acciones.AddChild(cancelados);
        _contenido.AddChild(acciones);

        // Avisos de la semana.
        var avisos = new List<string>();
        if (s.SolicitudesPendientes > 0) avisos.Add($"Hay {s.SolicitudesPendientes} solicitudes del personal sin resolver (pestaña Solicitudes).");
        if (s.Borradores > 0) avisos.Add($"{s.Borradores} turnos en borrador: los empleados no los ven hasta que publiques.");
        if (s.CostoEstimado is { } costo) avisos.Add($"Costo estimado de la semana: {Ui.Precio(costo)} (según el costo por hora cargado).");
        foreach (var a in avisos) _contenido.AddChild(Ui.Texto(a, "TextoSecundario", true));
        if (s.Huecos.Count > 0)
        {
            var huecos = Ui.Columna(4, Ui.Texto("Puestos sin cubrir", "Subtitulo"));
            foreach (var h in s.Huecos.OrderBy(h => h.Fecha).ThenBy(h => h.Desde).Take(14))
                huecos.AddChild(Ui.Texto($"• {Personal.DiaCorto(h.Fecha)} {h.Desde}–{h.Hasta}: falta{(h.Faltan > 1 ? "n" : "")} {h.Faltan} de {h.Puesto}", "TextoError", true));
            if (s.Huecos.Count > 14) huecos.AddChild(Ui.Texto($"… y {s.Huecos.Count - 14} franjas más.", "TextoSecundario"));
            _contenido.AddChild(Tarjeta(huecos));
        }

        // Calendario: una fila por empleado, una columna por día.
        var grilla = new GridContainer { Columns = 8 };
        grilla.AddThemeConstantOverride("h_separation", 6);
        grilla.AddThemeConstantOverride("v_separation", 6);
        grilla.AddChild(Encabezado("Equipo", 170));
        for (var d = 0; d < 7; d++)
        {
            var fecha = s.Desde.AddDays(d);
            grilla.AddChild(Encabezado(Personal.DiaCorto(fecha) + (fecha == Personal.Hoy ? " (hoy)" : ""), 150));
        }
        var turnos = s.Turnos.Where(t => _verCancelados || t.Estado != "CANCELADO").ToList();
        foreach (var e in s.Empleados)
        {
            var empleado = e;
            var horas = e.HorasSemanales is { } hs ? $"{Personal.Horas(e.MinutosPlanificados)} de {hs:0.#} h" : Personal.Horas(e.MinutosPlanificados);
            var nombre = Ui.Columna(2, Ui.Texto(e.Nombre, "Subtitulo", true), Ui.Texto((e.Puesto ?? "Sin puesto") + " · " + horas, "TextoSecundario", true));
            if (e.EstadoLaboral != "ACTIVO") nombre.AddChild(Ui.Insignia(e.EstadoLaboral == "LICENCIA" ? "De licencia" : "Baja", "InsigniaError"));
            nombre.CustomMinimumSize = new Vector2(170, 0);
            grilla.AddChild(nombre);
            for (var d = 0; d < 7; d++)
            {
                var fecha = s.Desde.AddDays(d);
                var celda = Ui.Columna(4);
                celda.CustomMinimumSize = new Vector2(150, 0);
                foreach (var t in turnos.Where(t => t.EmpleadoId == e.EmpleadoId && t.Fecha == fecha).OrderBy(t => t.Inicio))
                    celda.AddChild(Chip(t));
                if (fecha >= Personal.Hoy.AddDays(-1) && e.EstadoLaboral != "BAJA")
                {
                    var mas = Ui.Boton("+", () => EditarTurno(null, empleado.EmpleadoId, fecha), "BotonEnlace");
                    mas.TooltipText = $"Nuevo turno para {e.Nombre} el {Personal.DiaLargo(fecha)}";
                    celda.AddChild(mas);
                }
                grilla.AddChild(celda);
            }
        }
        // Turnos de personas que ya no están en la sucursal.
        var sinEquipo = turnos.Where(t => s.Empleados.All(e => e.EmpleadoId != t.EmpleadoId)).ToList();
        var horizontal = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        horizontal.AddChild(grilla);
        horizontal.CustomMinimumSize = new Vector2(0, 0);
        grilla.Resized += () => horizontal.CustomMinimumSize = new Vector2(0, grilla.Size.Y + 16);
        _contenido.AddChild(horizontal);
        if (s.Empleados.Count == 0) _contenido.AddChild(Ui.Texto("No hay empleados asignados a esta sucursal.", "TextoSecundario", true));
        foreach (var t in sinEquipo) _contenido.AddChild(Chip(t));
        _contenido.AddChild(Ui.Texto("Tocá un turno para editarlo, cancelarlo o ver su historial. ⚠ = tiene advertencias (descansos, horas, disponibilidad).", "TextoSecundario", true));
    }

    private static Control Encabezado(string texto, float ancho)
    {
        var l = Ui.Texto(texto, "Subtitulo");
        l.CustomMinimumSize = new Vector2(ancho, 0);
        return l;
    }

    private Control Chip(TurnoTrabajoDto t)
    {
        var turno = t;
        var color = new Color(t.PuestoColor);
        var estilo = new StyleBoxFlat
        {
            BgColor = new Color(color, Apariencia.Oscuro ? 0.32f : 0.2f),
            BorderColor = color, BorderWidthLeft = 4,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 8, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4,
        };
        var boton = new Button { Flat = true, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(140, 0), MouseDefaultCursorShape = CursorShape.PointingHand };
        foreach (var est in new[] { "normal", "hover", "pressed", "focus" }) boton.AddThemeStyleboxOverride(est, estilo);
        var advertencia = t.Advertencias.Count > 0 ? " ⚠" : "";
        boton.Text = $"{Personal.Horario(t.Inicio, t.Fin)}{advertencia}\n{t.Puesto} · {Personal.NombreEstadoTurno(t.Estado)}";
        boton.AddThemeColorOverride("font_color", Apariencia.Tinta);
        boton.AddThemeColorOverride("font_hover_color", Apariencia.Tinta);
        boton.AddThemeColorOverride("font_pressed_color", Apariencia.Tinta);
        boton.AddThemeFontSizeOverride("font_size", 14);
        if (t.Estado == "CANCELADO") boton.Modulate = new Color(1, 1, 1, 0.5f);
        else if (t.Estado == "BORRADOR") boton.Modulate = new Color(1, 1, 1, 0.8f);
        boton.TooltipText = string.Join("\n", t.Advertencias);
        boton.Pressed += () => EditarTurno(turno, null, null);
        return boton;
    }

    private async Task SemanaAccionAsync(string accion, string participio)
    {
        var peticion = new PeticionSemana(_sucursalId ?? 0, _lunes);
        var r = accion == "publicar" ? await new controlTurnos().publicar(peticion) : await new controlTurnos().confirmar(peticion);
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(PrimerError(r.Error!), TipoAviso.Error); return; }
        if (r.Valor!.Omitidos > 0) MostrarResultado("Semana", $"{r.Valor.Afectados} turnos {participio}.", r.Valor);
        else Navegacion.Instancia.MostrarAviso($"{r.Valor.Afectados} turnos {participio}.", TipoAviso.Exito);
        if (IsInsideTree()) await CargarAsync();
    }

    private static void MostrarResultado(string titulo, string resumen, ResultadoSemanaDto r)
    {
        var col = Ui.Columna(6, Ui.Texto(resumen, "", true));
        if (r.Omitidos > 0)
        {
            col.AddChild(Ui.Texto($"Se saltearon {r.Omitidos}:", "Subtitulo"));
            foreach (var d in r.Detalle) col.AddChild(Ui.Texto("• " + d, "TextoSecundario", true));
        }
        var m = Modal.Abrir(titulo, col, 520);
        m.AgregarBoton("Entendido", m.Cerrar);
    }

    private void EditarTurno(TurnoTrabajoDto? t, long? empleadoId, DateOnly? fecha)
    {
        var s = _semana!;
        var empleados = s.Empleados.Where(e => e.EstadoLaboral != "BAJA" || e.EmpleadoId == t?.EmpleadoId).ToList();
        if (empleados.Count == 0) { Navegacion.Instancia.MostrarAviso("No hay empleados en esta sucursal.", TipoAviso.Error); return; }
        var selEmpleado = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        var elegido = t?.EmpleadoId ?? empleadoId ?? empleados[0].EmpleadoId;
        for (var i = 0; i < empleados.Count; i++)
        {
            selEmpleado.AddItem(empleados[i].Nombre + (empleados[i].Puesto is { } p ? $" ({p})" : ""), i);
            if (empleados[i].EmpleadoId == elegido) selEmpleado.Select(i);
        }
        var selPuesto = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        void ElegirPuesto(long? puestoId)
        {
            for (var i = 0; i < s.Puestos.Count; i++) if (s.Puestos[i].Id == puestoId) selPuesto.Select(i);
        }
        for (var i = 0; i < s.Puestos.Count; i++) selPuesto.AddItem(s.Puestos[i].Nombre, i);
        ElegirPuesto(t?.PuestoId ?? empleados.First(e => e.EmpleadoId == elegido).PuestoId ?? s.Puestos.FirstOrDefault()?.Id);
        selEmpleado.ItemSelected += i => { if (t is null) ElegirPuesto(empleados[(int)i].PuestoId); };

        var (cFecha, cFechaCampo, eFecha) = Personal.Campo("Día", "dd/mm/aaaa", Personal.Fecha(t?.Fecha ?? fecha ?? Personal.Hoy));
        var (cDesde, desde, eDesde) = Personal.Campo("Desde", "08:00", t is null ? "08:00" : Personal.Hora(t.Inicio));
        var (cHasta, hasta, eHasta) = Personal.Campo("Hasta", "14:00", t is null ? "14:00" : Personal.Hora(t.Fin));
        var (cDescanso, descanso, eDescanso) = Personal.Campo("Descanso (min)", "0", (t?.DescansoMinutos ?? 0).ToString(CultureInfo.InvariantCulture));
        var (cObs, obs, eObs) = Personal.Campo("Observaciones (opcional)", "Cierre de caja, apertura…", t?.Observaciones);
        var extra = new CheckBox { Text = "Turno extraordinario (fuera de lo habitual)", ButtonPressed = t?.Extraordinario ?? false };
        var publicado = t is not null && t.Estado != "BORRADOR";
        var (cMotivo, motivo, eMotivo) = Personal.Campo("Motivo del cambio", "El turno ya está publicado");
        cMotivo.Visible = publicado;

        var col = Ui.Columna(10,
            Ui.Texto("Empleado", "EtiquetaCampo"), selEmpleado, Ui.Texto("Puesto", "EtiquetaCampo"), selPuesto,
            Personal.Linea(cFecha, cDesde, cHasta, cDescanso), eFecha, eDesde, eHasta, eDescanso,
            Ui.Texto("Si la hora de fin es menor que la de inicio, el turno termina al día siguiente.", "TextoSecundario", true),
            cObs, extra, cMotivo);
        if (t is not null)
        {
            col.AddChild(Ui.Fila(8, Ui.Texto("Estado:", "TextoSecundario"), Ui.Insignia(Personal.NombreEstadoTurno(t.Estado), Personal.VariacionEstadoTurno(t.Estado))));
            if (t.Asistencia is { } a)
                col.AddChild(Ui.Texto($"Asistencia: entrada {Personal.Hora(a.Entrada)} ({Personal.Diferencia(a.DiferenciaEntrada)})" +
                                      (a.Salida is { } sl ? $", salida {Personal.Hora(sl)}" : ", sin salida") + ".", "", true));
            foreach (var adv in t.Advertencias) col.AddChild(Ui.Texto("⚠ " + adv, "TextoError", true));
        }
        var editable = t is null || (t.Estado is "BORRADOR" or "PROGRAMADO" or "CONFIRMADO" && t.Asistencia is null);
        if (t is not null && !editable)
            col.AddChild(Ui.Texto(t.Estado == "PENDIENTE" ? "Tiene una solicitud pendiente: resolvela en la pestaña Solicitudes." : "Este turno ya no se puede modificar.", "TextoSecundario", true));

        var modal = Modal.Abrir(t is null ? "Nuevo turno" : "Turno", col, 620);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("fecha", cFechaCampo, eFecha).Agregar("desde", desde, eDesde).Agregar("hasta", hasta, eHasta)
            .Agregar("descansoMinutos", descanso, eDescanso).Agregar("observaciones", obs, eObs).Agregar("motivo", motivo, eMotivo)
            .Agregar("empleadoId", selEmpleado, Personal.Error()).Agregar("puestoId", selPuesto, Personal.Error());
        if (t is not null)
        {
            modal.AgregarBoton("Historial", () => _ = Personal.MostrarHistorialAsync(() => new controlTurnos().historialTurno(t.Id), "Historial del turno"), "BotonSecundario");
            if (editable)
                modal.AgregarBoton("Cancelar turno", async () =>
                {
                    string? razon = null;
                    if (t.Estado != "BORRADOR")
                    {
                        razon = await Modal.PedirTextoAsync("Cancelar turno", "El empleado ya lo ve publicado. Contá el motivo.", "Motivo", "Cancelar turno", peligrosa: true);
                        if (razon is null) return;
                    }
                    else if (!await Modal.ConfirmarAsync("Cancelar turno", "¿Cancelás este borrador?", "Cancelar turno", peligrosa: true)) return;
                    if (await Ejecutar(new controlTurnos().cancelarTurno(t.Id, new PeticionMotivo(Motivo: razon)), "Turno cancelado."))
                        if (IsInstanceValid(modal)) modal.Cerrar();
                }, "BotonPeligro");
        }
        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        if (!editable) return;
        modal.AgregarBoton(t is null ? "Crear (borrador)" : "Guardar", async () =>
        {
            formulario.Limpiar();
            if (!Personal.LeerFecha(cFechaCampo.Text, out var dia)) { formulario.MarcarCampo("fecha", "Escribí la fecha como dd/mm/aaaa."); return; }
            if (!int.TryParse(descanso.Text.Trim(), out var minutos)) { formulario.MarcarCampo("descansoMinutos", "Minutos (0 si no tiene)."); return; }
            var cuerpo = new PeticionTurno(EmpleadoId: empleados[selEmpleado.Selected].EmpleadoId, SucursalId: _sucursalId ?? 0, PuestoId: selPuesto.Selected >= 0 ? s.Puestos[selPuesto.Selected].Id : (long?)null, Fecha: dia, Desde: desde.Text.Trim(), Hasta: hasta.Text.Trim(), DescansoMinutos: minutos, Observaciones: string.IsNullOrWhiteSpace(obs.Text) ? null : obs.Text.Trim(), Extraordinario: extra.ButtonPressed, Motivo: string.IsNullOrWhiteSpace(motivo.Text) ? null : motivo.Text.Trim());
            var r = t is null
                ? await new controlTurnos().crearTurno(cuerpo)
                : await new controlTurnos().modificarTurno(t.Id, cuerpo);
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            var guardado = r.Valor!;
            if (guardado.Advertencias.Count > 0)
            {
                var m = Modal.Abrir("Turno guardado con advertencias",
                    Ui.Columna(6, guardado.Advertencias.Select(a => (Control)Ui.Texto("⚠ " + a, "", true)).ToArray()), 520);
                m.AgregarBoton("Entendido", m.Cerrar);
            }
            else Navegacion.Instancia.MostrarAviso(t is null ? "Turno creado como borrador." : "Turno guardado.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    // =================================================================
    // Asistencia
    // =================================================================

    private Control SelectorPeriodo(DateOnly desde, DateOnly hasta, Action<DateOnly, DateOnly> cambiar, params (string Texto, DateOnly Desde, DateOnly Hasta)[] atajos)
    {
        var (cD, d, _) = Personal.Campo("Desde", "dd/mm/aaaa", Personal.Fecha(desde));
        var (cH, h, _) = Personal.Campo("Hasta", "dd/mm/aaaa", Personal.Fecha(hasta));
        cD.CustomMinimumSize = cH.CustomMinimumSize = new Vector2(150, 0);
        var barra = Barra(cD, cH, Ui.Boton("Ver", () =>
        {
            if (!Personal.LeerFecha(d.Text, out var x) || !Personal.LeerFecha(h.Text, out var y))
            {
                Navegacion.Instancia.MostrarAviso("Escribí las fechas como dd/mm/aaaa.", TipoAviso.Error);
                return;
            }
            cambiar(x, y);
        }));
        foreach (var (texto, a, b) in atajos) barra.AddChild(Ui.Boton(texto, () => cambiar(a, b), "BotonSecundario"));
        return barra;
    }

    private async Task CargarAsistenciaAsync()
    {
        var r = await new controlAsistencia().periodo(_sucursalId, _desde, _hasta);
        if (!IsInsideTree() || _vista != Vista.Asistencia) return;
        if (!r.Exito) { MostrarError(r.Error!.Mensaje); return; }
        var p = r.Valor!;
        Ui.Limpiar(_contenido);
        var hoy = Personal.Hoy;
        _contenido.AddChild(SelectorPeriodo(_desde, _hasta, (a, b) => { _desde = a; _hasta = b; _ = CargarAsync(); },
            ("Hoy", hoy, hoy), ("Ayer", hoy.AddDays(-1), hoy.AddDays(-1)), ("Esta semana", Personal.Lunes(hoy), hoy)));
        _contenido.AddChild(Barra(
            Ui.Boton("Registrar asistencia sin turno", () => _ = RegistrarManualAsync(null), "BotonSecundario"),
            Ui.Boton("Ausencia u observación", () => _ = IncidenciaAsync(null), "BotonSecundario")));
        var resumen = new List<string>();
        if (p.ExtrasPendientes > 0) resumen.Add($"{p.ExtrasPendientes} registros con horas de más para revisar");
        if (p.SolicitudesPendientes > 0) resumen.Add($"{p.SolicitudesPendientes} solicitudes pendientes");
        var sinRegistro = p.Filas.Count(f => f.Situacion is "SIN_REGISTRO" or "SIN_SALIDA");
        if (sinRegistro > 0) resumen.Add($"{sinRegistro} turnos sin registro o sin salida");
        if (resumen.Count > 0) _contenido.AddChild(Ui.Texto(string.Join(" · ", resumen) + ".", "TextoSecundario", true));
        if (p.Filas.Count == 0) _contenido.AddChild(Ui.Texto("No hay turnos publicados ni registros en estas fechas.", "TextoSecundario", true));

        foreach (var grupo in p.Filas.GroupBy(f => f.Fecha))
        {
            _contenido.AddChild(Ui.Texto(char.ToUpperInvariant(Personal.DiaLargo(grupo.Key)[0]) + Personal.DiaLargo(grupo.Key)[1..], "Subtitulo"));
            foreach (var f in grupo) _contenido.AddChild(FilaAsistencia(f));
        }
    }

    private Control FilaAsistencia(FilaAsistenciaDto f)
    {
        var fila = f;
        var programado = f.InicioProgramado is { } ip ? $"Turno {Personal.Horario(ip, f.FinProgramado!.Value)}" : "Sin turno";
        var real = f.Entrada is { } e
            ? $"Entrada {Personal.Hora(e)}" + (f.TurnoId is not null && f.DiferenciaEntrada is { } de ? $" ({Personal.Diferencia(de)})" : "") +
              (f.Salida is { } s ? $" · Salida {Personal.Hora(s)}" + (f.DiferenciaSalida is { } ds ? $" ({Personal.Diferencia(ds)})" : "") : "")
            : "Sin entrada";
        var titulo = Ui.Fila(8, Ui.Texto(f.Empleado, "Subtitulo"), Ui.Insignia(Personal.NombreSituacion(f.Situacion), Personal.VariacionSituacion(f.Situacion)));
        if (f.Puesto is { } puesto) titulo.AddChild(Ui.Insignia(puesto, "InsigniaApagada"));
        if (f.Origen == "ENCARGADO") titulo.AddChild(Ui.Insignia("Cargada por encargado", "InsigniaApagada"));
        var info = Ui.Columna(3, titulo, Ui.Texto($"{programado} · {real}", "", true));
        var detalle = new List<string>();
        if (f.MinutosTrabajados is { } mt) detalle.Add($"Trabajado {Personal.Horas(mt)} de {Personal.Horas(f.MinutosProgramados)}");
        if (f.Descansos.Count > 0) detalle.Add("Descansos: " + string.Join(", ", f.Descansos.Select(d => d.Fin is { } fin ? Personal.Horario(d.Inicio, fin) : $"{Personal.Hora(d.Inicio)}–…")));
        if (f.ExtraMinutos > 0) detalle.Add($"{Personal.Horas(f.ExtraMinutos)} de más ({f.ExtraEstado switch { "APROBADA" => "aprobadas", "RECHAZADA" => "rechazadas", _ => "pendientes" }})");
        if (detalle.Count > 0) info.AddChild(Ui.Texto(string.Join(" · ", detalle), "TextoSecundario", true));
        foreach (var i in f.Incidencias) info.AddChild(Ui.Texto($"{Personal.NombreIncidencia(i.Tipo)}{(i.Detalle is { } dt ? $": {dt}" : "")} ({i.RegistradaPor ?? "sistema"})", "TextoError", true));
        if (f.Observaciones is { } o) info.AddChild(Ui.Texto(o, "TextoSecundario", true));
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var acciones = Ui.Columna(6);
        if (f.AsistenciaId is { } asistenciaId)
        {
            acciones.AddChild(Ui.Boton("Corregir", () => Corregir(fila), "BotonSecundario"));
            if (f.ExtraEstado == "PENDIENTE")
            {
                acciones.AddChild(Ui.Boton("Aprobar horas de más", () => _ = Ejecutar(
                    new controlAsistencia().extra(asistenciaId, new PeticionResolver(Aprobar: true, Respuesta: null)), "Horas de más aprobadas.")));
                acciones.AddChild(Ui.Boton("Rechazar", async () =>
                {
                    var motivo = await Modal.PedirTextoAsync("Rechazar horas de más", "Se cuentan solo las horas del turno.", "Motivo", "Rechazar", obligatorio: false);
                    if (motivo is null) return;
                    await Ejecutar(new controlAsistencia().extra(asistenciaId, new PeticionResolver(Aprobar: false, Respuesta: motivo)), "Horas de más rechazadas.");
                }, "BotonSecundario"));
            }
            acciones.AddChild(Ui.Boton("Historial", () => _ = Personal.MostrarHistorialAsync(() => new controlAsistencia().historial(asistenciaId), "Historial de la asistencia"), "BotonEnlace"));
        }
        else if (f.TurnoId is not null && f.Situacion != "PROXIMO")
        {
            acciones.AddChild(Ui.Boton("Registrar", () => _ = RegistrarManualAsync(fila), "BotonSecundario"));
            acciones.AddChild(Ui.Boton("Ausencia", () => _ = IncidenciaAsync(fila), "BotonSecundario"));
        }
        return Personal.Fila(Ui.Fila(12, info, acciones));
    }

    private static DateTime? Momento(DateOnly dia, string texto, DateTime? despuesDe = null)
    {
        if (!Personal.LeerHora(texto, out var h)) return null;
        var m = dia.ToDateTime(Personal.AHora(h));
        if (despuesDe is { } d && m <= d) m = m.AddDays(1);
        return m;
    }

    private void Corregir(FilaAsistenciaDto f)
    {
        var dia = f.Entrada is { } e ? DateOnly.FromDateTime(e) : f.Fecha;
        var (cE, entrada, eE) = Personal.Campo("Entrada", "08:00", f.Entrada is { } x ? Personal.Hora(x) : "");
        var (cS, salida, eS) = Personal.Campo("Salida", "14:00", f.Salida is { } y ? Personal.Hora(y) : "");
        var (cM, motivo, eM) = Personal.Campo("Motivo", "Por qué se corrige");
        var modal = Modal.Abrir($"Corregir asistencia de {f.Empleado}", Ui.Columna(10,
            Ui.Texto($"{Personal.DiaLargo(f.Fecha)}. Queda registrado el valor original, el nuevo, el motivo y quién lo corrigió.", "TextoSecundario", true),
            Personal.Linea(cE, cS), eE, eS, cM), 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("entrada", entrada, eE).Agregar("salida", salida, eS).Agregar("motivo", motivo, eM);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar corrección", async () =>
        {
            formulario.Limpiar();
            var nuevaEntrada = Momento(dia, entrada.Text);
            if (nuevaEntrada is null) { formulario.MarcarCampo("entrada", "Hora (08:00)."); return; }
            DateTime? nuevaSalida = null;
            if (salida.Text.Trim().Length > 0)
            {
                nuevaSalida = Momento(dia, salida.Text, nuevaEntrada);
                if (nuevaSalida is null) { formulario.MarcarCampo("salida", "Hora (14:00)."); return; }
            }
            var r = await new controlAsistencia().corregir(f.AsistenciaId ?? 0, new PeticionCorreccion(Entrada: nuevaEntrada.Value, Salida: nuevaSalida is { } ns ? ns : null, Motivo: motivo.Text.Trim()));
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Asistencia corregida.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    private async Task RegistrarManualAsync(FilaAsistenciaDto? f)
    {
        var equipo = f is null ? await EquipoAsync() : null;
        if (f is null && equipo is null) { Navegacion.Instancia.MostrarAviso("No se pudo cargar el equipo.", TipoAviso.Error); return; }
        var activos = equipo?.Empleados.Where(e => e.Activo && e.EstadoLaboral != "BAJA").ToList() ?? [];
        var selector = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        foreach (var e in activos) selector.AddItem(e.Nombre);
        var dia = f?.Fecha ?? Personal.Hoy;
        var (cDia, diaCampo, eDia) = Personal.Campo("Día", "dd/mm/aaaa", Personal.Fecha(dia));
        var (cE, entrada, eE) = Personal.Campo("Entrada", "08:00", f?.InicioProgramado is { } ip ? Personal.Hora(ip) : "");
        var (cS, salida, eS) = Personal.Campo("Salida (opcional)", "14:00", f?.FinProgramado is { } fp ? Personal.Hora(fp) : "");
        var (cM, motivo, eM) = Personal.Campo("Motivo", "Por ejemplo: se olvidó de fichar");
        var col = Ui.Columna(10);
        if (f is null) { col.AddChild(Ui.Texto("Empleado", "EtiquetaCampo")); col.AddChild(selector); col.AddChild(cDia); col.AddChild(eDia); }
        else col.AddChild(Ui.Texto($"{f.Empleado} · {Personal.DiaLargo(f.Fecha)} · turno {Personal.Horario(f.InicioProgramado!.Value, f.FinProgramado!.Value)}", "", true));
        col.AddChild(Personal.Linea(cE, cS));
        col.AddChild(eE);
        col.AddChild(eS);
        col.AddChild(cM);
        col.AddChild(Ui.Texto("Queda registrado que lo cargaste vos, con el motivo.", "TextoSecundario", true));
        var modal = Modal.Abrir("Registrar asistencia", col, 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("entrada", entrada, eE).Agregar("salida", salida, eS).Agregar("motivo", motivo, eM).Agregar("turnoId", selector, eDia);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Registrar", async () =>
        {
            formulario.Limpiar();
            if (f is null && !Personal.LeerFecha(diaCampo.Text, out dia)) { formulario.MarcarCampo("turnoId", "Fecha dd/mm/aaaa."); return; }
            var e = Momento(dia, entrada.Text);
            if (e is null) { formulario.MarcarCampo("entrada", "Hora (08:00)."); return; }
            DateTime? s = null;
            if (salida.Text.Trim().Length > 0)
            {
                s = Momento(dia, salida.Text, e);
                if (s is null) { formulario.MarcarCampo("salida", "Hora (14:00)."); return; }
            }
            var r = await new controlAsistencia().manual(new PeticionAsistenciaManual(TurnoId: f?.TurnoId, EmpleadoId: f is null && selector.Selected >= 0 ? activos[selector.Selected].EmpleadoId : (long?)null, SucursalId: f is null ? _sucursalId : null, Entrada: e.Value, Salida: s is { } x ? x : null, Motivo: motivo.Text.Trim()));
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Asistencia registrada.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    private async Task IncidenciaAsync(FilaAsistenciaDto? f)
    {
        var equipo = f is null ? await EquipoAsync() : null;
        var activos = equipo?.Empleados.Where(e => e.Activo).ToList() ?? [];
        if (f is null && activos.Count == 0) { Navegacion.Instancia.MostrarAviso("No se pudo cargar el equipo.", TipoAviso.Error); return; }
        var selector = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        foreach (var e in activos) selector.AddItem(e.Nombre);
        var tipos = new[] { ("AUSENCIA_JUSTIFICADA", "Ausencia justificada"), ("AUSENCIA_INJUSTIFICADA", "Ausencia injustificada"), ("OBSERVACION", "Observación") };
        var tipo = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        foreach (var (_, n) in tipos) tipo.AddItem(n);
        var (cDia, diaCampo, eDia) = Personal.Campo("Día", "dd/mm/aaaa", Personal.Fecha(f?.Fecha ?? Personal.Hoy));
        var (cDet, detalle, eDet) = Personal.Campo("Detalle", "Certificado médico, aviso previo…");
        detalle.MaxLength = 250;
        var col = Ui.Columna(10);
        if (f is null) { col.AddChild(Ui.Texto("Empleado", "EtiquetaCampo")); col.AddChild(selector); col.AddChild(cDia); col.AddChild(eDia); }
        else col.AddChild(Ui.Texto($"{f.Empleado} · {Personal.DiaLargo(f.Fecha)}" + (f.InicioProgramado is { } ip ? $" · turno {Personal.Horario(ip, f.FinProgramado!.Value)}" : ""), "", true));
        col.AddChild(Ui.Texto("Tipo", "EtiquetaCampo"));
        col.AddChild(tipo);
        col.AddChild(cDet);
        var modal = Modal.Abrir("Registrar incidencia", col, 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("detalle", detalle, eDet).Agregar("fecha", diaCampo, eDia);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Registrar", async () =>
        {
            formulario.Limpiar();
            DateOnly dia = f?.Fecha ?? default;
            if (f is null && !Personal.LeerFecha(diaCampo.Text, out dia)) { formulario.MarcarCampo("fecha", "Fecha dd/mm/aaaa."); return; }
            var r = await new controlAsistencia().incidencia(new PeticionIncidencia(EmpleadoId: f?.EmpleadoId ?? activos[Math.Max(0, selector.Selected)].EmpleadoId, SucursalId: _sucursalId ?? 0, TurnoId: f?.TurnoId, Fecha: dia, Tipo: tipos[Math.Max(0, tipo.Selected)].Item1, Detalle: string.IsNullOrWhiteSpace(detalle.Text) ? null : detalle.Text.Trim()));
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Incidencia registrada.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    // =================================================================
    // Solicitudes
    // =================================================================

    private async Task CargarSolicitudesAsync()
    {
        var r = await new controlAsistencia().solicitudes(_sucursalId, _soloPendientes ? "PENDIENTE" : null);
        if (!IsInsideTree() || _vista != Vista.Solicitudes) return;
        if (!r.Exito) { MostrarError(r.Error!.Mensaje); return; }
        Ui.Limpiar(_contenido);
        var filtro = new CheckBox { Text = "Solo pendientes", ButtonPressed = _soloPendientes };
        filtro.Toggled += v => { _soloPendientes = v; _ = CargarAsync(); };
        _contenido.AddChild(filtro);
        if (r.Valor!.Count == 0) _contenido.AddChild(Ui.Texto(_soloPendientes ? "No hay solicitudes pendientes." : "No hay solicitudes.", "TextoSecundario"));
        foreach (var s in r.Valor)
        {
            var solicitud = s;
            var info = Ui.Columna(3,
                Ui.Fila(8, Ui.Texto(s.Empleado, "Subtitulo"), Ui.Insignia(Personal.NombreSolicitud(s.Tipo), "Insignia"),
                    Ui.Insignia(Personal.NombreEstadoSolicitud(s.Estado), Personal.VariacionSolicitud(s.Estado))));
            var detalle = SeccionMiJornada.DetalleSolicitud(s);
            if (detalle.Length > 0) info.AddChild(Ui.Texto(detalle, "", true));
            info.AddChild(Ui.Texto("Motivo: " + s.Motivo, "TextoSecundario", true));
            info.AddChild(Ui.Texto("Pedida el " + Ui.Fecha(s.CreadaEn), "TextoSecundario"));
            if (s.Respuesta is { } resp) info.AddChild(Ui.Texto($"Respuesta{(s.ResueltaPor is { } q ? $" de {q}" : "")}: {resp}", "", true));
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var acciones = Ui.Columna(6);
            if (s.Estado == "PENDIENTE")
            {
                acciones.AddChild(Ui.Boton("Aprobar", () => _ = AprobarAsync(solicitud)));
                acciones.AddChild(Ui.Boton("Rechazar", async () =>
                {
                    var respuesta = await Modal.PedirTextoAsync("Rechazar solicitud", "Contale al empleado por qué.", "Respuesta", "Rechazar");
                    if (respuesta is null) return;
                    await Ejecutar(new controlAsistencia().resolver(solicitud.Id, new PeticionResolver(Aprobar: false, Respuesta: respuesta)), "Solicitud rechazada.");
                }, "BotonSecundario"));
            }
            _contenido.AddChild(Personal.Fila(Ui.Fila(12, info, acciones)));
        }
    }

    private async Task AprobarAsync(SolicitudDto s)
    {
        long? reemplazo = null;
        if (s.Tipo == "REEMPLAZO")
        {
            var equipo = await EquipoAsync();
            var candidatos = equipo?.Empleados.Where(e => e.Activo && e.EstadoLaboral == "ACTIVO" && e.EmpleadoId != s.EmpleadoId).ToList() ?? [];
            if (candidatos.Count == 0) { Navegacion.Instancia.MostrarAviso("No hay a quién asignar el turno.", TipoAviso.Error); return; }
            var selector = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
            for (var i = 0; i < candidatos.Count; i++)
            {
                selector.AddItem(candidatos[i].Nombre + (candidatos[i].Puesto is { } p ? $" ({p})" : ""), i);
                if (candidatos[i].EmpleadoId == s.ReemplazoEmpleadoId) selector.Select(i);
            }
            var elegido = new TaskCompletionSource<long?>();
            var m = Modal.Abrir("¿Quién cubre el turno?", Ui.Columna(8, Ui.Texto(s.Turno ?? "", "", true), selector), 480);
            m.AlCerrar += () => elegido.TrySetResult(null);
            m.AgregarBoton("Cancelar", m.Cerrar, "BotonSecundario");
            m.AgregarBoton("Aprobar", () => { elegido.TrySetResult(candidatos[Math.Max(0, selector.Selected)].EmpleadoId); m.Cerrar(); });
            reemplazo = await elegido.Task;
            if (reemplazo is null) return;
        }
        else if (!await Modal.ConfirmarAsync("Aprobar solicitud", $"{Personal.NombreSolicitud(s.Tipo)} de {s.Empleado}: {SeccionMiJornada.DetalleSolicitud(s)}", "Aprobar"))
            return;
        await Ejecutar(new controlAsistencia().resolver(s.Id, new PeticionResolver(Aprobar: true, Respuesta: null, ReemplazoEmpleadoId: reemplazo)), "Solicitud aprobada.");
    }

    // =================================================================
    // Horas
    // =================================================================

    private HorasPeriodoDto? _horas;

    private async Task CargarHorasAsync()
    {
        var r = await new controlAsistencia().horas(_sucursalId, _horasDesde, _horasHasta);
        if (!IsInsideTree() || _vista != Vista.Horas) return;
        if (!r.Exito) { MostrarError(r.Error!.Mensaje); return; }
        var h = _horas = r.Valor!;
        Ui.Limpiar(_contenido);
        var hoy = Personal.Hoy;
        var mes = new DateOnly(hoy.Year, hoy.Month, 1);
        _contenido.AddChild(SelectorPeriodo(_horasDesde, _horasHasta, (a, b) => { _horasDesde = a; _horasHasta = b; _ = CargarAsync(); },
            ("Este mes", mes, hoy), ("Mes pasado", mes.AddMonths(-1), mes.AddDays(-1)), ("Esta semana", Personal.Lunes(hoy), hoy)));
        _contenido.AddChild(Barra(Ui.Boton("Exportar a Excel (CSV)", ExportarHoras, "BotonSecundario")));

        var tarjetas = new HFlowContainer();
        tarjetas.AddThemeConstantOverride("h_separation", 12);
        tarjetas.AddThemeConstantOverride("v_separation", 12);
        tarjetas.AddChild(Graficos.Indicador("Horas trabajadas", Personal.Horas(h.MinutosTrabajados), ayuda: $"de {Personal.Horas(h.MinutosProgramados)} programadas"));
        if (h.VeCostos)
        {
            tarjetas.AddChild(Graficos.Indicador("Costo de personal", h.CostoEstimado is { } c ? Ui.Precio(c) : "—", ayuda: "según el costo por hora cargado"));
            tarjetas.AddChild(Graficos.Indicador("Sobre las ventas", h.CostoSobreVentas is { } pct ? $"{pct:0.#} %" : "—",
                ayuda: h.Ventas is { } v ? $"ventas {Ui.Precio(v)}" : ""));
        }
        _contenido.AddChild(tarjetas);
        if (h.Empleados.Count == 0) _contenido.AddChild(Ui.Texto("Sin datos en estas fechas.", "TextoSecundario"));
        foreach (var e in h.Empleados)
        {
            var datos = new List<string>
            {
                $"{e.TurnosCumplidos} de {e.TurnosProgramados} turnos cumplidos",
                $"trabajó {Personal.Horas(e.MinutosTrabajados)} de {Personal.Horas(e.MinutosProgramados)}",
            };
            if (e.HorasPrevistas is { } hp) datos.Add($"previstas {hp:0.#} h");
            var incidencias = new List<string>();
            if (e.Tardanzas > 0) incidencias.Add($"{e.Tardanzas} tardanza{(e.Tardanzas > 1 ? "s" : "")} ({Personal.Horas(e.MinutosTarde)})");
            if (e.AusenciasJustificadas > 0) incidencias.Add($"{e.AusenciasJustificadas} ausencia{(e.AusenciasJustificadas > 1 ? "s" : "")} justificada{(e.AusenciasJustificadas > 1 ? "s" : "")}");
            if (e.AusenciasInjustificadas > 0) incidencias.Add($"{e.AusenciasInjustificadas} ausencia{(e.AusenciasInjustificadas > 1 ? "s" : "")} injustificada{(e.AusenciasInjustificadas > 1 ? "s" : "")}");
            if (e.SalidasAnticipadas > 0) incidencias.Add($"{e.SalidasAnticipadas} salida{(e.SalidasAnticipadas > 1 ? "s" : "")} anticipada{(e.SalidasAnticipadas > 1 ? "s" : "")}");
            if (e.MinutosExtraAprobados > 0) incidencias.Add($"{Personal.Horas(e.MinutosExtraAprobados)} de más aprobadas");
            if (e.MinutosExtraPendientes > 0) incidencias.Add($"{Personal.Horas(e.MinutosExtraPendientes)} de más por revisar");
            var info = Ui.Columna(3, Ui.Fila(8, Ui.Texto(e.Nombre, "Subtitulo"), Ui.Insignia(e.Puesto ?? "Sin puesto", "InsigniaApagada")),
                Ui.Texto(string.Join(" · ", datos), "", true));
            if (incidencias.Count > 0) info.AddChild(Ui.Texto(string.Join(" · ", incidencias), "TextoSecundario", true));
            if (e.CostoEstimado is { } costo) info.AddChild(Ui.Texto("Costo estimado: " + Ui.Precio(costo), "TextoSecundario"));
            _contenido.AddChild(Personal.Fila(info));
        }
        _contenido.AddChild(Ui.Texto("Las tardanzas y salidas anticipadas se calculan con la tolerancia configurada. " +
                                     "Es una herramienta de registro y control: las reglas de jornada y liquidación se revisan con el convenio y un asesor laboral.", "TextoSecundario", true));
    }

    private void ExportarHoras()
    {
        if (_horas is not { } h) return;
        var csv = new StringBuilder();
        var columnas = new List<string> { "Empleado", "Puesto", "Turnos programados", "Turnos cumplidos", "Horas programadas", "Horas trabajadas", "Tardanzas", "Minutos tarde",
            "Ausencias justificadas", "Ausencias injustificadas", "Salidas anticipadas", "Horas de más aprobadas", "Horas de más pendientes", "Horas previstas" };
        if (h.VeCostos) columnas.Add("Costo estimado");
        csv.AppendLine(string.Join(";", columnas));
        string Horas(int m) => (m / 60m).ToString("0.##", Ui.Argentina);
        foreach (var e in h.Empleados)
        {
            var fila = new List<string> { e.Nombre, e.Puesto ?? "", e.TurnosProgramados.ToString(), e.TurnosCumplidos.ToString(), Horas(e.MinutosProgramados), Horas(e.MinutosTrabajados),
                e.Tardanzas.ToString(), e.MinutosTarde.ToString(), e.AusenciasJustificadas.ToString(), e.AusenciasInjustificadas.ToString(), e.SalidasAnticipadas.ToString(),
                Horas(e.MinutosExtraAprobados), Horas(e.MinutosExtraPendientes), e.HorasPrevistas?.ToString("0.#", Ui.Argentina) ?? "" };
            if (h.VeCostos) fila.Add(e.CostoEstimado?.ToString("0.00", Ui.Argentina) ?? "");
            csv.AppendLine(string.Join(";", fila.Select(c => c.IndexOfAny([';', '"', '\n']) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c)));
        }
        DirAccess.MakeDirRecursiveAbsolute("user://reportes");
        var ruta = $"user://reportes/horas-personal-{h.Desde:yyyyMMdd}-{h.Hasta:yyyyMMdd}.csv";
        using (var archivo = FileAccess.Open(ruta, FileAccess.ModeFlags.Write))
        {
            if (archivo is null) { Navegacion.Instancia.MostrarAviso("No se pudo guardar el archivo (¿está abierto en Excel?).", TipoAviso.Error); return; }
            archivo.StoreBuffer(Encoding.UTF8.GetPreamble());
            archivo.StoreBuffer(Encoding.UTF8.GetBytes(csv.ToString()));
        }
        var completa = ProjectSettings.GlobalizePath(ruta);
        if (OS.ShellOpen(completa) != Godot.Error.Ok)
        {
            var m = Modal.Abrir("Reporte exportado", Ui.Texto($"Se guardó en:\n{completa}", "", true), 520);
            m.AgregarBoton("Entendido", m.Cerrar);
        }
    }

    // =================================================================
    // Equipo
    // =================================================================

    private async Task CargarEquipoAsync()
    {
        _equipo = null;
        var equipo = await EquipoAsync();
        if (!IsInsideTree() || _vista != Vista.Equipo) return;
        if (equipo is null) { MostrarError("No se pudo cargar el equipo."); return; }
        Ui.Limpiar(_contenido);

        // Empleados
        var lista = Ui.Columna(8, Ui.Texto("Empleados", "Titulo"));
        foreach (var e in equipo.Empleados)
        {
            var empleado = e;
            var titulo = Ui.Fila(8, Ui.Texto(e.Nombre, "Subtitulo"), Ui.Insignia(e.Puesto ?? "Sin puesto", e.Puesto is null ? "InsigniaError" : "Insignia"));
            if (!e.Activo || e.EstadoLaboral != "ACTIVO") titulo.AddChild(Ui.Insignia(!e.Activo ? "Cuenta inactiva" : e.EstadoLaboral == "LICENCIA" ? "De licencia" : "Baja", "InsigniaApagada"));
            var datos = new List<string> { "Legajo " + e.Legajo };
            if (e.FechaIngreso is { } fi) datos.Add("ingresó el " + Personal.Fecha(fi));
            datos.Add(e.HorasSemanales is { } hs ? $"{hs:0.#} h por semana" : "sin horas previstas");
            if (equipo.VeCostos) datos.Add(e.CostoHora is { } ch ? $"{Ui.Precio(ch)} por hora" : "sin costo por hora");
            var info = Ui.Columna(3, titulo, Ui.Texto(string.Join(" · ", datos), "", true),
                Ui.Texto("Disponibilidad: " + Personal.Disponibilidad(e.Disponibilidad), "TextoSecundario", true));
            if (e.NotasLaborales is { } n) info.AddChild(Ui.Texto(n, "TextoSecundario", true));
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var acciones = Ui.Columna(6);
            if (equipo.PuedeEditar) acciones.AddChild(Ui.Boton("Datos laborales", () => EditarLaboral(empleado, equipo), "BotonSecundario"));
            if (equipo.PuedeEditar || equipo.PuedePlanificar)
                acciones.AddChild(Ui.Boton("Disponibilidad", async () =>
                {
                    var franjas = await Personal.EditarDisponibilidadAsync($"Disponibilidad de {empleado.Nombre}", empleado.Disponibilidad);
                    if (franjas is null) return;
                    await Ejecutar(new controlTurnos().disponibilidad(empleado.EmpleadoId, new PeticionFranjas(Franjas: franjas)), "Disponibilidad guardada.");
                }, "BotonSecundario"));
            lista.AddChild(Personal.Fila(Ui.Fila(12, info, acciones)));
        }
        if (equipo.Empleados.Count == 0) lista.AddChild(Ui.Texto("No hay empleados en esta sucursal (se asignan en Usuarios).", "TextoSecundario", true));
        _contenido.AddChild(Tarjeta(lista));

        // Puestos
        var puestos = Ui.Columna(8, Ui.Fila(10, Ui.Texto("Puestos", "Titulo"), Ui.Espaciador()));
        if (equipo.PuedeEditar) puestos.GetChild(0).AddChild(Ui.Boton("Nuevo puesto", () => EditarPuesto(null), "BotonSecundario"));
        puestos.AddChild(Ui.Texto("El puesto es la tarea en el turno (barra, caja, salón…). No cambia los permisos de la cuenta: eso son los roles.", "TextoSecundario", true));
        foreach (var p in equipo.Puestos)
        {
            var puesto = p;
            var muestra = new ColorRect { Color = new Color(p.Color), CustomMinimumSize = new Vector2(18, 18), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            var fila = Ui.Fila(10, muestra, Ui.Texto(p.Nombre, "Subtitulo"));
            if (p.Critico) fila.AddChild(Ui.Insignia("Crítico", "InsigniaRosa"));
            if (!p.Activo) fila.AddChild(Ui.Insignia("Inactivo", "InsigniaApagada"));
            if (p.Descripcion is { } d) fila.AddChild(Ui.Texto(d, "TextoSecundario", true));
            fila.AddChild(Ui.Espaciador());
            if (equipo.PuedeEditar) fila.AddChild(Ui.Boton("Editar", () => EditarPuesto(puesto), "BotonEnlace"));
            puestos.AddChild(fila);
        }
        _contenido.AddChild(Tarjeta(puestos));

        // Cobertura
        var cobertura = Ui.Columna(8, Ui.Fila(10, Ui.Texto("Cobertura mínima", "Titulo"), Ui.Espaciador()));
        if (equipo.PuedePlanificar) cobertura.GetChild(0).AddChild(Ui.Boton("Editar", () => EditarCobertura(equipo), "BotonSecundario"));
        cobertura.AddChild(Ui.Texto("Cuántas personas de cada puesto tiene que haber y en qué horario. La semana avisa las franjas sin cubrir.", "TextoSecundario", true));
        if (equipo.Cobertura.Count == 0) cobertura.AddChild(Ui.Texto("Sin requisitos cargados.", "TextoSecundario"));
        foreach (var c in equipo.Cobertura)
            cobertura.AddChild(Ui.Texto($"• {c.Puesto}: {c.Minimo} persona{(c.Minimo > 1 ? "s" : "")}, {(c.DiaSemana is { } d ? Personal.DiasLargos[d - 1].ToLowerInvariant() : "todos los días")} de {c.Desde} a {c.Hasta}", "", true));
        _contenido.AddChild(Tarjeta(cobertura));
    }

    private void EditarLaboral(EmpleadoEquipoDto e, EquipoDto equipo)
    {
        var puestos = equipo.Puestos.Where(p => p.Activo || p.Id == e.PuestoId).ToList();
        var selector = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        selector.AddItem("Sin puesto", 0);
        for (var i = 0; i < puestos.Count; i++)
        {
            selector.AddItem(puestos[i].Nombre, i + 1);
            if (puestos[i].Id == e.PuestoId) selector.Select(i + 1);
        }
        var (cHoras, horas, eHoras) = Personal.Campo("Horas por semana", "Por ejemplo 30", e.HorasSemanales?.ToString("0.#", CultureInfo.InvariantCulture));
        var (cCosto, costo, eCosto) = Personal.Campo("Costo por hora ($)", "Opcional", e.CostoHora is { } ch ? Ui.PrecioEditable(ch) : "");
        cCosto.Visible = equipo.VeCostos;
        var (cNotas, notas, eNotas) = Personal.Campo("Notas laborales (opcional)", "Convenio, categoría, acuerdos", e.NotasLaborales);
        notas.MaxLength = 500;
        var modal = Modal.Abrir($"Datos laborales de {e.Nombre}", Ui.Columna(10,
            Ui.Texto("Puesto", "EtiquetaCampo"), selector, Personal.Linea(cHoras, cCosto), eHoras, eCosto, cNotas,
            Ui.Texto("El costo por hora es confidencial: solo lo ven quienes tienen el permiso de costos de personal.", "TextoSecundario", true)), 560);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("horasSemanales", horas, eHoras).Agregar("costoHora", costo, eCosto).Agregar("notasLaborales", notas, eNotas);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar", async () =>
        {
            formulario.Limpiar();
            decimal? h = null, c = null;
            if (horas.Text.Trim().Length > 0)
            {
                if (!decimal.TryParse(horas.Text.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var hv)) { formulario.MarcarCampo("horasSemanales", "Escribí un número."); return; }
                h = hv;
            }
            if (equipo.VeCostos && costo.Text.Trim().Length > 0)
            {
                if (!Ui.LeerPrecio(costo.Text, out var cv)) { formulario.MarcarCampo("costoHora", "Escribí un monto."); return; }
                c = cv;
            }
            var r = await new controlTurnos().datosLaborales(e.EmpleadoId, new PeticionDatosLaborales(PuestoId: selector.Selected > 0 ? puestos[selector.Selected - 1].Id : (long?)null, HorasSemanales: h, CostoHora: c, NotasLaborales: string.IsNullOrWhiteSpace(notas.Text) ? null : notas.Text.Trim()));
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Datos laborales guardados.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    private static readonly string[] Colores = ["#8E6C88", "#6D9DC5", "#E5989B", "#B08968", "#6B705C", "#C9ADA7", "#84A59D", "#F2A65A"];

    private void EditarPuesto(PuestoDto? p)
    {
        var (cNombre, nombre, eNombre) = Personal.Campo("Nombre", "Barista", p?.Nombre);
        var (cDesc, desc, eDesc) = Personal.Campo("Descripción (opcional)", "Qué hace", p?.Descripcion);
        var color = p?.Color ?? Colores[0];
        var colores = new HFlowContainer();
        colores.AddThemeConstantOverride("h_separation", 8);
        var grupo = new ButtonGroup();
        foreach (var c in Colores)
        {
            var hex = c;
            var b = new Button { ToggleMode = true, ButtonGroup = grupo, CustomMinimumSize = new Vector2(40, 40), ButtonPressed = c.Equals(color, StringComparison.OrdinalIgnoreCase) };
            var estilo = new StyleBoxFlat { BgColor = new Color(c), CornerRadiusTopLeft = 20, CornerRadiusTopRight = 20, CornerRadiusBottomLeft = 20, CornerRadiusBottomRight = 20 };
            var elegido = (StyleBoxFlat)estilo.Duplicate();
            elegido.BorderColor = Apariencia.Tinta;
            elegido.BorderWidthBottom = elegido.BorderWidthTop = elegido.BorderWidthLeft = elegido.BorderWidthRight = 3;
            b.AddThemeStyleboxOverride("normal", estilo);
            b.AddThemeStyleboxOverride("hover", estilo);
            b.AddThemeStyleboxOverride("pressed", elegido);
            b.AddThemeStyleboxOverride("focus", elegido);
            b.Pressed += () => color = hex;
            colores.AddChild(b);
        }
        var critico = new CheckBox { Text = "Crítico (no puede faltar en el horario de atención)", ButtonPressed = p?.Critico ?? false };
        var activo = new CheckBox { Text = "Activo", ButtonPressed = p?.Activo ?? true };
        var modal = Modal.Abrir(p is null ? "Nuevo puesto" : $"Editar «{p.Nombre}»", Ui.Columna(10, cNombre, cDesc, Ui.Texto("Color en el calendario", "EtiquetaCampo"), colores, critico, activo), 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("nombre", nombre, eNombre).Agregar("descripcion", desc, eDesc);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar", async () =>
        {
            var cuerpo = new PeticionPuesto(Nombre: nombre.Text.Trim(), Descripcion: string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(), Color: color, Critico: critico.ButtonPressed, Activo: activo.ButtonPressed);
            var r = p is null
                ? await new controlTurnos().crearPuesto(cuerpo)
                : await new controlTurnos().actualizarPuesto(p.Id, cuerpo);
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Puesto guardado.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }

    private void EditarCobertura(EquipoDto equipo)
    {
        var puestos = equipo.Puestos.Where(p => p.Activo).ToList();
        if (puestos.Count == 0) { Navegacion.Instancia.MostrarAviso("Primero creá algún puesto.", TipoAviso.Error); return; }
        var filas = new List<(OptionButton Puesto, OptionButton Dia, LineEdit Desde, LineEdit Hasta, SpinBox Minimo, Control Fila)>();
        var col = Ui.Columna(8);
        void Agregar(CoberturaDto? c)
        {
            var puesto = new OptionButton { CustomMinimumSize = new Vector2(140, 44) };
            for (var i = 0; i < puestos.Count; i++)
            {
                puesto.AddItem(puestos[i].Nombre, i);
                if (puestos[i].Id == c?.PuestoId) puesto.Select(i);
            }
            var dia = new OptionButton { CustomMinimumSize = new Vector2(130, 44) };
            dia.AddItem("Todos los días", 0);
            for (var d = 1; d <= 7; d++) dia.AddItem(Personal.DiasLargos[d - 1], d);
            dia.Select(c?.DiaSemana ?? 0);
            var desde = new LineEdit { Text = c?.Desde ?? "08:00", CustomMinimumSize = new Vector2(80, 44) };
            var hasta = new LineEdit { Text = c?.Hasta ?? "20:00", CustomMinimumSize = new Vector2(80, 44) };
            var minimo = new SpinBox { MinValue = 1, MaxValue = 20, Value = c?.Minimo ?? 1, CustomMinimumSize = new Vector2(90, 44) };
            var fila = new HFlowContainer();
            fila.AddThemeConstantOverride("h_separation", 8);
            foreach (var x in new Control[] { puesto, dia, desde, Ui.Texto("a"), hasta, Ui.Texto("mín."), minimo }) fila.AddChild(x);
            var tupla = (puesto, dia, desde, hasta, minimo, (Control)fila);
            fila.AddChild(Ui.Boton("Quitar", () => { filas.Remove(tupla); fila.QueueFree(); }, "BotonEnlace"));
            filas.Add(tupla);
            col.AddChild(fila);
        }
        foreach (var c in equipo.Cobertura) Agregar(c);
        var error = Personal.Error();
        var modal = Modal.Abrir("Cobertura mínima", Ui.Columna(10,
            Ui.Texto("Por ejemplo: Barista, todos los días, de 08:00 a 20:00, mínimo 1.", "TextoSecundario", true), col,
            Ui.Boton("Agregar requisito", () => Agregar(null), "BotonSecundario"), error), 760);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar", async () =>
        {
            var requisitos = new List<RequisitoPeticion>();
            foreach (var (puesto, dia, desde, hasta, minimo, _) in filas)
            {
                if (!Personal.LeerHora(desde.Text, out var d) || !Personal.LeerHora(hasta.Text, out var h))
                {
                    error.Text = "Revisá las horas (por ejemplo 08:00).";
                    error.Visible = true;
                    return;
                }
                requisitos.Add(new RequisitoPeticion(PuestoId: puestos[Math.Max(0, puesto.Selected)].Id, DiaSemana: dia.Selected == 0 ? (int?)null : dia.Selected, Desde: d, Hasta: h, Minimo: (int)minimo.Value));
            }
            var r = await new controlTurnos().cobertura(_sucursalId ?? 0, new PeticionCobertura(Requisitos: requisitos));
            if (!r.Exito) { error.Text = PrimerError(r.Error!); error.Visible = true; return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Cobertura guardada.", TipoAviso.Exito);
            if (IsInsideTree()) await CargarAsync();
        });
    }
}
