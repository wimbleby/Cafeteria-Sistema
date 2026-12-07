
namespace BonBun.Modelo;

/// <summary>Ficha y documentos de los empleados (V013).</summary>
public sealed class modeloPersonal : modeloBase
{
    public Task<FichaEmpleado?> obtenerFicha(long empleadoId) => consultarUno<FichaEmpleado>(
        """
        SELECT empleado_id, dni, cuil, fecha_nacimiento, nacionalidad, domicilio, localidad,
               emergencia_nombre, emergencia_vinculo, emergencia_telefono,
               grupo_sanguineo, obra_social, obra_social_numero, salud_observaciones, apto_medico_vence,
               actualizado_en, actualizado_por_id
        FROM empleado_ficha WHERE empleado_id = @empleadoId
        """, new { empleadoId });

    public Task guardarFicha(FichaEmpleado f) => ejecutar(
        """
        INSERT INTO empleado_ficha (empleado_id, dni, cuil, fecha_nacimiento, nacionalidad, domicilio, localidad,
            emergencia_nombre, emergencia_vinculo, emergencia_telefono,
            grupo_sanguineo, obra_social, obra_social_numero, salud_observaciones, apto_medico_vence,
            actualizado_en, actualizado_por_id)
        VALUES (@EmpleadoId, @Dni, @Cuil, @FechaNacimiento, @Nacionalidad, @Domicilio, @Localidad,
            @EmergenciaNombre, @EmergenciaVinculo, @EmergenciaTelefono,
            @GrupoSanguineo, @ObraSocial, @ObraSocialNumero, @SaludObservaciones, @AptoMedicoVence,
            @ActualizadoEn, @ActualizadoPorId)
        ON DUPLICATE KEY UPDATE
            dni = VALUES(dni), cuil = VALUES(cuil), fecha_nacimiento = VALUES(fecha_nacimiento),
            nacionalidad = VALUES(nacionalidad), domicilio = VALUES(domicilio), localidad = VALUES(localidad),
            emergencia_nombre = VALUES(emergencia_nombre), emergencia_vinculo = VALUES(emergencia_vinculo),
            emergencia_telefono = VALUES(emergencia_telefono), grupo_sanguineo = VALUES(grupo_sanguineo),
            obra_social = VALUES(obra_social), obra_social_numero = VALUES(obra_social_numero),
            salud_observaciones = VALUES(salud_observaciones), apto_medico_vence = VALUES(apto_medico_vence),
            actualizado_en = VALUES(actualizado_en), actualizado_por_id = VALUES(actualizado_por_id)
        """, f);

    public async Task<bool> dniEnUso(string dni, long empleadoId) =>
        await escalar<long>("SELECT COUNT(*) FROM empleado_ficha WHERE dni = @dni AND empleado_id <> @empleadoId", new { dni, empleadoId }) > 0;

    public async Task<bool> cuilEnUso(string cuil, long empleadoId) =>
        await escalar<long>("SELECT COUNT(*) FROM empleado_ficha WHERE cuil = @cuil AND empleado_id <> @empleadoId", new { cuil, empleadoId }) > 0;

    public Task<IReadOnlyList<DocumentoEmpleado>> listarDocumentos(long empleadoId) => consultar<DocumentoEmpleado>(
        """
        SELECT d.id, d.empleado_id, d.tipo, d.nombre_archivo, d.tipo_mime, d.tamano_bytes, d.sha256, d.descripcion,
               d.subido_en, d.subido_por_id, CONCAT(u.nombre, ' ', u.apellido) AS subido_por
        FROM empleado_documento d LEFT JOIN usuario u ON u.id = d.subido_por_id
        WHERE d.empleado_id = @empleadoId
        ORDER BY FIELD(d.tipo, 'DNI', 'CURRICULUM', 'FICHA_MEDICA', 'OTRO'), d.subido_en DESC
        """, new { empleadoId });

    public Task<DocumentoEmpleado?> obtenerDocumento(long id, bool conContenido) => consultarUno<DocumentoEmpleado>(
        $"""
        SELECT id, empleado_id, tipo, nombre_archivo, tipo_mime, tamano_bytes, sha256, descripcion, subido_en, subido_por_id
               {(conContenido ? ", contenido" : "")}
        FROM empleado_documento WHERE id = @id
        """, new { id });

    public Task<long> insertarDocumento(DocumentoEmpleado d) => insertar(
        """
        INSERT INTO empleado_documento (empleado_id, tipo, nombre_archivo, tipo_mime, tamano_bytes, sha256, contenido, descripcion, subido_en, subido_por_id)
        VALUES (@EmpleadoId, @Tipo, @NombreArchivo, @TipoMime, @TamanoBytes, @Sha256, @Contenido, @Descripcion, @SubidoEn, @SubidoPorId)
        """, d);

    public Task borrarDocumento(long id) => ejecutar("DELETE FROM empleado_documento WHERE id = @id", new { id });

    public Task<long?> usuarioDeEmpleado(long empleadoId) =>
        consultarUno<long?>("SELECT usuario_id FROM empleado WHERE id = @empleadoId", new { empleadoId });
}
