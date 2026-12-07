namespace BonBun.Reglas;

/// <summary>Estados de un turno planificado (V016).</summary>
public static class EstadosTurnoTrabajo
{
    public const string Borrador = "BORRADOR";
    public const string Programado = "PROGRAMADO";
    public const string Confirmado = "CONFIRMADO";
    public const string Pendiente = "PENDIENTE";
    public const string Cancelado = "CANCELADO";
    public const string Completado = "COMPLETADO";

    /// <summary>Los que ocupan el horario del empleado (todos menos el cancelado).</summary>
    public static bool Ocupa(string estado) => estado != Cancelado;

    /// <summary>Los que ve el empleado en "Mi jornada" (publicados).</summary>
    public static bool Publicado(string estado) => estado is Programado or Confirmado or Pendiente or Completado;

    /// <summary>Los que todavía se pueden trabajar (registrar entrada).</summary>
    public static bool Trabajable(string estado) => estado is Programado or Confirmado or Pendiente;

    /// <summary>Los que el encargado todavía puede modificar.</summary>
    public static bool Editable(string estado) => estado is Borrador or Programado or Confirmado or Pendiente;
}

public static class TiposSolicitudPersonal
{
    public const string CambioHorario = "CAMBIO_HORARIO";
    public const string DiaLibre = "DIA_LIBRE";
    public const string Reemplazo = "REEMPLAZO";
    public const string CorreccionAsistencia = "CORRECCION_ASISTENCIA";

    public static readonly IReadOnlyList<string> Todos = [CambioHorario, DiaLibre, Reemplazo, CorreccionAsistencia];
}

public static class EstadosSolicitudPersonal
{
    public const string Pendiente = "PENDIENTE";
    public const string Aprobada = "APROBADA";
    public const string Rechazada = "RECHAZADA";
    public const string Cancelada = "CANCELADA";
}

public static class TiposIncidencia
{
    public const string AusenciaJustificada = "AUSENCIA_JUSTIFICADA";
    public const string AusenciaInjustificada = "AUSENCIA_INJUSTIFICADA";
    public const string Tardanza = "TARDANZA";
    public const string SalidaAnticipada = "SALIDA_ANTICIPADA";
    public const string Observacion = "OBSERVACION";

    public static readonly IReadOnlyList<string> Todos = [AusenciaJustificada, AusenciaInjustificada, Tardanza, SalidaAnticipada, Observacion];
    /// <summary>Las que carga a mano el encargado (tardanzas y salidas anticipadas las detecta el sistema).</summary>
    public static readonly IReadOnlyList<string> Manuales = [AusenciaJustificada, AusenciaInjustificada, Observacion];

    public static bool EsAusencia(string tipo) => tipo is AusenciaJustificada or AusenciaInjustificada;
}

public static class EstadosHorasExtra
{
    public const string Pendiente = "PENDIENTE";
    public const string Aprobada = "APROBADA";
    public const string Rechazada = "RECHAZADA";
}

/// <summary>Parámetros configurables (tabla configuracion). Solo producen advertencias.</summary>
public sealed record ParametrosPersonal(
    int ToleranciaTardeMinutos = 5,
    int DescansoEntreTurnosHoras = 12,
    int HorasMaximasDia = 9,
    int HorasMaximasSemana = 48,
    int DescansoMinimoMinutos = 30,
    int EntradaAnticipadaMinutos = 60)
{
    /// <summary>Turnos de más de estas horas deberían tener descanso.</summary>
    public const int HorasParaDescanso = 6;
    /// <summary>Minutos trabajados de más a partir de los que se piden como horas adicionales.</summary>
    public const int MinutosMinimosExtra = 15;
}

/// <summary>Un turno ya existente del mismo empleado (horario local).</summary>
public sealed record TurnoOcupado(long Id, DateTime Inicio, DateTime Fin, int DescansoMinutos, string Sucursal);

/// <summary>Franja disponible del empleado: 1 = lunes ... 7 = domingo.</summary>
public sealed record FranjaDisponible(int DiaSemana, TimeSpan Desde, TimeSpan Hasta);

/// <summary>Cuántas personas de un puesto tiene que haber en una franja (DiaSemana null = todos los días).</summary>
public sealed record RequisitoCobertura(long PuestoId, int? DiaSemana, TimeSpan Desde, TimeSpan Hasta, int Minimo);

/// <summary>Turno de un puesto, para calcular la cobertura.</summary>
public sealed record TurnoDePuesto(long PuestoId, DateTime Inicio, DateTime Fin);

/// <summary>Franja de un día en la que faltan personas de un puesto.</summary>
public sealed record HuecoCobertura(long PuestoId, DateTime Desde, DateTime Hasta, int Faltan);

/// <summary>Resultado de validar un turno: un error impide guardarlo; las advertencias no.</summary>
public sealed record ValidacionTurno(string? Error, IReadOnlyList<string> Advertencias);

/// <summary>
/// Reglas de planificación y asistencia. Todo en hora local de la sucursal.
/// Las reglas laborales (descansos, máximos) son parámetros y generan advertencias:
/// el sistema registra y controla, no reemplaza al convenio ni al asesoramiento laboral.
/// </summary>
public static class ReglasTurnos
{
    public const int DuracionMinimaMinutos = 30;
    public const int DuracionMaximaHoras = 16;

    /// <summary>1 = lunes ... 7 = domingo.</summary>
    public static int DiaSemana(DateOnly fecha) => fecha.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fecha.DayOfWeek;

    public static int DiaSemana(DateTime momento) => DiaSemana(DateOnly.FromDateTime(momento));

    /// <summary>Lunes de la semana de esa fecha.</summary>
    public static DateOnly InicioSemana(DateOnly fecha) => fecha.AddDays(1 - DiaSemana(fecha));

    public static string NombreDia(int diaSemana) => diaSemana switch
    {
        1 => "lunes", 2 => "martes", 3 => "miércoles", 4 => "jueves", 5 => "viernes", 6 => "sábado", _ => "domingo",
    };

    /// <summary>Lee "HH:mm" (también "8", "8:30", "08.30").</summary>
    public static TimeSpan? LeerHora(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim().Replace('.', ':');
        var partes = t.Split(':');
        if (partes.Length is < 1 or > 3 || !int.TryParse(partes[0], out var h)) return null;
        var m = 0;
        if (partes.Length >= 2 && !int.TryParse(partes[1], out m)) return null;
        if (h is < 0 or > 23 || m is < 0 or > 59) return null;
        return new TimeSpan(h, m, 0);
    }

    public static string Hora(TimeSpan t) => $"{(int)t.TotalHours % 24:00}:{t.Minutes:00}";

    /// <summary>Arma el horario: si la hora de fin es menor o igual a la de inicio, termina al día siguiente.</summary>
    public static (DateTime Inicio, DateTime Fin) ArmarHorario(DateOnly fecha, TimeSpan desde, TimeSpan hasta)
    {
        var inicio = fecha.ToDateTime(TimeOnly.MinValue).Add(desde);
        var fin = fecha.ToDateTime(TimeOnly.MinValue).Add(hasta);
        if (fin <= inicio) fin = fin.AddDays(1);
        return (inicio, fin);
    }

    public static bool SeSuperponen(DateTime inicioA, DateTime finA, DateTime inicioB, DateTime finB) =>
        inicioA < finB && inicioB < finA;

    /// <summary>Minutos de trabajo de un turno, sin el descanso.</summary>
    public static int MinutosTrabajo(DateTime inicio, DateTime fin, int descansoMinutos) =>
        Math.Max(0, (int)Math.Round((fin - inicio).TotalMinutes) - Math.Max(0, descansoMinutos));

    /// <summary>
    /// Valida un turno nuevo o modificado contra los demás turnos del mismo empleado.
    /// Superponerse es un error; lo demás son advertencias.
    /// </summary>
    public static ValidacionTurno Validar(
        DateTime inicio, DateTime fin, int descansoMinutos,
        IReadOnlyList<TurnoOcupado> otros,
        IReadOnlyList<FranjaDisponible> disponibilidad,
        decimal? horasSemanalesPrevistas,
        ParametrosPersonal p)
    {
        var duracion = (fin - inicio).TotalMinutes;
        if (duracion < DuracionMinimaMinutos) return new($"El turno tiene que durar al menos {DuracionMinimaMinutos} minutos.", []);
        if (duracion > DuracionMaximaHoras * 60) return new($"Un turno no puede durar más de {DuracionMaximaHoras} horas.", []);
        if (descansoMinutos < 0 || descansoMinutos >= duracion) return new("El descanso tiene que ser menor que el turno.", []);

        var choque = otros.FirstOrDefault(o => SeSuperponen(inicio, fin, o.Inicio, o.Fin));
        if (choque is not null)
            return new($"Se superpone con otro turno del {Fecha(choque.Inicio)} de {Hora(choque.Inicio.TimeOfDay)} a {Hora(choque.Fin.TimeOfDay)} ({choque.Sucursal}).", []);

        var advertencias = new List<string>();
        var trabajo = MinutosTrabajo(inicio, fin, descansoMinutos);

        // Descanso dentro del turno.
        if (duracion > ParametrosPersonal.HorasParaDescanso * 60 && descansoMinutos < p.DescansoMinimoMinutos)
            advertencias.Add($"Turno de más de {ParametrosPersonal.HorasParaDescanso} horas con menos de {p.DescansoMinimoMinutos} minutos de descanso.");

        // Descanso entre turnos.
        var anterior = otros.Where(o => o.Fin <= inicio).OrderByDescending(o => o.Fin).FirstOrDefault();
        if (anterior is not null && (inicio - anterior.Fin).TotalHours < p.DescansoEntreTurnosHoras)
            advertencias.Add($"Solo {Horas((int)(inicio - anterior.Fin).TotalMinutes)} de descanso desde el turno anterior (se sugieren {p.DescansoEntreTurnosHoras} h).");
        var siguiente = otros.Where(o => o.Inicio >= fin).OrderBy(o => o.Inicio).FirstOrDefault();
        if (siguiente is not null && (siguiente.Inicio - fin).TotalHours < p.DescansoEntreTurnosHoras)
            advertencias.Add($"Solo {Horas((int)(siguiente.Inicio - fin).TotalMinutes)} de descanso hasta el turno siguiente (se sugieren {p.DescansoEntreTurnosHoras} h).");

        // Horas del día y de la semana.
        var dia = DateOnly.FromDateTime(inicio);
        var delDia = trabajo + otros.Where(o => DateOnly.FromDateTime(o.Inicio) == dia).Sum(o => MinutosTrabajo(o.Inicio, o.Fin, o.DescansoMinutos));
        if (delDia > p.HorasMaximasDia * 60)
            advertencias.Add($"Suma {Horas(delDia)} el {NombreDia(DiaSemana(dia))} (más de {p.HorasMaximasDia} h).");
        var lunes = InicioSemana(dia);
        var deLaSemana = trabajo + otros
            .Where(o => InicioSemana(DateOnly.FromDateTime(o.Inicio)) == lunes)
            .Sum(o => MinutosTrabajo(o.Inicio, o.Fin, o.DescansoMinutos));
        var limite = horasSemanalesPrevistas is { } previstas ? (int)Math.Round(previstas * 60) : p.HorasMaximasSemana * 60;
        if (deLaSemana > limite)
            advertencias.Add(horasSemanalesPrevistas is not null
                ? $"Suma {Horas(deLaSemana)} en la semana y tiene {Horas(limite)} previstas."
                : $"Suma {Horas(deLaSemana)} en la semana (más de {p.HorasMaximasSemana} h).");

        // Disponibilidad informada.
        if (!EstaDisponible(inicio, fin, disponibilidad))
            advertencias.Add($"Fuera de la disponibilidad que informó para el {NombreDia(DiaSemana(inicio))}.");

        return new(null, advertencias);
    }

    /// <summary>Sin franjas cargadas = disponible siempre. Si el turno pasa la medianoche, se mira cada parte en su día.</summary>
    public static bool EstaDisponible(DateTime inicio, DateTime fin, IReadOnlyList<FranjaDisponible> disponibilidad)
    {
        if (disponibilidad.Count == 0) return true;
        var cursor = inicio;
        while (cursor < fin)
        {
            var finDelDia = cursor.Date.AddDays(1);
            var tramoFin = fin < finDelDia ? fin : finDelDia;
            var desde = cursor.TimeOfDay;
            var hasta = tramoFin == finDelDia ? new TimeSpan(23, 59, 0) : tramoFin.TimeOfDay;
            var dia = DiaSemana(cursor);
            if (!disponibilidad.Any(f => f.DiaSemana == dia && f.Desde <= desde && f.Hasta >= hasta)) return false;
            cursor = tramoFin;
        }
        return true;
    }

    /// <summary>
    /// Franjas de un día en las que hay menos personas de un puesto que las requeridas.
    /// Se revisa de a 15 minutos y se juntan las franjas seguidas con el mismo faltante.
    /// </summary>
    public static IReadOnlyList<HuecoCobertura> Cobertura(DateOnly fecha, IReadOnlyList<RequisitoCobertura> requisitos, IReadOnlyList<TurnoDePuesto> turnos)
    {
        const int paso = 15;
        var dia = DiaSemana(fecha);
        var huecos = new List<HuecoCobertura>();
        foreach (var r in requisitos.Where(r => r.DiaSemana is null || r.DiaSemana == dia))
        {
            var deEstePuesto = turnos.Where(t => t.PuestoId == r.PuestoId).ToList();
            HuecoCobertura? actual = null;
            for (var t = fecha.ToDateTime(TimeOnly.MinValue).Add(r.Desde); t < fecha.ToDateTime(TimeOnly.MinValue).Add(r.Hasta); t = t.AddMinutes(paso))
            {
                var fin = t.AddMinutes(paso);
                var hay = deEstePuesto.Count(x => x.Inicio <= t && x.Fin >= fin);
                var faltan = r.Minimo - hay;
                if (faltan > 0 && actual is not null && actual.Faltan == faltan && actual.Hasta == t)
                {
                    actual = actual with { Hasta = fin };
                    continue;
                }
                if (actual is not null) { huecos.Add(actual); actual = null; }
                if (faltan > 0) actual = new HuecoCobertura(r.PuestoId, t, fin, faltan);
            }
            if (actual is not null) huecos.Add(actual);
        }
        return huecos;
    }

    // =================================================================
    // Asistencia
    // =================================================================

    /// <summary>Minutos entre la hora programada y la real (positivo = después).</summary>
    public static int Diferencia(DateTime programado, DateTime real) => (int)Math.Round((real - programado).TotalMinutes);

    /// <summary>Minutos de tardanza (0 si entró dentro de la tolerancia).</summary>
    public static int MinutosTarde(DateTime inicioProgramado, DateTime entrada, int tolerancia)
    {
        var diferencia = Diferencia(inicioProgramado, entrada);
        return diferencia > tolerancia ? diferencia : 0;
    }

    /// <summary>Minutos que se fue antes (0 si fue dentro de la tolerancia).</summary>
    public static int MinutosAntes(DateTime finProgramado, DateTime salida, int tolerancia)
    {
        var diferencia = Diferencia(salida, finProgramado);
        return diferencia > tolerancia ? diferencia : 0;
    }

    /// <summary>Minutos trabajados: de la entrada a la salida, sin los descansos.</summary>
    public static int MinutosTrabajados(DateTime entrada, DateTime salida, IEnumerable<(DateTime Inicio, DateTime? Fin)> descansos)
    {
        var total = (salida - entrada).TotalMinutes;
        foreach (var (i, f) in descansos)
        {
            var desde = i < entrada ? entrada : i;
            var hasta = f is { } x && x < salida ? x : salida;
            if (hasta > desde) total -= (hasta - desde).TotalMinutes;
        }
        return Math.Max(0, (int)Math.Round(total));
    }

    /// <summary>Minutos de más respecto de lo programado (0 si no llega al mínimo para pedirlos).</summary>
    public static int MinutosExtra(int trabajados, int programados)
    {
        var extra = trabajados - programados;
        return extra >= ParametrosPersonal.MinutosMinimosExtra ? extra : 0;
    }

    /// <summary>"7 h 30 min", "45 min", "8 h".</summary>
    public static string Horas(int minutos)
    {
        var signo = minutos < 0 ? "-" : "";
        minutos = Math.Abs(minutos);
        var h = minutos / 60;
        var m = minutos % 60;
        return signo + (h == 0 ? $"{m} min" : m == 0 ? $"{h} h" : $"{h} h {m} min");
    }

    private static string Fecha(DateTime d) => $"{NombreDia(DiaSemana(d))} {d:dd/MM}";
}
