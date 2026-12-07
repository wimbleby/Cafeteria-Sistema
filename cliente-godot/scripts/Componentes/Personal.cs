using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>Textos, formatos y ventanas que comparten "Personal" y "Mi jornada".</summary>
public static class Personal
{
    public static readonly string[] DiasCortos = ["Lun", "Mar", "Mié", "Jue", "Vie", "Sáb", "Dom"];
    public static readonly string[] DiasLargos = ["Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo"];
    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    /// <summary>1 = lunes ... 7 = domingo.</summary>
    public static int DiaSemana(DateOnly d) => d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;

    public static DateOnly Lunes(DateOnly d) => d.AddDays(1 - DiaSemana(d));

    public static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>"Lun 3/11".</summary>
    public static string DiaCorto(DateOnly d) => $"{DiasCortos[DiaSemana(d) - 1]} {d.Day}/{d.Month}";

    /// <summary>"lunes 3 de noviembre".</summary>
    public static string DiaLargo(DateOnly d) => $"{DiasLargos[DiaSemana(d) - 1].ToLowerInvariant()} {d.Day} de {Meses[d.Month - 1]}";

    public static string Semana(DateOnly lunes)
    {
        var domingo = lunes.AddDays(6);
        return lunes.Month == domingo.Month
            ? $"Semana del {lunes.Day} al {domingo.Day} de {Meses[lunes.Month - 1]}"
            : $"Semana del {lunes.Day} de {Meses[lunes.Month - 1]} al {domingo.Day} de {Meses[domingo.Month - 1]}";
    }

    public static string Hora(DateTime d) => d.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Horario(DateTime inicio, DateTime fin) => $"{Hora(inicio)}–{Hora(fin)}";

    /// <summary>"7 h 30 min".</summary>
    public static string Horas(int minutos)
    {
        var signo = minutos < 0 ? "-" : "";
        minutos = Math.Abs(minutos);
        var h = minutos / 60;
        var m = minutos % 60;
        return signo + (h == 0 ? $"{m} min" : m == 0 ? $"{h} h" : $"{h} h {m} min");
    }

    /// <summary>"+7 min" (tarde) / "-3 min" (antes) / "en horario".</summary>
    public static string Diferencia(int? minutos) => minutos switch
    {
        null => "",
        0 => "en horario",
        > 0 => $"+{Horas(minutos.Value)}",
        _ => $"-{Horas(-minutos.Value)}",
    };

    public static string NombreEstadoTurno(string e) => e switch
    {
        "BORRADOR" => "Borrador", "PROGRAMADO" => "Publicado", "CONFIRMADO" => "Confirmado", "PENDIENTE" => "Con solicitud",
        "CANCELADO" => "Cancelado", "COMPLETADO" => "Completado", _ => e,
    };

    public static string VariacionEstadoTurno(string e) => e switch
    {
        "CONFIRMADO" or "COMPLETADO" => "InsigniaRosa", "PENDIENTE" => "InsigniaError", "PROGRAMADO" => "Insignia", _ => "InsigniaApagada",
    };

    public static string NombreSituacion(string s) => s switch
    {
        "PROXIMO" => "Próximo", "EN_CURSO" => "Trabajando", "EN_DESCANSO" => "En descanso", "CUMPLIDO" => "Cumplido",
        "SIN_SALIDA" => "Sin salida", "SIN_REGISTRO" => "Sin registro", "AUSENCIA" => "Ausencia", "SIN_TURNO" => "Sin turno", _ => s,
    };

    public static string VariacionSituacion(string s) => s switch
    {
        "CUMPLIDO" => "InsigniaRosa", "EN_CURSO" or "EN_DESCANSO" => "Insignia", "SIN_SALIDA" or "SIN_REGISTRO" or "AUSENCIA" => "InsigniaError", _ => "InsigniaApagada",
    };

    public static string NombreSolicitud(string tipo) => tipo switch
    {
        "CAMBIO_HORARIO" => "Cambio de horario", "DIA_LIBRE" => "Día libre", "REEMPLAZO" => "Reemplazo", "CORRECCION_ASISTENCIA" => "Corrección de asistencia", _ => tipo,
    };

    public static string NombreEstadoSolicitud(string e) => e switch
    {
        "PENDIENTE" => "Pendiente", "APROBADA" => "Aprobada", "RECHAZADA" => "Rechazada", "CANCELADA" => "Cancelada", _ => e,
    };

    public static string VariacionSolicitud(string e) => e switch
    {
        "PENDIENTE" => "Insignia", "APROBADA" => "InsigniaRosa", "RECHAZADA" => "InsigniaError", _ => "InsigniaApagada",
    };

    public static string NombreIncidencia(string tipo) => tipo switch
    {
        "AUSENCIA_JUSTIFICADA" => "Ausencia justificada", "AUSENCIA_INJUSTIFICADA" => "Ausencia injustificada", "TARDANZA" => "Tardanza",
        "SALIDA_ANTICIPADA" => "Salida anticipada", "OBSERVACION" => "Observación", _ => tipo,
    };

    public static string NombreAccionHistorial(string accion) => accion switch
    {
        "CREADO" => "Creado", "MODIFICADO" => "Modificado", "CANCELADO" => "Cancelado", "COPIADO" => "Copiado de otra semana",
        "PUBLICADO" => "Publicado", "CONFIRMADO" => "Confirmado", "SOLICITUD" => "Solicitud del empleado",
        "CAMBIO_APROBADO" => "Cambio de horario aprobado", "DIA_LIBRE_APROBADO" => "Día libre aprobado", "REEMPLAZO_APROBADO" => "Reemplazo aprobado",
        "ENTRADA" => "Entrada", "SALIDA" => "Salida", "REGISTRO_MANUAL" => "Registrado por el encargado", "CORREGIDA" => "Corregida",
        "CORRECCION_APROBADA" => "Corrección aprobada", "EXTRA_APROBADA" => "Horas de más aprobadas", "EXTRA_RECHAZADA" => "Horas de más rechazadas",
        _ => accion,
    };

    /// <summary>Resumen de la disponibilidad: "Lun 08:00–16:00 · Sáb 10:00–24:00" o "Siempre".</summary>
    public static string Disponibilidad(IReadOnlyList<FranjaDto> franjas) =>
        franjas.Count == 0 ? "Sin restricciones (no informó franjas)" :
        string.Join(" · ", franjas.OrderBy(f => f.DiaSemana).ThenBy(f => f.Desde).Select(f => $"{DiasCortos[f.DiaSemana - 1]} {f.Desde}–{f.Hasta}"));

    public static bool LeerHora(string texto, out string hora)
    {
        hora = "";
        var t = texto.Trim().Replace('.', ':');
        if (t == "24:00") { hora = t; return true; }
        if (!TimeOnly.TryParseExact(t, ["H:mm", "HH:mm", "H"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var h)) return false;
        hora = h.ToString("HH:mm", CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>"08:00" → 08:00 ("24:00" → 23:59).</summary>
    public static TimeOnly AHora(string hhmm) =>
        hhmm == "24:00" ? new TimeOnly(23, 59) : TimeOnly.ParseExact(hhmm, "HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Panel de una fila de lista.</summary>
    public static PanelContainer Fila(Control contenido)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
        panel.AddChild(contenido);
        return panel;
    }

    public static Label Error()
    {
        var e = Ui.Texto("", "TextoError", true);
        e.Visible = false;
        return e;
    }

    public static (VBoxContainer Contenedor, LineEdit Campo, Label Error) Campo(string etiqueta, string ayuda, string? valor = null)
    {
        var (c, campo, error) = Ui.Campo(etiqueta, ayuda);
        campo.Text = valor ?? "";
        return (c, campo, error);
    }

    public static HFlowContainer Linea(params Control[] hijos)
    {
        var f = new HFlowContainer();
        f.AddThemeConstantOverride("h_separation", 12);
        f.AddThemeConstantOverride("v_separation", 8);
        foreach (var h in hijos)
        {
            if (h is VBoxContainer v) v.CustomMinimumSize = new Vector2(Mathf.Max(v.CustomMinimumSize.X, 150), 0);
            h.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            f.AddChild(h);
        }
        return f;
    }

    // =================================================================
    // Ventanas compartidas
    // =================================================================

    /// <summary>Historial de cambios (valor anterior, nuevo, motivo, quién y cuándo).</summary>
    public static async Task MostrarHistorialAsync(Func<Task<Resultado<IReadOnlyList<HistorialDto>>>> consulta, string titulo)
    {
        var r = await consulta();
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        var col = Ui.Columna(8);
        if (r.Valor!.Count == 0) col.AddChild(Ui.Texto("Sin cambios registrados.", "TextoSecundario"));
        foreach (var h in r.Valor)
        {
            var datos = Ui.Columna(3, Ui.Fila(8, Ui.Texto(NombreAccionHistorial(h.Accion), "Subtitulo"),
                Ui.Texto($"{Ui.Fecha(h.OcurridoEn)} · {h.Usuario ?? "Sistema"}", "TextoSecundario", true)));
            if (h.Antes is { } antes) datos.AddChild(Ui.Texto("Antes: " + Legible(antes), "TextoSecundario", true));
            if (h.Despues is { } despues) datos.AddChild(Ui.Texto("Después: " + Legible(despues), "", true));
            if (h.Motivo is { } motivo) datos.AddChild(Ui.Texto("Motivo: " + motivo, "", true));
            col.AddChild(Fila(datos));
        }
        var m = Modal.Abrir(titulo, col, 620);
        m.AgregarBoton("Cerrar", m.Cerrar);
    }

    /// <summary>{"inicio":"2026-11-03 08:00",...} → "inicio 03/11 08:00 · fin ...".</summary>
    private static string Legible(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var partes = new List<string>();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var valor = p.Value.ValueKind switch
                {
                    System.Text.Json.JsonValueKind.Null => "—",
                    System.Text.Json.JsonValueKind.String => p.Value.GetString() ?? "",
                    _ => p.Value.ToString(),
                };
                if (DateTime.TryParseExact(valor, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    valor = d.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
                partes.Add($"{Nombre(p.Name)} {valor}");
            }
            return string.Join(" · ", partes);
        }
        catch (System.Text.Json.JsonException)
        {
            return json;
        }

        static string Nombre(string clave) => clave switch
        {
            "inicio" => "inicio", "fin" => "fin", "descanso" => "descanso (min)", "estado" => "estado", "entrada" => "entrada",
            "salida" => "salida", "extra" => "min de más", "extraEstado" => "horas de más", "solicitud" => "solicitud #", _ => clave,
        };
    }

    /// <summary>
    /// Editor de disponibilidad: una franja por día (marcar el día y poner desde/hasta).
    /// Devuelve la lista para la API o null si se canceló.
    /// </summary>
    public static Task<List<FranjaPeticion>?> EditarDisponibilidadAsync(string titulo, IReadOnlyList<FranjaDto> actuales)
    {
        var resultado = new TaskCompletionSource<List<FranjaPeticion>?>();
        var col = Ui.Columna(10, Ui.Texto("Marcá los días en que puede trabajar y la franja horaria. Sin ningún día marcado se considera disponible siempre. " +
                                          "Para hasta la medianoche poné 24:00.", "TextoSecundario", true));
        var filas = new List<(CheckBox Dia, LineEdit Desde, LineEdit Hasta)>();
        for (var d = 1; d <= 7; d++)
        {
            var franja = actuales.Where(f => f.DiaSemana == d).OrderBy(f => f.Desde).FirstOrDefault();
            var dia = new CheckBox { Text = DiasLargos[d - 1], ButtonPressed = franja is not null, CustomMinimumSize = new Vector2(130, 0) };
            var desde = new LineEdit { Text = franja?.Desde ?? "08:00", PlaceholderText = "08:00", CustomMinimumSize = new Vector2(90, 44) };
            var hasta = new LineEdit { Text = franja?.Hasta ?? "16:00", PlaceholderText = "16:00", CustomMinimumSize = new Vector2(90, 44) };
            col.AddChild(Ui.Fila(10, dia, desde, Ui.Texto("a"), hasta));
            filas.Add((dia, desde, hasta));
        }
        var error = Error();
        col.AddChild(error);
        var m = Modal.Abrir(titulo, col, 520);
        m.AlCerrar += () => resultado.TrySetResult(null);
        m.AgregarBoton("Cancelar", m.Cerrar, "BotonSecundario");
        m.AgregarBoton("Guardar", () =>
        {
            var lista = new List<FranjaPeticion>();
            for (var i = 0; i < filas.Count; i++)
            {
                var (dia, desde, hasta) = filas[i];
                if (!dia.ButtonPressed) continue;
                if (!LeerHora(desde.Text, out var d) || !LeerHora(hasta.Text, out var h))
                {
                    error.Text = $"Revisá las horas del {DiasLargos[i].ToLowerInvariant()} (por ejemplo 08:00).";
                    error.Visible = true;
                    return;
                }
                lista.Add(new FranjaPeticion(DiaSemana: i + 1, Desde: d, Hasta: h));
            }
            resultado.TrySetResult(lista);
            m.Cerrar();
        });
        return resultado.Task;
    }

    /// <summary>Lee "dd/mm/aaaa" (o "dd/mm", del año actual).</summary>
    public static bool LeerFecha(string texto, out DateOnly fecha)
    {
        fecha = default;
        var t = texto.Trim();
        if (DateOnly.TryParseExact(t, ["d/M/yyyy", "dd/MM/yyyy", "d/M/yy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha)) return true;
        if (DateOnly.TryParseExact(t + "/" + DateTime.Now.Year, ["d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha)) return true;
        return false;
    }

    public static string Fecha(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

}
