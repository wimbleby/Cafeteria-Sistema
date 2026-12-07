
namespace BonBun.Modelo;

public sealed class modeloAuditoria : modeloBase
{
    public Task insertar(RegistroAuditoria r) => ejecutar(
        """
        INSERT INTO registro_auditoria (ocurrido_en, usuario_id, sucursal_id, accion, entidad, entidad_id, resultado, motivo, detalle, ip)
        VALUES (@OcurridoEn, @UsuarioId, @SucursalId, @Accion, @Entidad, @EntidadId, @Resultado, @Motivo, @Detalle, @Ip)
        """, r);

    public async Task<Paginado<RegistroAuditoriaDto>> listar(FiltroAuditoria filtro, int pagina, int tamano,
        IReadOnlyCollection<long>? sucursalesVisibles)
    {
        var condiciones = new List<string>();
        var p = new Parametros();
        if (!string.IsNullOrWhiteSpace(filtro.Accion))
        {
            condiciones.Add("a.accion LIKE @accion");
            p.Add("accion", filtro.Accion.Trim().Replace("%", "\\%").Replace("_", "\\_") + "%");
        }
        if (!string.IsNullOrWhiteSpace(filtro.Resultado))
        {
            condiciones.Add("a.resultado = @resultado");
            p.Add("resultado", filtro.Resultado);
        }
        if (filtro.UsuarioId is { } usuarioId)
        {
            condiciones.Add("a.usuario_id = @usuarioId");
            p.Add("usuarioId", usuarioId);
        }
        if (filtro.Desde is { } desde)
        {
            condiciones.Add("a.ocurrido_en >= @desde");
            p.Add("desde", desde.ToUniversalTime());
        }
        if (filtro.Hasta is { } hasta)
        {
            condiciones.Add("a.ocurrido_en <= @hasta");
            p.Add("hasta", hasta.ToUniversalTime());
        }
        if (sucursalesVisibles is not null)
        {
            if (sucursalesVisibles.Count == 0)
            {
                condiciones.Add("1 = 0");
            }
            else
            {
                // Eventos de la sucursal o hechos por empleados de la sucursal.
                condiciones.Add(
                    """
                    (a.sucursal_id IN @sucursales OR a.usuario_id IN (
                        SELECT e.usuario_id FROM empleado e
                        JOIN empleado_sucursal es ON es.empleado_id = e.id
                        WHERE es.sucursal_id IN @sucursales))
                    """);
                p.Add("sucursales", sucursalesVisibles.ToArray());
            }
        }
        var where = condiciones.Count == 0 ? "" : "WHERE " + string.Join(" AND ", condiciones);

        var total = await escalar<long>($"SELECT COUNT(*) FROM registro_auditoria a {where}", p);
        p.Add("tamano", tamano);
        p.Add("salto", (pagina - 1) * tamano);
        var filas = await consultar<FilaAuditoria>(
            $"""
            SELECT a.id, a.ocurrido_en, a.usuario_id, CONCAT(u.nombre, ' ', u.apellido) AS usuario_nombre, a.sucursal_id,
                   a.accion, a.entidad, a.entidad_id, a.resultado, a.motivo, CAST(a.detalle AS CHAR) AS detalle, a.ip
            FROM registro_auditoria a LEFT JOIN usuario u ON u.id = a.usuario_id
            {where}
            ORDER BY a.ocurrido_en DESC, a.id DESC
            LIMIT @tamano OFFSET @salto
            """, p);

        var elementos = filas.Select(f => new RegistroAuditoriaDto(f.Id, f.OcurridoEn, f.UsuarioId, f.UsuarioNombre, f.SucursalId,
            f.Accion, f.Entidad, f.EntidadId, f.Resultado, f.Motivo, f.Detalle, f.Ip)).ToList();
        return new Paginado<RegistroAuditoriaDto>(elementos, pagina, tamano, (int)total);
    }

    private sealed class FilaAuditoria
    {
        public long Id { get; set; }
        public DateTime OcurridoEn { get; set; }
        public long? UsuarioId { get; set; }
        public string? UsuarioNombre { get; set; }
        public long? SucursalId { get; set; }
        public string Accion { get; set; } = "";
        public string? Entidad { get; set; }
        public string? EntidadId { get; set; }
        public string Resultado { get; set; } = "";
        public string? Motivo { get; set; }
        public string? Detalle { get; set; }
        public string? Ip { get; set; }
    }
}
