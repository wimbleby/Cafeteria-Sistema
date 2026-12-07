
namespace BonBun.Modelo;

public sealed class modeloCuentas : modeloBase
{
    public Task actualizarIdentidad(long usuarioId, string nombre, string apellido, string? telefono, DateTime ahora) => ejecutar(
        "UPDATE usuario SET nombre = @nombre, apellido = @apellido, telefono = @telefono, actualizado_en = @ahora WHERE id = @usuarioId",
        new { usuarioId, nombre, apellido, telefono, ahora });

    public Task actualizarCliente(long clienteId, string? apodo, DateTime? fechaNacimiento, bool aceptaComunicaciones, DateTime? consentimientoEn,
        long? sucursalPreferidaId, DateTime ahora) => ejecutar(
        """
        UPDATE cliente SET apodo = @apodo, fecha_nacimiento = @fechaNacimiento, acepta_comunicaciones = @aceptaComunicaciones,
            consentimiento_comunicaciones_en = @consentimientoEn, sucursal_preferida_id = @sucursalPreferidaId, actualizado_en = @ahora
        WHERE id = @clienteId
        """, new { clienteId, apodo, fechaNacimiento, aceptaComunicaciones, consentimientoEn, sucursalPreferidaId, ahora });

    public Task actualizarNotas(long clienteId, string? notas, DateTime ahora) => ejecutar(
        "UPDATE cliente SET notas_preferencias = @notas, actualizado_en = @ahora WHERE id = @clienteId",
        new { clienteId, notas, ahora });

    public async Task<IReadOnlyList<FavoritoDto>> listarFavoritos(long clienteId)
    {
        var filas = await consultar<FilaFavorito>(
            """
            SELECT p.id AS ProductoId, p.nombre AS Nombre, c.nombre AS Categoria, i.codigo AS ImagenCodigo,
                   (p.activo = 1 AND c.activa = 1) AS Activo, f.creado_en AS AgregadoEn
            FROM cliente_favorito f
            JOIN producto p ON p.id = f.producto_id
            JOIN categoria c ON c.id = p.categoria_id
            LEFT JOIN imagen i ON i.id = p.imagen_id
            WHERE f.cliente_id = @clienteId
            ORDER BY f.creado_en DESC
            """, new { clienteId });
        return filas.Select(f => new FavoritoDto(f.ProductoId, f.Nombre, f.Categoria, f.ImagenCodigo, f.Activo != 0, f.AgregadoEn)).ToList();
    }

    public async Task<IReadOnlySet<long>> idsFavoritos(long clienteId) =>
        (await consultar<long>("SELECT producto_id FROM cliente_favorito WHERE cliente_id = @clienteId", new { clienteId })).ToHashSet();

    public Task agregarFavorito(long clienteId, long productoId, DateTime ahora) => ejecutar(
        """
        INSERT INTO cliente_favorito (cliente_id, producto_id, creado_en) VALUES (@clienteId, @productoId, @ahora)
        ON DUPLICATE KEY UPDATE cliente_id = cliente_id
        """, new { clienteId, productoId, ahora });

    public Task quitarFavorito(long clienteId, long productoId) => ejecutar(
        "DELETE FROM cliente_favorito WHERE cliente_id = @clienteId AND producto_id = @productoId", new { clienteId, productoId });

    public async Task<IReadOnlyDictionary<long, long>> listarPreferencias(long clienteId) =>
        (await consultar<FilaPreferencia>(
            "SELECT grupo_id AS GrupoId, complemento_id AS ComplementoId FROM cliente_preferencia WHERE cliente_id = @clienteId",
            new { clienteId })).ToDictionary(f => f.GrupoId, f => f.ComplementoId);

    public async Task reemplazarPreferencias(long clienteId, IReadOnlyDictionary<long, long> preferencias, DateTime ahora)
    {
        await ejecutar("DELETE FROM cliente_preferencia WHERE cliente_id = @clienteId", new { clienteId });
        foreach (var (grupoId, complementoId) in preferencias)
            await ejecutar(
                """
                INSERT INTO cliente_preferencia (cliente_id, grupo_id, complemento_id, actualizado_en)
                VALUES (@clienteId, @grupoId, @complementoId, @ahora)
                """, new { clienteId, grupoId, complementoId, ahora });
    }

    public async Task<IReadOnlyList<SesionResumenDto>> listarSesiones(long usuarioId, DateTime ahora)
    {
        var filas = await consultar<Sesion>(
            """
            SELECT id, usuario_id, creada_en, expira_en, ultimo_uso_en, revocada_en, ip, dispositivo
            FROM sesion WHERE usuario_id = @usuarioId ORDER BY creada_en DESC LIMIT 200
            """, new { usuarioId });
        return filas.Select(s => new SesionResumenDto(s.CreadaEn, s.UltimoUsoEn, s.ExpiraEn, s.EstaVigente(ahora), s.Dispositivo, s.Ip)).ToList();
    }

    public async Task<IReadOnlyList<ActividadDto>> listarActividad(long usuarioId, int limite)
    {
        var filas = await consultar<FilaActividad>(
            """
            SELECT ocurrido_en AS OcurridoEn, accion AS Accion, resultado AS Resultado, ip AS Ip
            FROM registro_auditoria WHERE usuario_id = @usuarioId
            ORDER BY ocurrido_en DESC, id DESC LIMIT @limite
            """, new { usuarioId, limite });
        return filas.Select(f => new ActividadDto(f.OcurridoEn, f.Accion, f.Resultado, f.Ip)).ToList();
    }

    public async Task anonimizarCliente(long usuarioId, long clienteId, string emailAnonimo, string passwordHash, string sello, DateTime ahora)
    {
        await ejecutar(
            """
            UPDATE usuario SET email = @emailAnonimo, email_normalizado = @emailAnonimo, nombre = 'Cliente', apellido = 'eliminado',
                telefono = NULL, activo = 0, password_hash = @passwordHash, sello_seguridad = @sello, debe_cambiar_password = 0,
                intentos_fallidos = 0, bloqueado_hasta = NULL, actualizado_en = @ahora
            WHERE id = @usuarioId
            """, new { usuarioId, emailAnonimo, passwordHash, sello, ahora });
        await ejecutar(
            """
            UPDATE cliente SET apodo = NULL, fecha_nacimiento = NULL, acepta_comunicaciones = 0, consentimiento_comunicaciones_en = NULL,
                sucursal_preferida_id = NULL, notas_preferencias = NULL, actualizado_en = @ahora
            WHERE id = @clienteId
            """, new { clienteId, ahora });
        await ejecutar("DELETE FROM cliente_favorito WHERE cliente_id = @clienteId", new { clienteId });
        await ejecutar("DELETE FROM cliente_preferencia WHERE cliente_id = @clienteId", new { clienteId });
        // Las sesiones guardan IP y dispositivo: se borran esos datos (las filas quedan revocadas por el servicio).
        await ejecutar("UPDATE sesion SET ip = NULL, dispositivo = NULL WHERE usuario_id = @usuarioId", new { usuarioId });
    }

    private sealed class FilaFavorito
    {
        public long ProductoId { get; set; }
        public string Nombre { get; set; } = "";
        public string Categoria { get; set; } = "";
        public string? ImagenCodigo { get; set; }
        public long Activo { get; set; }
        public DateTime AgregadoEn { get; set; }
    }

    private sealed class FilaPreferencia
    {
        public long GrupoId { get; set; }
        public long ComplementoId { get; set; }
    }

    private sealed class FilaActividad
    {
        public DateTime OcurridoEn { get; set; }
        public string Accion { get; set; } = "";
        public string Resultado { get; set; } = "";
        public string? Ip { get; set; }
    }
}
