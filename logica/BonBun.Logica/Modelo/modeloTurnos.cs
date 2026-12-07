
namespace BonBun.Modelo;

/// <summary>Personal: puestos, turnos, asistencia, solicitudes e historial (V016).</summary>
public sealed class modeloTurnos : modeloBase
{
    private static string Bloqueo(bool bloquear) => bloquear ? " FOR UPDATE" : "";

    // =================================================================
    // Puestos
    // =================================================================

    private const string ColumnasPuesto = "id, codigo, rol_codigo, nombre, descripcion, color, critico, activo, creado_en, actualizado_en";

    public Task<IReadOnlyList<Puesto>> listarPuestos() =>
        consultar<Puesto>($"SELECT {ColumnasPuesto} FROM puesto ORDER BY activo DESC, nombre");

    public Task<Puesto?> obtenerPuesto(long id) =>
        consultarUno<Puesto>($"SELECT {ColumnasPuesto} FROM puesto WHERE id = @id", new { id });

    public Task<long> insertarPuesto(Puesto p) => insertar(
        """
        INSERT INTO puesto (codigo, rol_codigo, nombre, descripcion, color, critico, activo, creado_en, actualizado_en)
        VALUES (@Codigo, @RolCodigo, @Nombre, @Descripcion, @Color, @Critico, @Activo, @CreadoEn, @ActualizadoEn)
        """, p);

    public Task actualizarPuesto(Puesto p) => ejecutar(
        """
        UPDATE puesto SET nombre = @Nombre, descripcion = @Descripcion, color = @Color, critico = @Critico,
               activo = @Activo, actualizado_en = @ActualizadoEn
        WHERE id = @Id
        """, p);

    // =================================================================
    // Empleados
    // =================================================================

    private const string SelectEmpleado =
        """
        SELECT e.id, e.usuario_id, CONCAT(u.nombre, ' ', u.apellido) AS nombre, e.legajo, e.estado_laboral,
               u.activo AS usuario_activo, e.puesto_id, p.nombre AS puesto, e.horas_semanales, e.costo_hora,
               e.notas_laborales, e.fecha_ingreso,
               (SELECT es.sucursal_id FROM empleado_sucursal es WHERE es.empleado_id = e.id
                ORDER BY es.es_principal DESC, es.sucursal_id LIMIT 1) AS sucursal_id
        FROM empleado e
        JOIN usuario u ON u.id = e.usuario_id
        LEFT JOIN puesto p ON p.id = e.puesto_id
        """;

    public Task<IReadOnlyList<EmpleadoLaboral>> listarEmpleados(long sucursalId) => consultar<EmpleadoLaboral>(
        $"""
        {SelectEmpleado}
        WHERE EXISTS (SELECT 1 FROM empleado_sucursal es WHERE es.empleado_id = e.id AND es.sucursal_id = @sucursalId)
        ORDER BY u.activo DESC, FIELD(e.estado_laboral, 'ACTIVO', 'LICENCIA', 'BAJA'), u.nombre, u.apellido
        """, new { sucursalId });

    public Task<EmpleadoLaboral?> obtenerEmpleado(long empleadoId) =>
        consultarUno<EmpleadoLaboral>($"{SelectEmpleado} WHERE e.id = @empleadoId", new { empleadoId });

    public Task<EmpleadoLaboral?> empleadoDeUsuario(long usuarioId) =>
        consultarUno<EmpleadoLaboral>($"{SelectEmpleado} WHERE e.usuario_id = @usuarioId", new { usuarioId });

    public Task<IReadOnlyList<long>> sucursalesDeEmpleado(long empleadoId) =>
        consultar<long>("SELECT sucursal_id FROM empleado_sucursal WHERE empleado_id = @empleadoId", new { empleadoId });

    private sealed class RolPrincipal
    {
        public string Codigo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Descripcion { get; set; }
    }

    public async Task asignarPuestoSegunRoles(long usuarioId, DateTime ahora)
    {
        var e = await consultarUno<(long Id, long? PuestoId, string? RolDelPuesto)>(
            """
            SELECT e.id, e.puesto_id, p.rol_codigo
            FROM empleado e LEFT JOIN puesto p ON p.id = e.puesto_id
            WHERE e.usuario_id = @usuarioId
            """, new { usuarioId });
        if (e.Id == 0) return;
        var roles = await consultar<RolPrincipal>(
            """
            SELECT r.codigo, r.nombre, r.descripcion
            FROM usuario_rol ur JOIN rol r ON r.id = ur.rol_id
            WHERE ur.usuario_id = @usuarioId AND r.tipo_cuenta = 'EMPLEADO'
            ORDER BY FIELD(r.codigo, 'SUPERADMIN', 'ADMIN', 'GERENTE', 'ENCARGADO', 'BARISTA', 'CAJERO', 'MOZO', 'COCINERO') = 0,
                     FIELD(r.codigo, 'SUPERADMIN', 'ADMIN', 'GERENTE', 'ENCARGADO', 'BARISTA', 'CAJERO', 'MOZO', 'COCINERO'), r.id
            """, new { usuarioId });
        // Tiene puesto elegido a mano, o el de un rol que sigue teniendo: no se toca.
        if (e.PuestoId is not null && (e.RolDelPuesto is null || roles.Any(r => r.Codigo == e.RolDelPuesto))) return;
        if (roles.Count == 0) return;
        var rol = roles[0];
        var puestoId = await consultarUno<long?>("SELECT id FROM puesto WHERE rol_codigo = @Codigo", new { rol.Codigo });
        if (puestoId is null)
        {
            // Un puesto con el mismo nombre y sin rol se asocia; si no, se crea.
            puestoId = await consultarUno<long?>("SELECT id FROM puesto WHERE nombre = @Nombre AND rol_codigo IS NULL", new { rol.Nombre });
            if (puestoId is { } existente)
                await ejecutar("UPDATE puesto SET rol_codigo = @Codigo, actualizado_en = @ahora WHERE id = @existente", new { rol.Codigo, ahora, existente });
            else
            {
                var codigo = rol.Codigo.Length > 30 ? rol.Codigo[..30] : rol.Codigo;
                if (await escalar<long>("SELECT COUNT(*) FROM puesto WHERE codigo = @codigo", new { codigo }) > 0)
                    codigo = (codigo.Length > 23 ? codigo[..23] : codigo) + "_" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
                var nombre = rol.Nombre.Length > 60 ? rol.Nombre[..60] : rol.Nombre;
                if (await escalar<long>("SELECT COUNT(*) FROM puesto WHERE nombre = @nombre", new { nombre }) > 0)
                    nombre = (nombre.Length > 50 ? nombre[..50] : nombre) + " (rol)";
                puestoId = await insertarPuesto(new Puesto
                {
                    Codigo = codigo, RolCodigo = rol.Codigo, Nombre = nombre, Descripcion = rol.Descripcion,
                    Color = "#8E6C88", CreadoEn = ahora, ActualizadoEn = ahora,
                });
            }
        }
        await ejecutar("UPDATE empleado SET puesto_id = @puestoId, actualizado_en = @ahora WHERE id = @Id", new { puestoId, ahora, e.Id });
    }

    public Task actualizarDatosLaborales(long empleadoId, long? puestoId, decimal? horasSemanales, decimal? costoHora, string? notas, DateTime ahora) =>
        ejecutar(
            """
            UPDATE empleado SET puesto_id = @puestoId, horas_semanales = @horasSemanales, costo_hora = @costoHora,
                   notas_laborales = @notas, actualizado_en = @ahora
            WHERE id = @empleadoId
            """, new { empleadoId, puestoId, horasSemanales, costoHora, notas, ahora });

    // =================================================================
    // Disponibilidad y cobertura
    // =================================================================

    public async Task<IReadOnlyList<Disponibilidad>> listarDisponibilidad(IReadOnlyCollection<long> empleadoIds)
    {
        if (empleadoIds.Count == 0) return [];
        return await consultar<Disponibilidad>(
            """
            SELECT id, empleado_id, CAST(dia_semana AS SIGNED) AS dia_semana, desde, hasta
            FROM empleado_disponibilidad WHERE empleado_id IN @ids ORDER BY empleado_id, dia_semana, desde
            """, new { ids = empleadoIds.ToArray() });
    }

    public async Task reemplazarDisponibilidad(long empleadoId, IReadOnlyList<Disponibilidad> franjas, DateTime ahora)
    {
        await ejecutar("DELETE FROM empleado_disponibilidad WHERE empleado_id = @empleadoId", new { empleadoId });
        foreach (var f in franjas)
            await ejecutar(
                """
                INSERT INTO empleado_disponibilidad (empleado_id, dia_semana, desde, hasta, actualizado_en)
                VALUES (@empleadoId, @DiaSemana, @Desde, @Hasta, @ahora)
                """, new { empleadoId, f.DiaSemana, f.Desde, f.Hasta, ahora });
    }

    public Task<IReadOnlyList<CoberturaPuesto>> listarCobertura(long sucursalId) => consultar<CoberturaPuesto>(
        """
        SELECT id, sucursal_id, puesto_id, CAST(dia_semana AS SIGNED) AS dia_semana, desde, hasta, CAST(minimo AS SIGNED) AS minimo
        FROM cobertura_puesto WHERE sucursal_id = @sucursalId
        ORDER BY puesto_id, dia_semana IS NOT NULL, dia_semana, desde
        """, new { sucursalId });

    public async Task reemplazarCobertura(long sucursalId, IReadOnlyList<CoberturaPuesto> requisitos)
    {
        await ejecutar("DELETE FROM cobertura_puesto WHERE sucursal_id = @sucursalId", new { sucursalId });
        foreach (var r in requisitos)
            await ejecutar(
                """
                INSERT INTO cobertura_puesto (sucursal_id, puesto_id, dia_semana, desde, hasta, minimo)
                VALUES (@sucursalId, @PuestoId, @DiaSemana, @Desde, @Hasta, @Minimo)
                """, new { sucursalId, r.PuestoId, r.DiaSemana, r.Desde, r.Hasta, r.Minimo });
    }

    // =================================================================
    // Turnos
    // =================================================================

    private const string SelectTurno =
        """
        SELECT t.id, t.empleado_id, t.sucursal_id, t.puesto_id, t.fecha, t.inicio, t.fin,
               CAST(t.descanso_minutos AS SIGNED) AS descanso_minutos, t.estado, t.estado_anterior, t.observaciones,
               t.extraordinario, t.creado_en, t.creado_por_id, t.actualizado_en, t.actualizado_por_id,
               CONCAT(u.nombre, ' ', u.apellido) AS empleado, p.nombre AS puesto, p.color AS puesto_color, s.nombre AS sucursal
        FROM turno_trabajo t
        JOIN empleado e ON e.id = t.empleado_id
        JOIN usuario u ON u.id = e.usuario_id
        JOIN puesto p ON p.id = t.puesto_id
        JOIN sucursal s ON s.id = t.sucursal_id
        """;

    public Task<TurnoTrabajo?> obtenerTurno(long id, bool bloquear = false) =>
        consultarUno<TurnoTrabajo>($"{SelectTurno} WHERE t.id = @id{Bloqueo(bloquear)}", new { id });

    public Task<IReadOnlyList<TurnoTrabajo>> listarTurnos(long? sucursalId, long? empleadoId, DateTime desde, DateTime hasta) =>
        consultar<TurnoTrabajo>(
            $"""
            {SelectTurno}
            WHERE t.inicio >= @desde AND t.inicio < @hasta
              {(sucursalId is null ? "" : "AND t.sucursal_id = @sucursalId")}
              {(empleadoId is null ? "" : "AND t.empleado_id = @empleadoId")}
            ORDER BY t.inicio, u.nombre
            """, new { sucursalId, empleadoId, desde, hasta });

    public Task<IReadOnlyList<TurnoTrabajo>> turnosDelEmpleado(long empleadoId, DateTime desde, DateTime hasta, long? excluirId = null) =>
        consultar<TurnoTrabajo>(
            $"""
            {SelectTurno}
            WHERE t.empleado_id = @empleadoId AND t.estado <> 'CANCELADO'
              AND t.inicio < @hasta AND t.fin > @desde
              {(excluirId is null ? "" : "AND t.id <> @excluirId")}
            ORDER BY t.inicio
            """, new { empleadoId, desde, hasta, excluirId });

    public Task<long> insertarTurno(TurnoTrabajo t) => insertar(
        """
        INSERT INTO turno_trabajo (empleado_id, sucursal_id, puesto_id, fecha, inicio, fin, descanso_minutos, estado, estado_anterior,
            observaciones, extraordinario, creado_en, creado_por_id, actualizado_en, actualizado_por_id)
        VALUES (@EmpleadoId, @SucursalId, @PuestoId, @Fecha, @Inicio, @Fin, @DescansoMinutos, @Estado, @EstadoAnterior,
            @Observaciones, @Extraordinario, @CreadoEn, @CreadoPorId, @ActualizadoEn, @ActualizadoPorId)
        """, t);

    public Task actualizarTurno(TurnoTrabajo t) => ejecutar(
        """
        UPDATE turno_trabajo SET empleado_id = @EmpleadoId, sucursal_id = @SucursalId, puesto_id = @PuestoId, fecha = @Fecha,
               inicio = @Inicio, fin = @Fin, descanso_minutos = @DescansoMinutos, estado = @Estado, estado_anterior = @EstadoAnterior,
               observaciones = @Observaciones, extraordinario = @Extraordinario,
               actualizado_en = @ActualizadoEn, actualizado_por_id = @ActualizadoPorId
        WHERE id = @Id
        """, t);

    // =================================================================
    // Asistencia
    // =================================================================

    private const string SelectAsistencia =
        """
        SELECT a.id, a.turno_id, a.empleado_id, a.sucursal_id, a.entrada, a.salida, a.origen, a.observaciones,
               CAST(a.extra_minutos AS SIGNED) AS extra_minutos, a.extra_estado, a.revisada_por_id, a.revisada_en, a.creada_en,
               CONCAT(u.nombre, ' ', u.apellido) AS empleado
        FROM asistencia a
        JOIN empleado e ON e.id = a.empleado_id
        JOIN usuario u ON u.id = e.usuario_id
        """;

    public Task<Asistencia?> obtenerAsistencia(long id, bool bloquear = false) =>
        consultarUno<Asistencia>($"{SelectAsistencia} WHERE a.id = @id{Bloqueo(bloquear)}", new { id });

    public Task<Asistencia?> asistenciaDeTurno(long turnoId) =>
        consultarUno<Asistencia>($"{SelectAsistencia} WHERE a.turno_id = @turnoId", new { turnoId });

    public Task<Asistencia?> asistenciaAbierta(long empleadoId) =>
        consultarUno<Asistencia>($"{SelectAsistencia} WHERE a.empleado_id = @empleadoId AND a.salida IS NULL ORDER BY a.entrada DESC LIMIT 1 FOR UPDATE",
            new { empleadoId });

    public Task<IReadOnlyList<Asistencia>> listarAsistencias(long? sucursalId, long? empleadoId, DateTime desdeUtc, DateTime hastaUtc) =>
        consultar<Asistencia>(
            $"""
            {SelectAsistencia}
            WHERE a.entrada >= @desdeUtc AND a.entrada < @hastaUtc
              {(sucursalId is null ? "" : "AND a.sucursal_id = @sucursalId")}
              {(empleadoId is null ? "" : "AND a.empleado_id = @empleadoId")}
            ORDER BY a.entrada
            """, new { sucursalId, empleadoId, desdeUtc, hastaUtc });

    public async Task<IReadOnlyList<Asistencia>> asistenciasDeTurnos(IReadOnlyCollection<long> turnoIds)
    {
        if (turnoIds.Count == 0) return [];
        return await consultar<Asistencia>($"{SelectAsistencia} WHERE a.turno_id IN @ids", new { ids = turnoIds.ToArray() });
    }

    public Task<long> insertarAsistencia(Asistencia a) => insertar(
        """
        INSERT INTO asistencia (turno_id, empleado_id, sucursal_id, entrada, salida, origen, observaciones, extra_minutos, extra_estado,
            revisada_por_id, revisada_en, creada_en)
        VALUES (@TurnoId, @EmpleadoId, @SucursalId, @Entrada, @Salida, @Origen, @Observaciones, @ExtraMinutos, @ExtraEstado,
            @RevisadaPorId, @RevisadaEn, @CreadaEn)
        """, a);

    public Task actualizarAsistencia(Asistencia a) => ejecutar(
        """
        UPDATE asistencia SET entrada = @Entrada, salida = @Salida, observaciones = @Observaciones, extra_minutos = @ExtraMinutos,
               extra_estado = @ExtraEstado, revisada_por_id = @RevisadaPorId, revisada_en = @RevisadaEn
        WHERE id = @Id
        """, a);

    public async Task<IReadOnlyList<DescansoAsistencia>> listarDescansos(IReadOnlyCollection<long> asistenciaIds)
    {
        if (asistenciaIds.Count == 0) return [];
        return await consultar<DescansoAsistencia>(
            "SELECT id, asistencia_id, inicio, fin FROM asistencia_descanso WHERE asistencia_id IN @ids ORDER BY inicio",
            new { ids = asistenciaIds.ToArray() });
    }

    public Task<long> insertarDescanso(DescansoAsistencia d) => insertar(
        "INSERT INTO asistencia_descanso (asistencia_id, inicio, fin) VALUES (@AsistenciaId, @Inicio, @Fin)", d);

    public Task cerrarDescanso(long id, DateTime fin) =>
        ejecutar("UPDATE asistencia_descanso SET fin = @fin WHERE id = @id", new { id, fin });

    // =================================================================
    // Incidencias
    // =================================================================

    public Task<long> insertarIncidencia(IncidenciaLaboral i) => insertar(
        """
        INSERT INTO incidencia_laboral (empleado_id, sucursal_id, turno_id, fecha, tipo, minutos, detalle, registrada_por_id, registrada_en)
        VALUES (@EmpleadoId, @SucursalId, @TurnoId, @Fecha, @Tipo, @Minutos, @Detalle, @RegistradaPorId, @RegistradaEn)
        """, i);

    public Task<IReadOnlyList<IncidenciaLaboral>> listarIncidencias(long? sucursalId, long? empleadoId, DateTime desde, DateTime hasta) =>
        consultar<IncidenciaLaboral>(
            $"""
            SELECT i.id, i.empleado_id, i.sucursal_id, i.turno_id, i.fecha, i.tipo, CAST(i.minutos AS SIGNED) AS minutos, i.detalle,
                   i.registrada_por_id, i.registrada_en,
                   CONCAT(u.nombre, ' ', u.apellido) AS empleado, CONCAT(r.nombre, ' ', r.apellido) AS registrada_por
            FROM incidencia_laboral i
            JOIN empleado e ON e.id = i.empleado_id
            JOIN usuario u ON u.id = e.usuario_id
            LEFT JOIN usuario r ON r.id = i.registrada_por_id
            WHERE i.fecha BETWEEN @desde AND @hasta
              {(sucursalId is null ? "" : "AND i.sucursal_id = @sucursalId")}
              {(empleadoId is null ? "" : "AND i.empleado_id = @empleadoId")}
            ORDER BY i.fecha, i.registrada_en
            """, new { sucursalId, empleadoId, desde = desde.Date, hasta = hasta.Date });

    // =================================================================
    // Solicitudes
    // =================================================================

    private const string SelectSolicitud =
        """
        SELECT s.id, s.empleado_id, s.sucursal_id, s.tipo, s.turno_id, s.asistencia_id, s.fecha, s.nuevo_inicio, s.nuevo_fin,
               s.reemplazo_empleado_id, s.motivo, s.estado, s.respuesta, s.creada_en, s.resuelta_por_id, s.resuelta_en,
               CONCAT(u.nombre, ' ', u.apellido) AS empleado,
               CONCAT(ur.nombre, ' ', ur.apellido) AS reemplazo,
               CONCAT(uq.nombre, ' ', uq.apellido) AS resuelta_por
        FROM solicitud_personal s
        JOIN empleado e ON e.id = s.empleado_id
        JOIN usuario u ON u.id = e.usuario_id
        LEFT JOIN empleado er ON er.id = s.reemplazo_empleado_id
        LEFT JOIN usuario ur ON ur.id = er.usuario_id
        LEFT JOIN usuario uq ON uq.id = s.resuelta_por_id
        """;

    public Task<long> insertarSolicitud(SolicitudPersonal s) => insertar(
        """
        INSERT INTO solicitud_personal (empleado_id, sucursal_id, tipo, turno_id, asistencia_id, fecha, nuevo_inicio, nuevo_fin,
            reemplazo_empleado_id, motivo, estado, creada_en)
        VALUES (@EmpleadoId, @SucursalId, @Tipo, @TurnoId, @AsistenciaId, @Fecha, @NuevoInicio, @NuevoFin,
            @ReemplazoEmpleadoId, @Motivo, @Estado, @CreadaEn)
        """, s);

    public Task<SolicitudPersonal?> obtenerSolicitud(long id, bool bloquear = false) =>
        consultarUno<SolicitudPersonal>($"{SelectSolicitud} WHERE s.id = @id{Bloqueo(bloquear)}", new { id });

    public Task<IReadOnlyList<SolicitudPersonal>> listarSolicitudes(long? sucursalId, long? empleadoId, string? estado, int limite) =>
        consultar<SolicitudPersonal>(
            $"""
            {SelectSolicitud}
            WHERE 1 = 1
              {(sucursalId is null ? "" : "AND s.sucursal_id = @sucursalId")}
              {(empleadoId is null ? "" : "AND s.empleado_id = @empleadoId")}
              {(estado is null ? "" : "AND s.estado = @estado")}
            ORDER BY s.estado = 'PENDIENTE' DESC, s.creada_en DESC
            LIMIT @limite
            """, new { sucursalId, empleadoId, estado, limite });

    public Task actualizarSolicitud(SolicitudPersonal s) => ejecutar(
        """
        UPDATE solicitud_personal SET estado = @Estado, respuesta = @Respuesta, reemplazo_empleado_id = @ReemplazoEmpleadoId,
               resuelta_por_id = @ResueltaPorId, resuelta_en = @ResueltaEn
        WHERE id = @Id
        """, s);

    public async Task<int> solicitudesPendientesDeTurno(long turnoId, long? excluirId = null) =>
        (int)await escalar<long>(
            $"SELECT COUNT(*) FROM solicitud_personal WHERE turno_id = @turnoId AND estado = 'PENDIENTE'{(excluirId is null ? "" : " AND id <> @excluirId")}",
            new { turnoId, excluirId });

    // =================================================================
    // Historial
    // =================================================================

    public Task insertarHistorial(HistorialPersonal h) => ejecutar(
        """
        INSERT INTO historial_personal (entidad, entidad_id, empleado_id, accion, antes, despues, motivo, usuario_id, ocurrido_en)
        VALUES (@Entidad, @EntidadId, @EmpleadoId, @Accion, @Antes, @Despues, @Motivo, @UsuarioId, @OcurridoEn)
        """, h);

    public Task<IReadOnlyList<HistorialPersonal>> listarHistorial(string entidad, long entidadId) => consultar<HistorialPersonal>(
        """
        SELECT h.id, h.entidad, h.entidad_id, h.empleado_id, h.accion, CAST(h.antes AS CHAR) AS antes, CAST(h.despues AS CHAR) AS despues,
               h.motivo, h.usuario_id, h.ocurrido_en, CONCAT(u.nombre, ' ', u.apellido) AS usuario
        FROM historial_personal h LEFT JOIN usuario u ON u.id = h.usuario_id
        WHERE h.entidad = @entidad AND h.entidad_id = @entidadId
        ORDER BY h.ocurrido_en DESC, h.id DESC
        """, new { entidad, entidadId });

    public async Task<decimal> ventas(long sucursalId, DateTime desde, DateTime hasta) =>
        await escalar<decimal?>(
            """
            SELECT COALESCE(SUM(total), 0) FROM pedido
            WHERE sucursal_id = @sucursalId AND estado IN ('ENTREGADO', 'CERRADO') AND fecha_local BETWEEN @desde AND @hasta
            """, new { sucursalId, desde = desde.Date, hasta = hasta.Date }) ?? 0m;
}
