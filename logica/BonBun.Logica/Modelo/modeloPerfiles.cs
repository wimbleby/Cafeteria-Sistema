
namespace BonBun.Modelo;

public sealed class modeloPerfiles : modeloBase
{
    public Task<long> insertarCliente(Cliente c) => insertar(
        """
        INSERT INTO cliente (usuario_id, apodo, fecha_nacimiento, acepta_comunicaciones, consentimiento_comunicaciones_en,
            terminos_aceptados_en, creado_en, actualizado_en)
        VALUES (@UsuarioId, @Apodo, @FechaNacimiento, @AceptaComunicaciones, @ConsentimientoComunicacionesEn,
            @TerminosAceptadosEn, @CreadoEn, @ActualizadoEn)
        """, c);

    public Task<Cliente?> obtenerCliente(long usuarioId) => consultarUno<Cliente>(
        """
        SELECT id, usuario_id, apodo, fecha_nacimiento, acepta_comunicaciones, consentimiento_comunicaciones_en,
               terminos_aceptados_en, sucursal_preferida_id, notas_preferencias, creado_en, actualizado_en
        FROM cliente WHERE usuario_id = @usuarioId
        """, new { usuarioId });

    public Task<long> insertarEmpleado(Empleado e) => insertar(
        """
        INSERT INTO empleado (usuario_id, legajo, fecha_ingreso, estado_laboral, creado_en, actualizado_en)
        VALUES (@UsuarioId, @Legajo, @FechaIngreso, @EstadoLaboral, @CreadoEn, @ActualizadoEn)
        """, e);

    public Task<Empleado?> obtenerEmpleado(long usuarioId) => consultarUno<Empleado>(
        """
        SELECT id, usuario_id, legajo, fecha_ingreso, estado_laboral, creado_en, actualizado_en
        FROM empleado WHERE usuario_id = @usuarioId
        """, new { usuarioId });

    public async Task<bool> existeLegajo(string legajo) =>
        await escalar<long>("SELECT COUNT(*) FROM empleado WHERE legajo = @legajo", new { legajo }) > 0;

    public async Task asignarSucursal(long empleadoId, long sucursalId, bool esPrincipal, DateTime ahora)
    {
        if (esPrincipal)
            await ejecutar("UPDATE empleado_sucursal SET es_principal = 0 WHERE empleado_id = @empleadoId", new { empleadoId });
        await ejecutar(
            """
            INSERT INTO empleado_sucursal (empleado_id, sucursal_id, es_principal, asignado_en)
            VALUES (@empleadoId, @sucursalId, @esPrincipal, @ahora)
            ON DUPLICATE KEY UPDATE es_principal = @esPrincipal
            """, new { empleadoId, sucursalId, esPrincipal, ahora });
    }

    public async Task<IReadOnlyList<SucursalAsignada>> obtenerSucursales(long usuarioId)
    {
        var filas = await consultar<FilaSucursal>(
            """
            SELECT s.id, s.codigo, s.nombre, es.es_principal
            FROM empleado e
            JOIN empleado_sucursal es ON es.empleado_id = e.id
            JOIN sucursal s ON s.id = es.sucursal_id
            WHERE e.usuario_id = @usuarioId AND s.activa = 1
            ORDER BY es.es_principal DESC, s.nombre
            """, new { usuarioId });
        return filas.Select(f => new SucursalAsignada(f.Id, f.Codigo, f.Nombre, f.EsPrincipal)).ToList();
    }

    private sealed class FilaSucursal
    {
        public long Id { get; set; }
        public string Codigo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public bool EsPrincipal { get; set; }
    }
}
