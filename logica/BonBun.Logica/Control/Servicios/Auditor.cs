using System.Text.Json;

namespace BonBun.Control.Servicios;

/// <summary>
/// Escribe en el registro de auditoría. Usa la conexión de la unidad de
/// trabajo: si hay una transacción abierta, el registro se confirma o se
/// revierte junto con la operación auditada.
/// Nunca recibe contraseñas ni tokens: solo identificadores y motivos.
/// </summary>
public sealed class Auditor
{
    // Atributos de instancia
    private readonly modeloAuditoria repositorio;
    private readonly ContextoUsuario contexto;
    private readonly TimeProvider reloj;

    // Constructores
    public Auditor(
        modeloAuditoria repositorio,
        ContextoUsuario contexto,
        TimeProvider reloj)
    {
        this.repositorio = repositorio;
        this.contexto = contexto;
        this.reloj = reloj;
    }

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    public Task registrar(
        string accion,
        string resultado,
        string? entidad = null,
        object? entidadId = null,
        string? motivo = null,
        object? detalle = null,
        long? usuarioId = null,
        long? sucursalId = null)
    {
        var registro = new RegistroAuditoria
        {
            OcurridoEn = reloj.GetUtcNow().UtcDateTime,
            UsuarioId = usuarioId ?? contexto.UsuarioId,
            SucursalId = sucursalId,
            Accion = accion,
            Entidad = entidad,
            EntidadId = entidadId?.ToString(),
            Resultado = resultado,
            Motivo = Recortar(motivo, 255),
            Detalle = detalle is null ? null : JsonSerializer.Serialize(detalle, OpcionesJson),
            Ip = Recortar(contexto.Ip, 45),
        };
        return repositorio.insertar(registro);
    }

    private static string? Recortar(string? valor, int max) =>
        valor is null ? null : valor.Length <= max ? valor : valor[..max];
}
