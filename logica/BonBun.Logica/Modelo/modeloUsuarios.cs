
using MySql.Data.MySqlClient;

namespace BonBun.Modelo;

/*
 * MODELO USUARIOS
 * <<Responsabilidades>>
 * Lee y guarda las cuentas (tabla usuario), sus roles y sus permisos.
 * existeUsuario está escrito paso a paso, igual que en el apunte "registrandoEnLaBaseDeDatos";
 * el resto usa los servicios heredados de modeloBase, que hacen esos mismos pasos.
 */
public sealed class modeloUsuarios : modeloBase
{
    // Atributos de instancia (como en el apunte)
    private MySqlConnection? conectar;
    private string sql = "";
    private MySqlCommand? comando;
    private MySqlDataReader? reader;

    private const string Columnas =
        "id, email, email_normalizado, password_hash, nombre, apellido, telefono, tipo_cuenta, activo, " +
        "debe_cambiar_password, intentos_fallidos, bloqueado_hasta, sello_seguridad, password_cambiada_en, " +
        "ultimo_acceso_en, creado_en, actualizado_en, creado_por_id";

    public Task<Usuario?> obtenerPorId(long id, bool bloquearFila = false) =>
        consultarUno<Usuario>($"SELECT {Columnas} FROM usuario WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public Task<Usuario?> obtenerPorEmail(string emailNormalizado, bool bloquearFila = false) =>
        consultarUno<Usuario>($"SELECT {Columnas} FROM usuario WHERE email_normalizado = @emailNormalizado{(bloquearFila ? " FOR UPDATE" : "")}",
            new { emailNormalizado });

    /// <summary>true si ya hay una cuenta con ese email.</summary>
    public Task<bool> existeUsuario(string emailNormalizado) => Task.Run(() =>
    {
        conectar = miConexion.getConexion();
        conectar.Open();
        try
        {
            sql = "SELECT id FROM usuario WHERE email_normalizado = @email";
            comando = new MySqlCommand(sql, conectar);
            comando.Parameters.AddWithValue("@email", emailNormalizado);
            reader = comando.ExecuteReader();
            bool existe = reader.HasRows;
            reader.Close();
            return existe;
        }
        finally
        {
            conectar.Close();
        }
    });

    public Task<long> insertar(Usuario u) => insertar(
        """
        INSERT INTO usuario (email, email_normalizado, password_hash, nombre, apellido, telefono, tipo_cuenta, activo,
            debe_cambiar_password, intentos_fallidos, bloqueado_hasta, sello_seguridad, password_cambiada_en,
            ultimo_acceso_en, creado_en, actualizado_en, creado_por_id)
        VALUES (@Email, @EmailNormalizado, @PasswordHash, @Nombre, @Apellido, @Telefono, @TipoCuenta, @Activo,
            @DebeCambiarPassword, 0, NULL, @SelloSeguridad, @PasswordCambiadaEn,
            @UltimoAccesoEn, @CreadoEn, @ActualizadoEn, @CreadoPorId)
        """, u);

    public Task registrarLoginExitoso(long id, DateTime ahora) => ejecutar(
        "UPDATE usuario SET intentos_fallidos = 0, bloqueado_hasta = NULL, ultimo_acceso_en = @ahora WHERE id = @id",
        new { id, ahora });

    public Task actualizarBloqueo(long id, int intentosFallidos, DateTime? bloqueadoHasta, DateTime ahora) => ejecutar(
        "UPDATE usuario SET intentos_fallidos = @intentosFallidos, bloqueado_hasta = @bloqueadoHasta WHERE id = @id",
        new { id, intentosFallidos, bloqueadoHasta });

    public Task actualizarPassword(long id, string passwordHash, bool debeCambiarPassword, string nuevoSello, DateTime ahora) => ejecutar(
        """
        UPDATE usuario
        SET password_hash = @passwordHash, debe_cambiar_password = @debeCambiarPassword, sello_seguridad = @nuevoSello,
            password_cambiada_en = @ahora, actualizado_en = @ahora, intentos_fallidos = 0, bloqueado_hasta = NULL
        WHERE id = @id
        """, new { id, passwordHash, debeCambiarPassword, nuevoSello, ahora });

    public Task actualizarHash(long id, string passwordHash, DateTime ahora) =>
        ejecutar("UPDATE usuario SET password_hash = @passwordHash WHERE id = @id", new { id, passwordHash });

    public Task actualizarActivo(long id, bool activo, string nuevoSello, DateTime ahora) => ejecutar(
        activo
            ? "UPDATE usuario SET activo = 1, sello_seguridad = @nuevoSello, actualizado_en = @ahora, intentos_fallidos = 0, bloqueado_hasta = NULL WHERE id = @id"
            : "UPDATE usuario SET activo = 0, sello_seguridad = @nuevoSello, actualizado_en = @ahora WHERE id = @id",
        new { id, nuevoSello, ahora });

    public async Task<Paginado<UsuarioResumen>> listar(string? busqueda, string? tipoCuenta, bool? activo, int pagina, int tamano,
        IReadOnlyCollection<long>? sucursalesVisibles, DateTime ahora)
    {
        var condiciones = new List<string>();
        var p = new Parametros();

        if (busqueda is not null)
        {
            condiciones.Add("(u.nombre LIKE @patron OR u.apellido LIKE @patron OR u.email LIKE @patron " +
                            "OR CONCAT(u.nombre, ' ', u.apellido) LIKE @patron OR e.legajo LIKE @patron)");
            p.Add("patron", patronContiene(busqueda));
        }
        if (tipoCuenta is not null)
        {
            condiciones.Add("u.tipo_cuenta = @tipoCuenta");
            p.Add("tipoCuenta", tipoCuenta);
        }
        if (activo is not null)
        {
            condiciones.Add("u.activo = @activo");
            p.Add("activo", activo.Value);
        }
        if (sucursalesVisibles is not null)
        {
            if (sucursalesVisibles.Count == 0)
            {
                condiciones.Add($"u.tipo_cuenta = '{TiposCuenta.Cliente}'");
            }
            else
            {
                condiciones.Add($"(u.tipo_cuenta = '{TiposCuenta.Cliente}' OR EXISTS (SELECT 1 FROM empleado_sucursal es2 " +
                                "WHERE es2.empleado_id = e.id AND es2.sucursal_id IN @sucursales))");
                p.Add("sucursales", sucursalesVisibles.ToArray());
            }
        }

        var where = condiciones.Count == 0 ? "" : "WHERE " + string.Join(" AND ", condiciones);
        const string desde = "FROM usuario u LEFT JOIN empleado e ON e.usuario_id = u.id";

        var total = await escalar<long>($"SELECT COUNT(*) {desde} {where}", p);

        p.Add("tamano", tamano);
        p.Add("salto", (pagina - 1) * tamano);
        var filas = await consultar<FilaListado>(
            $"""
            SELECT u.id, u.email, u.nombre, u.apellido, u.tipo_cuenta, u.activo, u.debe_cambiar_password,
                   u.ultimo_acceso_en, u.bloqueado_hasta, e.legajo,
                   (SELECT s.nombre FROM empleado_sucursal es JOIN sucursal s ON s.id = es.sucursal_id
                     WHERE es.empleado_id = e.id AND es.es_principal = 1 LIMIT 1) AS sucursal_principal
            {desde} {where}
            ORDER BY u.apellido, u.nombre, u.id
            LIMIT @tamano OFFSET @salto
            """, p);

        var rolesPorUsuario = new Dictionary<long, List<string>>();
        if (filas.Count > 0)
        {
            var roles = await consultar<FilaRolUsuario>(
                "SELECT ur.usuario_id, r.codigo FROM usuario_rol ur JOIN rol r ON r.id = ur.rol_id WHERE ur.usuario_id IN @ids ORDER BY r.codigo",
                new { ids = filas.Select(f => f.Id).ToArray() });
            foreach (var r in roles)
            {
                if (!rolesPorUsuario.TryGetValue(r.UsuarioId, out var lista))
                    rolesPorUsuario[r.UsuarioId] = lista = [];
                lista.Add(r.Codigo);
            }
        }

        var elementos = filas.Select(f => new UsuarioResumen(
            f.Id, f.Email, f.Nombre, f.Apellido, f.TipoCuenta, f.Activo,
            f.BloqueadoHasta is { } hasta && hasta > ahora,
            f.DebeCambiarPassword, f.UltimoAccesoEn,
            rolesPorUsuario.TryGetValue(f.Id, out var rs) ? rs : [],
            f.Legajo, f.SucursalPrincipal)).ToList();

        return new Paginado<UsuarioResumen>(elementos, pagina, tamano, (int)total);
    }

    public Task<IReadOnlyList<Rol>> obtenerRoles(long usuarioId) => consultar<Rol>(
        """
        SELECT r.id, r.codigo, r.nombre, r.descripcion, r.tipo_cuenta, r.es_sistema, r.activo
        FROM rol r JOIN usuario_rol ur ON ur.rol_id = r.id
        WHERE ur.usuario_id = @usuarioId
        ORDER BY r.nombre
        """, new { usuarioId });

    public Task<IReadOnlyList<string>> obtenerPermisos(long usuarioId) => consultar<string>(
        """
        SELECT DISTINCT p.codigo
        FROM usuario_rol ur
        JOIN rol r ON r.id = ur.rol_id AND r.activo = 1
        JOIN rol_permiso rp ON rp.rol_id = r.id
        JOIN permiso p ON p.id = rp.permiso_id
        WHERE ur.usuario_id = @usuarioId
        """, new { usuarioId });

    public async Task reemplazarRoles(long usuarioId, IReadOnlyCollection<long> rolIds, long? asignadoPorId, DateTime ahora)
    {
        if (rolIds.Count == 0)
            await ejecutar("DELETE FROM usuario_rol WHERE usuario_id = @usuarioId", new { usuarioId });
        else
            await ejecutar("DELETE FROM usuario_rol WHERE usuario_id = @usuarioId AND rol_id NOT IN @rolIds",
                new { usuarioId, rolIds = rolIds.ToArray() });

        foreach (var rolId in rolIds)
            await ejecutar(
                """
                INSERT INTO usuario_rol (usuario_id, rol_id, asignado_en, asignado_por_id)
                VALUES (@usuarioId, @rolId, @ahora, @asignadoPorId)
                ON DUPLICATE KEY UPDATE rol_id = rol_id
                """, new { usuarioId, rolId, ahora, asignadoPorId });
    }

    public async Task<int> contarSuperadminsActivos(bool bloquear)
    {
        var ids = await consultar<long>(
            $"""
            SELECT u.id FROM usuario u
            JOIN usuario_rol ur ON ur.usuario_id = u.id
            JOIN rol r ON r.id = ur.rol_id
            WHERE r.codigo = '{RolesSistema.Superadministrador}' AND u.activo = 1
            {(bloquear ? "FOR UPDATE" : "")}
            """);
        return ids.Distinct().Count();
    }

    public async Task<bool> existeSuperadmin() =>
        await escalar<long>(
            $"SELECT COUNT(*) FROM usuario_rol ur JOIN rol r ON r.id = ur.rol_id WHERE r.codigo = '{RolesSistema.Superadministrador}'") > 0;

    private sealed class FilaListado
    {
        public long Id { get; set; }
        public string Email { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Apellido { get; set; } = "";
        public string TipoCuenta { get; set; } = "";
        public bool Activo { get; set; }
        public bool DebeCambiarPassword { get; set; }
        public DateTime? UltimoAccesoEn { get; set; }
        public DateTime? BloqueadoHasta { get; set; }
        public string? Legajo { get; set; }
        public string? SucursalPrincipal { get; set; }
    }

    private sealed class FilaRolUsuario
    {
        public long UsuarioId { get; set; }
        public string Codigo { get; set; } = "";
    }
}
