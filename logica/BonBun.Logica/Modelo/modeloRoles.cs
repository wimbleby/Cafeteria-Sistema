
namespace BonBun.Modelo;

public sealed class modeloRoles : modeloBase
{
    private const string Columnas = "id, codigo, nombre, descripcion, tipo_cuenta, es_sistema, activo";

    public Task<IReadOnlyList<Rol>> listar() =>
        consultar<Rol>($"SELECT {Columnas} FROM rol ORDER BY es_sistema DESC, tipo_cuenta, nombre");

    public Task<Rol?> obtenerPorId(long id, bool bloquearFila = false) =>
        consultarUno<Rol>($"SELECT {Columnas} FROM rol WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public async Task<IReadOnlyList<Rol>> obtenerPorCodigos(IReadOnlyCollection<string> codigos)
    {
        if (codigos.Count == 0) return [];
        return await consultar<Rol>($"SELECT {Columnas} FROM rol WHERE codigo IN @codigos", new { codigos = codigos.ToArray() });
    }

    public async Task<bool> existeCodigo(string codigo) =>
        await escalar<long>("SELECT COUNT(*) FROM rol WHERE codigo = @codigo", new { codigo }) > 0;

    public Task<long> insertar(Rol rol, DateTime ahora) => insertar(
        """
        INSERT INTO rol (codigo, nombre, descripcion, tipo_cuenta, es_sistema, activo, creado_en, actualizado_en)
        VALUES (@Codigo, @Nombre, @Descripcion, @TipoCuenta, @EsSistema, @Activo, @ahora, @ahora)
        """, new { rol.Codigo, rol.Nombre, rol.Descripcion, rol.TipoCuenta, rol.EsSistema, rol.Activo, ahora });

    public Task actualizar(long id, string nombre, string? descripcion, bool activo, DateTime ahora) => ejecutar(
        "UPDATE rol SET nombre = @nombre, descripcion = @descripcion, activo = @activo, actualizado_en = @ahora WHERE id = @id",
        new { id, nombre, descripcion, activo, ahora });

    public async Task<IReadOnlyDictionary<long, IReadOnlySet<string>>> obtenerPermisosPorRol(IReadOnlyCollection<long>? rolIds = null)
    {
        IReadOnlyList<FilaRolPermiso> filas;
        if (rolIds is null)
            filas = await consultar<FilaRolPermiso>(
                "SELECT rp.rol_id, p.codigo FROM rol_permiso rp JOIN permiso p ON p.id = rp.permiso_id");
        else if (rolIds.Count == 0)
            filas = [];
        else
            filas = await consultar<FilaRolPermiso>(
                "SELECT rp.rol_id, p.codigo FROM rol_permiso rp JOIN permiso p ON p.id = rp.permiso_id WHERE rp.rol_id IN @rolIds",
                new { rolIds = rolIds.ToArray() });

        var resultado = new Dictionary<long, IReadOnlySet<string>>();
        foreach (var grupo in filas.GroupBy(f => f.RolId))
            resultado[grupo.Key] = grupo.Select(f => f.Codigo).ToHashSet(StringComparer.Ordinal);
        // Los roles sin permisos también aparecen (con conjunto vacío) cuando se piden por id.
        if (rolIds is not null)
            foreach (var id in rolIds)
                resultado.TryAdd(id, new HashSet<string>(StringComparer.Ordinal));
        return resultado;
    }

    public async Task<IReadOnlyDictionary<long, int>> contarUsuariosPorRol()
    {
        var filas = await consultar<FilaConteo>(
            """
            SELECT ur.rol_id, COUNT(*) AS cantidad
            FROM usuario_rol ur JOIN usuario u ON u.id = ur.usuario_id
            WHERE u.activo = 1
            GROUP BY ur.rol_id
            """);
        return filas.ToDictionary(f => f.RolId, f => (int)f.Cantidad);
    }

    public Task<IReadOnlyList<Permiso>> listarPermisos() =>
        consultar<Permiso>("SELECT id, codigo, modulo, nombre, descripcion, orden FROM permiso ORDER BY orden, codigo");

    public async Task reemplazarPermisos(long rolId, IReadOnlyCollection<long> permisoIds, long? asignadoPorId, DateTime ahora)
    {
        if (permisoIds.Count == 0)
            await ejecutar("DELETE FROM rol_permiso WHERE rol_id = @rolId", new { rolId });
        else
            await ejecutar("DELETE FROM rol_permiso WHERE rol_id = @rolId AND permiso_id NOT IN @permisoIds",
                new { rolId, permisoIds = permisoIds.ToArray() });

        foreach (var permisoId in permisoIds)
            await ejecutar(
                """
                INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en, asignado_por_id)
                VALUES (@rolId, @permisoId, @ahora, @asignadoPorId)
                ON DUPLICATE KEY UPDATE rol_id = rol_id
                """, new { rolId, permisoId, ahora, asignadoPorId });
    }

    private sealed class FilaRolPermiso
    {
        public long RolId { get; set; }
        public string Codigo { get; set; } = "";
    }

    private sealed class FilaConteo
    {
        public long RolId { get; set; }
        public long Cantidad { get; set; }
    }
}
