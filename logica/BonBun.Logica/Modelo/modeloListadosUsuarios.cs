
namespace BonBun.Modelo;

/// <summary>Listados de Usuarios: empleados (puesto, antigüedad, horas) y clientes (premium, compras, puntos).</summary>
public sealed class modeloListadosUsuarios : modeloBase
{
    private const string CompraValida = "p.estado IN ('ENTREGADO', 'CERRADO')";

    // =================================================================
    // Empleados
    // =================================================================

    private sealed class FilaEmpleado
    {
        public long Id { get; set; }
        public string Email { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public bool Activo { get; set; }
        public bool DebeCambiarPassword { get; set; }
        public DateTime? UltimoAccesoEn { get; set; }
        public DateTime? BloqueadoHasta { get; set; }
        public long EmpleadoId { get; set; }
        public string Legajo { get; set; } = "";
        public string EstadoLaboral { get; set; } = "";
        public long? PuestoId { get; set; }
        public string? Puesto { get; set; }
        public string? PuestoColor { get; set; }
        public DateTime? FechaIngreso { get; set; }
        public string? SucursalPrincipal { get; set; }
        public long Minutos { get; set; }
        public long Turnos { get; set; }
    }

    public async Task<Paginado<EmpleadoListadoDto>> empleados(FiltroEmpleados f, int pagina, int tamano,
        IReadOnlyCollection<long>? sucursalesVisibles, DateTime ahoraUtc, DateOnly hoy)
    {
        var condiciones = new List<string> { "u.tipo_cuenta = 'EMPLEADO'" };
        var p = new Parametros();
        if (f.Busqueda is { } b)
        {
            condiciones.Add("(u.nombre LIKE @patron OR u.apellido LIKE @patron OR u.email LIKE @patron " +
                            "OR CONCAT(u.nombre, ' ', u.apellido) LIKE @patron OR e.legajo LIKE @patron)");
            p.Add("patron", patronContiene(b));
        }
        if (f.Activo is { } activo) { condiciones.Add("u.activo = @activo"); p.Add("activo", activo); }
        if (f.PuestoId is { } puesto)
        {
            if (puesto <= 0) condiciones.Add("e.puesto_id IS NULL");
            else { condiciones.Add("e.puesto_id = @puestoId"); p.Add("puestoId", puesto); }
        }
        if (f.Rol is { } rol)
        {
            condiciones.Add("EXISTS (SELECT 1 FROM usuario_rol ur JOIN rol r ON r.id = ur.rol_id WHERE ur.usuario_id = u.id AND r.codigo = @rol)");
            p.Add("rol", rol);
        }
        if (f.SucursalId is { } sucursal)
        {
            condiciones.Add("EXISTS (SELECT 1 FROM empleado_sucursal es WHERE es.empleado_id = e.id AND es.sucursal_id = @sucursalId)");
            p.Add("sucursalId", sucursal);
        }
        if (sucursalesVisibles is not null)
        {
            condiciones.Add(sucursalesVisibles.Count == 0 ? "1 = 0"
                : "EXISTS (SELECT 1 FROM empleado_sucursal es2 WHERE es2.empleado_id = e.id AND es2.sucursal_id IN @sucursales)");
            p.Add("sucursales", sucursalesVisibles.ToArray());
        }
        var where = "WHERE " + string.Join(" AND ", condiciones);
        const string desde = "FROM usuario u JOIN empleado e ON e.usuario_id = u.id LEFT JOIN puesto pu ON pu.id = e.puesto_id";
        var total = await escalar<long>($"SELECT COUNT(*) {desde} {where}", p);

        var orden = f.Orden switch
        {
            "ANTIGUEDAD" => "ingreso ASC, u.apellido, u.nombre",
            "RECIENTES" => "ingreso DESC, u.apellido, u.nombre",
            "HORAS" => "minutos DESC, u.apellido, u.nombre",
            "LEGAJO" => "e.legajo",
            _ => "u.apellido, u.nombre",
        };
        p.Add("desde30", ahoraUtc.AddDays(-30));
        p.Add("tamano", tamano);
        p.Add("salto", (pagina - 1) * tamano);
        var filas = await consultar<FilaEmpleado>(
            $"""
            SELECT u.id, u.email, u.nombre, u.apellido, u.activo, u.debe_cambiar_password, u.ultimo_acceso_en, u.bloqueado_hasta,
                   e.id AS empleado_id, e.legajo, e.estado_laboral, e.puesto_id, pu.nombre AS puesto, pu.color AS puesto_color,
                   COALESCE(e.fecha_ingreso, DATE(u.creado_en)) AS ingreso, e.fecha_ingreso,
                   (SELECT s.nombre FROM empleado_sucursal es JOIN sucursal s ON s.id = es.sucursal_id
                     WHERE es.empleado_id = e.id ORDER BY es.es_principal DESC LIMIT 1) AS sucursal_principal,
                   CAST(COALESCE((SELECT SUM(TIMESTAMPDIFF(MINUTE, a.entrada, a.salida)) FROM asistencia a
                       WHERE a.empleado_id = e.id AND a.salida IS NOT NULL AND a.entrada >= @desde30), 0)
                    - COALESCE((SELECT SUM(TIMESTAMPDIFF(MINUTE, d.inicio, d.fin)) FROM asistencia_descanso d
                       JOIN asistencia a2 ON a2.id = d.asistencia_id
                       WHERE a2.empleado_id = e.id AND a2.salida IS NOT NULL AND d.fin IS NOT NULL AND a2.entrada >= @desde30), 0) AS SIGNED) AS minutos,
                   (SELECT COUNT(*) FROM asistencia a3 WHERE a3.empleado_id = e.id AND a3.salida IS NOT NULL AND a3.entrada >= @desde30) AS turnos
            {desde} {where}
            ORDER BY {orden}
            LIMIT @tamano OFFSET @salto
            """, p);

        var roles = await this.roles(filas.Select(x => x.Id).ToList());
        var elementos = filas.Select(x => new EmpleadoListadoDto(
            new UsuarioResumen(x.Id, x.Email, x.Nombre, x.Apellido, "EMPLEADO", x.Activo, x.BloqueadoHasta is { } h && h > ahoraUtc,
                x.DebeCambiarPassword, x.UltimoAccesoEn, roles.GetValueOrDefault(x.Id) ?? [], x.Legajo, x.SucursalPrincipal),
            x.EmpleadoId, x.EstadoLaboral, x.PuestoId, x.Puesto, x.PuestoColor,
            x.FechaIngreso is { } fi ? DateOnly.FromDateTime(fi) : null,
            x.FechaIngreso is { } fi2 ? hoy.DayNumber - DateOnly.FromDateTime(fi2).DayNumber : null,
            (int)Math.Max(0, x.Minutos), (int)x.Turnos)).ToList();
        return new Paginado<EmpleadoListadoDto>(elementos, pagina, tamano, (int)total);
    }

    // =================================================================
    // Clientes
    // =================================================================

    private sealed class FilaCliente
    {
        public long Id { get; set; }
        public string Email { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public string? Telefono { get; set; }
        public bool Activo { get; set; }
        public bool DebeCambiarPassword { get; set; }
        public DateTime? UltimoAccesoEn { get; set; }
        public DateTime? BloqueadoHasta { get; set; }
        public DateTime RegistradoEn { get; set; }
        public DateTime? FechaNacimiento { get; set; }
        public string? CodigoTarjeta { get; set; }
        public long Premium { get; set; }
        public long Puntos { get; set; }
        public long Compras { get; set; }
        public long Compras90 { get; set; }
        public decimal Gastado { get; set; }
        public DateTime? UltimaCompra { get; set; }
    }

    public async Task<Paginado<ClienteListadoDto>> clientes(FiltroClientes f, int pagina, int tamano, DateTime ahoraUtc, DateOnly hoy)
    {
        var p = new Parametros();
        p.Add("hoy", hoy.ToDateTime(TimeOnly.MinValue));
        p.Add("desde90", ahoraUtc.AddDays(-90));
        p.Add("desde30", ahoraUtc.AddDays(-30));
        p.Add("mes", hoy.Month);
        var internas = new List<string> { "u.tipo_cuenta = 'CLIENTE'" };
        if (f.Busqueda is { } b)
        {
            internas.Add("(u.nombre LIKE @patron OR u.apellido LIKE @patron OR u.email LIKE @patron OR u.telefono LIKE @patron " +
                         "OR CONCAT(u.nombre, ' ', u.apellido) LIKE @patron OR cf.codigo LIKE @patron)");
            p.Add("patron", patronContiene(b));
        }
        if (f.Activo is { } activo) { internas.Add("u.activo = @activo"); p.Add("activo", activo); }
        if (f.Segmento == "CUMPLEANOS") internas.Add("MONTH(c.fecha_nacimiento) = @mes");

        var externa = f.Segmento switch
        {
            "PREMIUM" => "WHERE x.premium = 1",
            "RECURRENTES" => "WHERE x.compras90 >= 3",
            "NUEVOS" => "WHERE x.registrado_en >= @desde30",
            "INACTIVOS" => "WHERE x.compras > 0 AND x.compras90 = 0",
            "SIN_COMPRAS" => "WHERE x.compras = 0",
            _ => "",
        };
        var orden = f.Orden switch
        {
            "COMPRAS" => "x.compras DESC, x.gastado DESC",
            "GASTO" => "x.gastado DESC, x.compras DESC",
            "PUNTOS" => "x.puntos DESC",
            "ULTIMA_COMPRA" => "x.ultima_compra IS NULL, x.ultima_compra DESC",
            "RECIENTES" => "x.registrado_en DESC",
            "ANTIGUOS" => "x.registrado_en ASC",
            _ => "x.apellido, x.nombre",
        };
        var consulta =
            $"""
            SELECT u.id, u.email, u.nombre, u.apellido, u.telefono, u.activo, u.debe_cambiar_password, u.ultimo_acceso_en, u.bloqueado_hasta,
                   u.creado_en AS registrado_en, c.fecha_nacimiento, cf.codigo AS codigo_tarjeta,
                   CASE WHEN cf.premium_desde IS NOT NULL AND (cf.premium_hasta IS NULL OR cf.premium_hasta >= @hoy) THEN 1 ELSE 0 END AS premium,
                   CAST(COALESCE((SELECT m.saldo_despues FROM movimiento_puntos m WHERE m.usuario_id = u.id ORDER BY m.id DESC LIMIT 1), 0) AS SIGNED) AS puntos,
                   (SELECT COUNT(*) FROM pedido p WHERE p.cliente_usuario_id = u.id AND {CompraValida}) AS compras,
                   (SELECT COUNT(*) FROM pedido p WHERE p.cliente_usuario_id = u.id AND {CompraValida} AND p.creado_en >= @desde90) AS compras90,
                   (SELECT COALESCE(SUM(p.total), 0) FROM pedido p WHERE p.cliente_usuario_id = u.id AND {CompraValida}) AS gastado,
                   (SELECT MAX(p.creado_en) FROM pedido p WHERE p.cliente_usuario_id = u.id AND {CompraValida}) AS ultima_compra
            FROM usuario u
            JOIN cliente c ON c.usuario_id = u.id
            LEFT JOIN cuenta_fidelizacion cf ON cf.usuario_id = u.id
            WHERE {string.Join(" AND ", internas)}
            """;
        var total = await escalar<long>($"SELECT COUNT(*) FROM ({consulta}) x {externa}", p);
        p.Add("tamano", tamano);
        p.Add("salto", (pagina - 1) * tamano);
        var filas = await consultar<FilaCliente>($"SELECT x.* FROM ({consulta}) x {externa} ORDER BY {orden}, x.id LIMIT @tamano OFFSET @salto", p);

        var roles = await this.roles(filas.Select(x => x.Id).ToList());
        var elementos = filas.Select(x => new ClienteListadoDto(
            new UsuarioResumen(x.Id, x.Email, x.Nombre, x.Apellido, "CLIENTE", x.Activo, x.BloqueadoHasta is { } h && h > ahoraUtc,
                x.DebeCambiarPassword, x.UltimoAccesoEn, roles.GetValueOrDefault(x.Id) ?? [], null, null),
            x.Telefono, x.RegistradoEn, x.Premium == 1, (int)x.Puntos, (int)x.Compras, (int)x.Compras90, x.Gastado, x.UltimaCompra,
            x.CodigoTarjeta, x.FechaNacimiento is { } fn ? DateOnly.FromDateTime(fn) : null)).ToList();
        return new Paginado<ClienteListadoDto>(elementos, pagina, tamano, (int)total);
    }

    // =================================================================

    private sealed class FilaRol
    {
        public long UsuarioId { get; set; }
        public string Codigo { get; set; } = "";
    }

    private async Task<Dictionary<long, List<string>>> roles(IReadOnlyList<long> ids)
    {
        var resultado = new Dictionary<long, List<string>>();
        if (ids.Count == 0) return resultado;
        foreach (var r in await consultar<FilaRol>(
                     "SELECT ur.usuario_id, r.codigo FROM usuario_rol ur JOIN rol r ON r.id = ur.rol_id WHERE ur.usuario_id IN @ids ORDER BY r.codigo",
                     new { ids = ids.ToArray() }))
        {
            if (!resultado.TryGetValue(r.UsuarioId, out var lista)) resultado[r.UsuarioId] = lista = [];
            lista.Add(r.Codigo);
        }
        return resultado;
    }
}
