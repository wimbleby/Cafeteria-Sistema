using System.Globalization;
using System.Text;

namespace BonBun.Control.Servicios;

/// <summary>
/// Planificación del personal: puestos, datos laborales, disponibilidad, cobertura
/// y el calendario semanal de turnos (borrador → publicado → confirmado).
///
/// * Planifica quien tiene "turnos.gestionar", solo en sus sucursales.
/// * Los datos laborales los edita quien tiene "empleados.gestionar"; el costo por hora,
///   además, "personal.costos". Nadie cambia su propio puesto ni sus horas.
/// * Superponer turnos de una persona es un error; lo demás (descansos, horas,
///   disponibilidad, cobertura) son advertencias para quien decide.
/// </summary>
public sealed class ServicioTurnos
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloTurnos repo;
    private readonly HerramientasPersonal h;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;

    // Constructores
    public ServicioTurnos(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloTurnos repo,
        HerramientasPersonal h,
        Auditor auditor,
        ContextoUsuario actor)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repo = repo;
        this.h = h;
        this.auditor = auditor;
        this.actor = actor;
    }

    private bool VeCostos => actor.Tiene(Permisos.PersonalCostos);

    // =================================================================
    // Puestos
    // =================================================================

    public async Task<Resultado<IReadOnlyList<PuestoDto>>> puestos() =>
        (await repo.listarPuestos()).Select(PuestoDe).ToList();

    private static PuestoDto PuestoDe(Puesto p) => new(p.Id, p.Codigo, p.Nombre, p.Descripcion, p.Color, p.Critico, p.Activo, p.RolCodigo);

    public async Task<Resultado<PuestoDto>> guardarPuesto(long? id, PeticionPuesto p)
    {
        var nombre = HerramientasPersonal.LimpiarTexto(p.Nombre, 61);
        var color = p.Color?.Trim();
        var errores = new ErroresValidacion()
            .AgregarSi(nombre is null, "nombre", "Poné un nombre.")
            .AgregarSi(nombre is { Length: > 60 }, "nombre", "Hasta 60 caracteres.")
            .AgregarSi(p.Descripcion is { Length: > 255 }, "descripcion", "Hasta 255 caracteres.")
            .AgregarSi(color is not null && !EsColor(color), "color", "Elegí un color (#RRGGBB).");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var ahora = h.AhoraUtc;
        Puesto puesto;
        if (id is { } existente)
        {
            var encontrado = await repo.obtenerPuesto(existente);
            if (encontrado is null) return Error.NoEncontrado("No existe el puesto.");
            puesto = encontrado;
        }
        else puesto = new Puesto { Codigo = Codigo(nombre!), CreadoEn = ahora };
        puesto.Nombre = nombre!;
        puesto.Descripcion = HerramientasPersonal.LimpiarTexto(p.Descripcion, 255);
        puesto.Color = color ?? puesto.Color;
        puesto.Critico = p.Critico;
        puesto.Activo = p.Activo;
        puesto.ActualizadoEn = ahora;
        try
        {
            if (id is null) puesto.Id = await repo.insertarPuesto(puesto);
            else await repo.actualizarPuesto(puesto);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya hay un puesto con ese nombre.");
        }
        await auditor.registrar(AccionesAuditoria.PuestoGuardado, ResultadosAuditoria.Exito, "puesto", puesto.Id,
            detalle: new { puesto.Nombre, puesto.Critico, puesto.Activo });
        await tx.confirmar();
        return PuestoDe(puesto);
    }

    private static bool EsColor(string c) =>
        c.Length == 7 && c[0] == '#' && c[1..].All(Uri.IsHexDigit);

    private static string Codigo(string nombre)
    {
        var sb = new StringBuilder();
        foreach (var ch in nombre.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : '_');
        }
        var codigo = sb.ToString().Trim('_');
        return (codigo.Length == 0 ? "PUESTO" : codigo[..Math.Min(22, codigo.Length)]) + "_" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    }

    // =================================================================
    // Equipo: datos laborales, disponibilidad y cobertura
    // =================================================================

    public async Task<Resultado<EquipoDto>> equipo(long? sucursalId)
    {
        if (h.SucursalPorDefecto(sucursalId) is not { } id) return Error.NoEncontrado("No tenés sucursales asignadas.");
        var s = await h.sucursal(id);
        if (!s.Exito) return s.Error!;
        var empleados = await repo.listarEmpleados(id);
        var disponibilidad = await repo.listarDisponibilidad(empleados.Select(e => e.Id).ToList());
        var puestos = await repo.listarPuestos();
        var cobertura = await repo.listarCobertura(id);
        var dtos = empleados.Select(e => new EmpleadoEquipoDto(
            e.Id, e.UsuarioId, e.Nombre, e.Legajo, e.EstadoLaboral, e.UsuarioActivo, e.PuestoId, e.Puesto, e.HorasSemanales,
            VeCostos ? e.CostoHora : null, e.NotasLaborales, e.FechaIngreso is { } f ? DateOnly.FromDateTime(f) : null,
            disponibilidad.Where(d => d.EmpleadoId == e.Id).Select(HerramientasPersonal.Franja).ToList())).ToList();
        return new EquipoDto(id, dtos, puestos.Select(PuestoDe).ToList(),
            cobertura.Select(c => Cobertura(c, puestos)).ToList(),
            VeCostos, actor.Tiene(Permisos.EmpleadosGestionar), actor.Tiene(Permisos.TurnosGestionar));
    }

    private static CoberturaDto Cobertura(CoberturaPuesto c, IReadOnlyList<Puesto> puestos) => new(
        c.Id, c.PuestoId, puestos.FirstOrDefault(p => p.Id == c.PuestoId)?.Nombre ?? "", c.DiaSemana,
        ReglasTurnos.Hora(c.Desde), c.Hasta >= new TimeSpan(23, 59, 0) ? "24:00" : ReglasTurnos.Hora(c.Hasta), c.Minimo);

    /// <summary>El empleado, si es de alguna sucursal de quien gestiona.</summary>
    private async Task<Resultado<EmpleadoLaboral>> empleadoVisible(long empleadoId)
    {
        var e = await repo.obtenerEmpleado(empleadoId);
        if (e is null) return Error.NoEncontrado("No existe el empleado.");
        var suyas = await repo.sucursalesDeEmpleado(empleadoId);
        if (!suyas.Any(h.AccedeSucursal)) return Error.NoEncontrado("No existe el empleado.");
        return e;
    }

    public async Task<Resultado<EmpleadoEquipoDto>> guardarDatosLaborales(long empleadoId, PeticionDatosLaborales p)
    {
        var errores = new ErroresValidacion()
            .AgregarSi(p.HorasSemanales is { } hs && (hs <= 0 || hs > 72), "horasSemanales", "Entre 1 y 72 horas por semana.")
            .AgregarSi(p.CostoHora is < 0, "costoHora", "El costo no puede ser negativo.")
            .AgregarSi(p.NotasLaborales is { Length: > 500 }, "notasLaborales", "Hasta 500 caracteres.");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await empleadoVisible(empleadoId);
        if (!r.Exito) return r.Error!;
        var e = r.Valor!;
        if (await h.esPropio(empleadoId))
            return Error.Prohibido("No podés cambiar tu propio puesto ni tus datos laborales.");
        if (p.PuestoId is { } puestoId && await repo.obtenerPuesto(puestoId) is not { Activo: true })
            return Error.Validacion(new ErroresValidacion().Agregar("puestoId", "Elegí un puesto activo."));
        // Sin permiso de costos, el costo queda como estaba (ni se ve ni se cambia).
        var costo = VeCostos ? p.CostoHora : e.CostoHora;
        await repo.actualizarDatosLaborales(empleadoId, p.PuestoId, p.HorasSemanales, costo, HerramientasPersonal.LimpiarTexto(p.NotasLaborales, 500), h.AhoraUtc);
        await auditor.registrar(AccionesAuditoria.DatosLaboralesActualizados, ResultadosAuditoria.Exito, "empleado", empleadoId,
            detalle: new
            {
                puestoAntes = e.PuestoId, puesto = p.PuestoId, horasAntes = e.HorasSemanales, horas = p.HorasSemanales,
                costoCambio = VeCostos && e.CostoHora != p.CostoHora,
            });
        await tx.confirmar();
        var actualizado = (await repo.obtenerEmpleado(empleadoId))!;
        var franjas = await repo.listarDisponibilidad([empleadoId]);
        return Equipo(actualizado, franjas);
    }

    private EmpleadoEquipoDto Equipo(EmpleadoLaboral e, IReadOnlyList<Disponibilidad> franjas) => new(
        e.Id, e.UsuarioId, e.Nombre, e.Legajo, e.EstadoLaboral, e.UsuarioActivo, e.PuestoId, e.Puesto, e.HorasSemanales,
        VeCostos ? e.CostoHora : null, e.NotasLaborales, e.FechaIngreso is { } f ? DateOnly.FromDateTime(f) : null,
        franjas.Select(HerramientasPersonal.Franja).ToList());

    public async Task<Resultado<IReadOnlyList<FranjaDto>>> guardarDisponibilidad(long empleadoId, PeticionFranjas p)
    {
        var (franjas, errores) = HerramientasPersonal.ValidarFranjas(p.Franjas);
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await empleadoVisible(empleadoId);
        if (!r.Exito) return r.Error!;
        await repo.reemplazarDisponibilidad(empleadoId, franjas, h.AhoraUtc);
        await auditor.registrar(AccionesAuditoria.DisponibilidadActualizada, ResultadosAuditoria.Exito, "empleado", empleadoId,
            detalle: new { franjas = franjas.Count });
        await tx.confirmar();
        return franjas.Select(HerramientasPersonal.Franja).ToList();
    }

    public async Task<Resultado<IReadOnlyList<CoberturaDto>>> guardarCobertura(long sucursalId, PeticionCobertura p)
    {
        var errores = new ErroresValidacion();
        var requisitos = new List<CoberturaPuesto>();
        var puestos = await repo.listarPuestos();
        if (p.Requisitos is { Count: > 60 }) errores.Agregar("requisitos", "Hasta 60 requisitos.");
        foreach (var r in p.Requisitos ?? [])
        {
            var desde = ReglasTurnos.LeerHora(r.Desde);
            var hasta = r.Hasta?.Trim() is "24:00" or "00:00" ? new TimeSpan(23, 59, 0) : ReglasTurnos.LeerHora(r.Hasta);
            if (puestos.All(x => x.Id != r.PuestoId)) { errores.Agregar("requisitos", "Elegí un puesto."); continue; }
            if (r.DiaSemana is < 1 or > 7) { errores.Agregar("requisitos", "Día inválido."); continue; }
            if (desde is null || hasta is null || hasta <= desde) { errores.Agregar("requisitos", "Revisá las horas (HH:mm; la de fin mayor que la de inicio)."); continue; }
            if (r.Minimo is < 1 or > 20) { errores.Agregar("requisitos", "Entre 1 y 20 personas."); continue; }
            requisitos.Add(new CoberturaPuesto { SucursalId = sucursalId, PuestoId = r.PuestoId, DiaSemana = r.DiaSemana, Desde = desde.Value, Hasta = hasta.Value, Minimo = r.Minimo });
        }
        if (errores.HayErrores) return Error.Validacion(errores);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var s = await h.sucursal(sucursalId);
        if (!s.Exito) return s.Error!;
        await repo.reemplazarCobertura(sucursalId, requisitos);
        await auditor.registrar(AccionesAuditoria.CoberturaActualizada, ResultadosAuditoria.Exito, "sucursal", sucursalId,
            detalle: new { requisitos = requisitos.Count }, sucursalId: sucursalId);
        await tx.confirmar();
        return (await repo.listarCobertura(sucursalId)).Select(c => Cobertura(c, puestos)).ToList();
    }

    // =================================================================
    // Semana
    // =================================================================

    public async Task<Resultado<SemanaDto>> semana(long? sucursalId, DateOnly? desde)
    {
        if (h.SucursalPorDefecto(sucursalId) is not { } id) return Error.NoEncontrado("No tenés sucursales asignadas.");
        var s = await h.sucursal(id);
        if (!s.Exito) return s.Error!;
        var lunes = ReglasTurnos.InicioSemana(desde ?? h.Hoy);
        var inicio = lunes.ToDateTime(TimeOnly.MinValue);
        var fin = lunes.AddDays(7).ToDateTime(TimeOnly.MinValue);
        var p = await h.parametros();

        var empleados = await repo.listarEmpleados(id);
        var disponibilidad = await repo.listarDisponibilidad(empleados.Select(e => e.Id).ToList());
        var turnos = await repo.listarTurnos(id, null, inicio, fin);
        // Para las advertencias: los turnos de esas personas en todas las sucursales, con un margen.
        var idsEmpleados = empleados.Select(e => e.Id).Concat(turnos.Select(t => t.EmpleadoId)).ToHashSet();
        var todos = (await repo.listarTurnos(null, null, inicio.AddDays(-2), fin.AddDays(2)))
            .Where(t => idsEmpleados.Contains(t.EmpleadoId) && EstadosTurnoTrabajo.Ocupa(t.Estado)).ToList();
        var asistencias = await repo.asistenciasDeTurnos(turnos.Select(t => t.Id).ToList());
        var descansos = await repo.listarDescansos(asistencias.Select(a => a.Id).ToList());

        var dtos = turnos.Select(t =>
        {
            IReadOnlyList<string> advertencias = [];
            if (EstadosTurnoTrabajo.Editable(t.Estado))
            {
                var empleado = empleados.FirstOrDefault(e => e.Id == t.EmpleadoId);
                var v = ReglasTurnos.Validar(t.Inicio, t.Fin, t.DescansoMinutos,
                    todos.Where(o => o.EmpleadoId == t.EmpleadoId && o.Id != t.Id)
                        .Select(o => new TurnoOcupado(o.Id, o.Inicio, o.Fin, o.DescansoMinutos, o.Sucursal ?? "")).ToList(),
                    disponibilidad.Where(d => d.EmpleadoId == t.EmpleadoId).Select(HerramientasPersonal.ParaReglas).ToList(),
                    empleado?.HorasSemanales, p);
                advertencias = v.Error is { } error ? [error, .. v.Advertencias] : v.Advertencias;
                if (empleado is null) advertencias = [.. advertencias, "Ya no está asignado a esta sucursal."];
                else if (empleado.EstadoLaboral != EstadosLaborales.Activo || !empleado.UsuarioActivo)
                    advertencias = [.. advertencias, empleado.EstadoLaboral == EstadosLaborales.Licencia ? "Está de licencia." : "No está activo."];
            }
            return HerramientasPersonal.Turno(t, advertencias, HerramientasPersonal.Resumen(asistencias.FirstOrDefault(a => a.TurnoId == t.Id), t, descansos));
        }).ToList();

        // Cobertura de puestos, día por día.
        var puestos = await repo.listarPuestos();
        var requisitos = (await repo.listarCobertura(id))
            .Select(c => new RequisitoCobertura(c.PuestoId, c.DiaSemana, c.Desde, c.Hasta, c.Minimo)).ToList();
        var activos = turnos.Where(t => EstadosTurnoTrabajo.Ocupa(t.Estado)).Select(t => new TurnoDePuesto(t.PuestoId, t.Inicio, t.Fin)).ToList();
        var huecos = new List<HuecoDto>();
        for (var d = 0; d < 7; d++)
        {
            var fecha = lunes.AddDays(d);
            foreach (var hueco in ReglasTurnos.Cobertura(fecha, requisitos, activos))
                huecos.Add(new HuecoDto(hueco.PuestoId, puestos.FirstOrDefault(x => x.Id == hueco.PuestoId)?.Nombre ?? "", fecha,
                    hueco.Desde.ToString("HH:mm"), hueco.Hasta.TimeOfDay == TimeSpan.Zero ? "24:00" : hueco.Hasta.ToString("HH:mm"), hueco.Faltan));
        }

        var empleadosDto = empleados
            .Where(e => (e.EstadoLaboral != EstadosLaborales.Baja && e.UsuarioActivo) || turnos.Any(t => t.EmpleadoId == e.Id))
            .Select(e => new EmpleadoSemanaDto(e.Id, e.Nombre, e.EstadoLaboral, e.PuestoId, e.Puesto, e.HorasSemanales,
                turnos.Where(t => t.EmpleadoId == e.Id && EstadosTurnoTrabajo.Ocupa(t.Estado)).Sum(t => ReglasTurnos.MinutosTrabajo(t.Inicio, t.Fin, t.DescansoMinutos)),
                disponibilidad.Where(d => d.EmpleadoId == e.Id).Select(HerramientasPersonal.Franja).ToList()))
            .ToList();

        decimal? costo = null;
        if (VeCostos)
            costo = Math.Round(turnos.Where(t => EstadosTurnoTrabajo.Ocupa(t.Estado))
                .Sum(t => (empleados.FirstOrDefault(e => e.Id == t.EmpleadoId)?.CostoHora ?? 0m) * ReglasTurnos.MinutosTrabajo(t.Inicio, t.Fin, t.DescansoMinutos) / 60m), 2);

        var pendientes = (await repo.listarSolicitudes(id, null, EstadosSolicitudPersonal.Pendiente, 200)).Count;
        return new SemanaDto(id, s.Valor!.Nombre, lunes, lunes.AddDays(6), empleadosDto, dtos, huecos,
            puestos.Where(x => x.Activo).Select(PuestoDe).ToList(),
            turnos.Count(t => t.Estado == EstadosTurnoTrabajo.Borrador),
            turnos.Count(t => t.Estado == EstadosTurnoTrabajo.Programado),
            pendientes, costo);
    }

    // =================================================================
    // Turnos
    // =================================================================

    /// <summary>Valida la petición y arma el horario. Devuelve error de validación o los datos listos.</summary>
    private async Task<Resultado<(EmpleadoLaboral Empleado, long PuestoId, DateTime Inicio, DateTime Fin)>> validarPeticion(PeticionTurno p)
    {
        var desde = ReglasTurnos.LeerHora(p.Desde);
        var hasta = ReglasTurnos.LeerHora(p.Hasta);
        var errores = new ErroresValidacion()
            .AgregarSi(p.Fecha is null, "fecha", "Elegí el día.")
            .AgregarSi(desde is null, "desde", "Hora de inicio (HH:mm).")
            .AgregarSi(hasta is null, "hasta", "Hora de fin (HH:mm).")
            .AgregarSi(p.DescansoMinutos is < 0 or > 240, "descansoMinutos", "Entre 0 y 240 minutos.")
            .AgregarSi(p.Observaciones is { Length: > 255 }, "observaciones", "Hasta 255 caracteres.");
        if (errores.HayErrores) return Error.Validacion(errores);
        var s = await h.sucursal(p.SucursalId);
        if (!s.Exito) return s.Error!;
        var e = await h.empleadoDeSucursal(p.EmpleadoId, p.SucursalId);
        if (!e.Exito) return Error.Validacion(new ErroresValidacion().Agregar("empleadoId", e.Error!.Mensaje));
        if (e.Valor!.EstadoLaboral == EstadosLaborales.Baja || !e.Valor.UsuarioActivo)
            return Error.Validacion(new ErroresValidacion().Agregar("empleadoId", "Ese empleado no está activo."));
        var puestoId = p.PuestoId ?? e.Valor.PuestoId;
        if (puestoId is null || await repo.obtenerPuesto(puestoId.Value) is not { Activo: true })
            return Error.Validacion(new ErroresValidacion().Agregar("puestoId", "Elegí un puesto."));
        var (inicio, fin) = ReglasTurnos.ArmarHorario(p.Fecha!.Value, desde!.Value, hasta!.Value);
        return (e.Valor, puestoId.Value, inicio, fin);
    }

    public async Task<Resultado<TurnoTrabajoDto>> crearTurno(PeticionTurno p)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await validarPeticion(p);
        if (!r.Exito) return r.Error!;
        var (empleado, puestoId, inicio, fin) = r.Valor;
        if (DateOnly.FromDateTime(inicio) < h.Hoy.AddDays(-1))
            return Error.Validacion(new ErroresValidacion().Agregar("fecha", "No se pueden cargar turnos de días que ya pasaron."));
        var v = await h.validarHorario(empleado.Id, inicio, fin, p.DescansoMinutos, null, empleado.HorasSemanales);
        if (v.Error is { } error) return Error.Conflicto(error);

        var ahora = h.AhoraUtc;
        var turno = new TurnoTrabajo
        {
            EmpleadoId = empleado.Id, SucursalId = p.SucursalId, PuestoId = puestoId, Fecha = inicio.Date, Inicio = inicio, Fin = fin,
            DescansoMinutos = p.DescansoMinutos, Estado = EstadosTurnoTrabajo.Borrador,
            Observaciones = HerramientasPersonal.LimpiarTexto(p.Observaciones, 255), Extraordinario = p.Extraordinario,
            CreadoEn = ahora, CreadoPorId = actor.UsuarioId, ActualizadoEn = ahora, ActualizadoPorId = actor.UsuarioId,
        };
        turno.Id = await repo.insertarTurno(turno);
        var guardado = (await repo.obtenerTurno(turno.Id))!;
        await h.historial("TURNO", turno.Id, empleado.Id, "CREADO", null, HerramientasPersonal.Foto(guardado), null);
        await auditor.registrar(AccionesAuditoria.TurnoCreado, ResultadosAuditoria.Exito, "turno", turno.Id,
            detalle: new { empleado = empleado.Id, inicio, fin }, sucursalId: p.SucursalId);
        await tx.confirmar();
        return HerramientasPersonal.Turno(guardado, v.Advertencias, null);
    }

    public async Task<Resultado<TurnoTrabajoDto>> modificarTurno(long id, PeticionTurno p)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var t = await repo.obtenerTurno(id, bloquear: true);
        if (t is null || !h.AccedeSucursal(t.SucursalId)) return Error.NoEncontrado("No existe el turno.");
        if (!EstadosTurnoTrabajo.Editable(t.Estado)) return Error.Conflicto("Ese turno ya no se puede modificar.");
        if (await repo.asistenciaDeTurno(id) is not null) return Error.Conflicto("Ya tiene asistencia registrada: corregí la asistencia en su lugar.");
        if (t.Estado == EstadosTurnoTrabajo.Pendiente) return Error.Conflicto("Tiene una solicitud pendiente: resolvela primero.");
        var r = await validarPeticion(p);
        if (!r.Exito) return r.Error!;
        var (empleado, puestoId, inicio, fin) = r.Valor;
        var publicado = t.Estado != EstadosTurnoTrabajo.Borrador;
        var motivo = HerramientasPersonal.LimpiarTexto(p.Motivo, 255);
        if (publicado && motivo is null)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "El turno ya está publicado: contá el motivo del cambio."));
        var v = await h.validarHorario(empleado.Id, inicio, fin, p.DescansoMinutos, id, empleado.HorasSemanales);
        if (v.Error is { } error) return Error.Conflicto(error);

        var antes = HerramientasPersonal.Foto(t);
        t.EmpleadoId = empleado.Id;
        t.SucursalId = p.SucursalId;
        t.PuestoId = puestoId;
        t.Fecha = inicio.Date;
        t.Inicio = inicio;
        t.Fin = fin;
        t.DescansoMinutos = p.DescansoMinutos;
        t.Observaciones = HerramientasPersonal.LimpiarTexto(p.Observaciones, 255);
        t.Extraordinario = p.Extraordinario;
        t.ActualizadoEn = h.AhoraUtc;
        t.ActualizadoPorId = actor.UsuarioId;
        await repo.actualizarTurno(t);
        var guardado = (await repo.obtenerTurno(id))!;
        await h.historial("TURNO", id, empleado.Id, "MODIFICADO", antes, HerramientasPersonal.Foto(guardado), motivo);
        await auditor.registrar(AccionesAuditoria.TurnoModificado, ResultadosAuditoria.Exito, "turno", id,
            motivo: motivo, detalle: new { inicio, fin, empleado = empleado.Id }, sucursalId: t.SucursalId);
        await tx.confirmar();
        return HerramientasPersonal.Turno(guardado, v.Advertencias, null);
    }

    public async Task<Resultado<TurnoTrabajoDto>> cancelarTurno(long id, string? motivo)
    {
        motivo = HerramientasPersonal.LimpiarTexto(motivo, 255);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var t = await repo.obtenerTurno(id, bloquear: true);
        if (t is null || !h.AccedeSucursal(t.SucursalId)) return Error.NoEncontrado("No existe el turno.");
        if (!EstadosTurnoTrabajo.Editable(t.Estado)) return Error.Conflicto("Ese turno ya no se puede cancelar.");
        if (await repo.asistenciaDeTurno(id) is not null) return Error.Conflicto("Ya tiene asistencia registrada.");
        if (t.Estado != EstadosTurnoTrabajo.Borrador && motivo is null)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Contá por qué se cancela."));
        var antes = HerramientasPersonal.Foto(t);
        t.EstadoAnterior = null;
        t.Estado = EstadosTurnoTrabajo.Cancelado;
        t.ActualizadoEn = h.AhoraUtc;
        t.ActualizadoPorId = actor.UsuarioId;
        await repo.actualizarTurno(t);
        await rechazarPendientes(t, "El turno se canceló.");
        await h.historial("TURNO", id, t.EmpleadoId, "CANCELADO", antes, HerramientasPersonal.Foto(t), motivo);
        await auditor.registrar(AccionesAuditoria.TurnoCancelado, ResultadosAuditoria.Exito, "turno", id, motivo: motivo, sucursalId: t.SucursalId);
        await tx.confirmar();
        return HerramientasPersonal.Turno(t, [], null);
    }

    /// <summary>Las solicitudes pendientes de un turno que deja de existir se cierran solas.</summary>
    private async Task rechazarPendientes(TurnoTrabajo t, string respuesta)
    {
        foreach (var s in await repo.listarSolicitudes(null, t.EmpleadoId, EstadosSolicitudPersonal.Pendiente, 50))
        {
            if (s.TurnoId != t.Id) continue;
            s.Estado = EstadosSolicitudPersonal.Rechazada;
            s.Respuesta = respuesta;
            s.ResueltaPorId = actor.UsuarioId;
            s.ResueltaEn = h.AhoraUtc;
            await repo.actualizarSolicitud(s);
        }
    }

    public async Task<Resultado<IReadOnlyList<HistorialDto>>> historialTurno(long id)
    {
        var t = await repo.obtenerTurno(id);
        if (t is null || !h.AccedeSucursal(t.SucursalId)) return Error.NoEncontrado("No existe el turno.");
        var lista = await repo.listarHistorial("TURNO", id);
        return lista.Select(x => new HistorialDto(x.Accion, x.Antes, x.Despues, x.Motivo, x.Usuario, x.OcurridoEn)).ToList();
    }

    // =================================================================
    // Acciones sobre la semana
    // =================================================================

    /// <summary>Copia los turnos de una semana a otra como borrador (salteando los que chocarían).</summary>
    public async Task<Resultado<ResultadoSemanaDto>> duplicarSemana(PeticionDuplicarSemana p)
    {
        var origen = ReglasTurnos.InicioSemana(p.Desde);
        var destino = ReglasTurnos.InicioSemana(p.Hacia);
        if (origen == destino) return Error.Validacion(new ErroresValidacion().Agregar("hacia", "Elegí otra semana."));
        if (destino < ReglasTurnos.InicioSemana(h.Hoy)) return Error.Validacion(new ErroresValidacion().Agregar("hacia", "No se puede copiar a una semana que ya pasó."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var s = await h.sucursal(p.SucursalId);
        if (!s.Exito) return s.Error!;
        var turnos = (await repo.listarTurnos(p.SucursalId, null, origen.ToDateTime(TimeOnly.MinValue), origen.AddDays(7).ToDateTime(TimeOnly.MinValue)))
            .Where(t => EstadosTurnoTrabajo.Ocupa(t.Estado)).ToList();
        var dias = destino.DayNumber - origen.DayNumber;
        var copiados = 0;
        var detalle = new List<string>();
        var ahora = h.AhoraUtc;
        var empleados = await repo.listarEmpleados(p.SucursalId);
        foreach (var t in turnos)
        {
            var empleado = empleados.FirstOrDefault(e => e.Id == t.EmpleadoId);
            var inicio = t.Inicio.AddDays(dias);
            var fin = t.Fin.AddDays(dias);
            if (empleado is null || empleado.EstadoLaboral == EstadosLaborales.Baja || !empleado.UsuarioActivo)
            {
                detalle.Add($"{t.Empleado}: ya no está activo en la sucursal.");
                continue;
            }
            var choques = await repo.turnosDelEmpleado(t.EmpleadoId, inicio, fin);
            if (choques.Count > 0)
            {
                detalle.Add($"{t.Empleado}: ya tiene un turno el {ReglasTurnos.NombreDia(ReglasTurnos.DiaSemana(inicio))} {inicio:dd/MM} a esa hora.");
                continue;
            }
            var nuevo = new TurnoTrabajo
            {
                EmpleadoId = t.EmpleadoId, SucursalId = t.SucursalId, PuestoId = t.PuestoId, Fecha = inicio.Date, Inicio = inicio, Fin = fin,
                DescansoMinutos = t.DescansoMinutos, Estado = EstadosTurnoTrabajo.Borrador, Observaciones = t.Observaciones, Extraordinario = false,
                CreadoEn = ahora, CreadoPorId = actor.UsuarioId, ActualizadoEn = ahora, ActualizadoPorId = actor.UsuarioId,
            };
            nuevo.Id = await repo.insertarTurno(nuevo);
            await h.historial("TURNO", nuevo.Id, t.EmpleadoId, "COPIADO", null, HerramientasPersonal.Foto(nuevo), $"Copiado del turno #{t.Id}");
            copiados++;
        }
        await auditor.registrar(AccionesAuditoria.SemanaDuplicada, ResultadosAuditoria.Exito, "sucursal", p.SucursalId,
            detalle: new { origen, destino, copiados, omitidos = detalle.Count }, sucursalId: p.SucursalId);
        await tx.confirmar();
        return new ResultadoSemanaDto(copiados, detalle.Count, detalle);
    }

    /// <summary>Publica los borradores de la semana (los empleados pasan a verlos).</summary>
    public Task<Resultado<ResultadoSemanaDto>> publicarSemana(PeticionSemana p) =>
        cambiarEstadoSemana(p, EstadosTurnoTrabajo.Borrador, EstadosTurnoTrabajo.Programado, "PUBLICADO", AccionesAuditoria.SemanaPublicada);

    /// <summary>Confirma los turnos publicados de la semana.</summary>
    public Task<Resultado<ResultadoSemanaDto>> confirmarSemana(PeticionSemana p) =>
        cambiarEstadoSemana(p, EstadosTurnoTrabajo.Programado, EstadosTurnoTrabajo.Confirmado, "CONFIRMADO", AccionesAuditoria.SemanaConfirmada);

    private async Task<Resultado<ResultadoSemanaDto>> cambiarEstadoSemana(PeticionSemana p, string de, string a, string accion, string auditoria)
    {
        var lunes = ReglasTurnos.InicioSemana(p.Desde);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var s = await h.sucursal(p.SucursalId);
        if (!s.Exito) return s.Error!;
        var turnos = (await repo.listarTurnos(p.SucursalId, null, lunes.ToDateTime(TimeOnly.MinValue), lunes.AddDays(7).ToDateTime(TimeOnly.MinValue)))
            .Where(t => t.Estado == de).ToList();
        var omitidos = new List<string>();
        var cambiados = 0;
        foreach (var t in turnos)
        {
            // Al publicar se vuelve a revisar que no se superponga (pudo cambiar algo en otra sucursal).
            if (a == EstadosTurnoTrabajo.Programado)
            {
                var choques = await repo.turnosDelEmpleado(t.EmpleadoId, t.Inicio, t.Fin, t.Id);
                if (choques.Any(c => c.Estado != EstadosTurnoTrabajo.Borrador))
                {
                    omitidos.Add($"{t.Empleado} ({HerramientasPersonal.DescribirTurno(t)}): se superpone con otro turno publicado.");
                    continue;
                }
            }
            t.Estado = a;
            t.ActualizadoEn = h.AhoraUtc;
            t.ActualizadoPorId = actor.UsuarioId;
            await repo.actualizarTurno(t);
            await h.historial("TURNO", t.Id, t.EmpleadoId, accion, new { estado = de }, new { estado = a }, null);
            cambiados++;
        }
        await auditor.registrar(auditoria, ResultadosAuditoria.Exito, "sucursal", p.SucursalId,
            detalle: new { semana = lunes, turnos = cambiados, omitidos = omitidos.Count }, sucursalId: p.SucursalId);
        await tx.confirmar();
        return new ResultadoSemanaDto(cambiados, omitidos.Count, omitidos);
    }
}
