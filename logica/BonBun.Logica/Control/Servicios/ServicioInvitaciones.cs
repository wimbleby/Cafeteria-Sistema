
namespace BonBun.Control.Servicios;

/// <summary>
/// "Trae a un amigo": cada cliente tiene su código (AMIGO + 5 letras o números).
/// Quien se registra con ese código, o lo carga antes de su primera compra, queda
/// como invitado (una sola vez). El beneficio lo dan las promociones con segmento
/// INVITADOS (primera compra del invitado) e INVITADORES (para quien invitó, una vez
/// por cada amigo que ya hizo su primera compra): así se activan, pausan y ajustan
/// desde Promociones como cualquier otra.
/// </summary>
public sealed class ServicioInvitaciones
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloInvitaciones repo;
    private readonly modeloPerfiles perfiles;
    private readonly ServicioFidelizacion fidelizacion;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioInvitaciones(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloInvitaciones repo,
        modeloPerfiles perfiles,
        ServicioFidelizacion fidelizacion,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repo = repo;
        this.perfiles = perfiles;
        this.fidelizacion = fidelizacion;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const string Prefijo = "AMIGO";

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private async Task<long?> clienteActual() =>
        actor.UsuarioId is { } id && await perfiles.obtenerCliente(id) is not null ? id : null;

    /// <summary>El código del cliente (se crea la primera vez).</summary>
    private async Task<string> codigo(long usuarioId)
    {
        await fidelizacion.asegurarCuenta(usuarioId);
        for (var intento = 0; ; intento++)
        {
            if (await repo.codigoDe(usuarioId) is { } existente) return existente;
            try
            {
                await repo.asignarCodigo(usuarioId, ReglasFidelizacion.NuevoCodigo(Prefijo, 5));
            }
            catch (ExcepcionDuplicado) when (intento < 4)
            {
                // Código repetido: se intenta con otro.
            }
        }
    }

    public async Task<Resultado<MiInvitacionDto>> miInvitacion()
    {
        if (await clienteActual() is not { } cliente) return Error.Prohibido("Es solo para cuentas de clientes.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var dto = await armar(cliente);
        await tx.confirmar();
        return dto;
    }

    private async Task<MiInvitacionDto> armar(long cliente)
    {
        var codigo = await this.codigo(cliente);
        var completadas = await repo.completadas(cliente);
        var usados = await repo.beneficiosUsados(cliente);
        var invitadoPor = await repo.invitadoPor(cliente);
        var puedeUsar = invitadoPor is null && await repo.compras(cliente) == 0;
        return new MiInvitacionDto(codigo, await repo.invitados(cliente), completadas, Math.Max(0, completadas - usados),
            await repo.hayBeneficioActivo(), invitadoPor, puedeUsar,
            $"¡Te invito a Bon&Bun Coffee! Bajate la app, registrate con mi código {codigo} y tenés un descuento en tu primera compra ☕🐰");
    }

    /// <summary>Valida un código de invitación (para el registro). Devuelve quién invita.</summary>
    internal async Task<Resultado<long>> validarCodigo(string? codigo, long? invitadoUsuarioId)
    {
        var normalizado = ReglasFidelizacion.NormalizarCodigo(codigo);
        if (normalizado.Length == 0 || await repo.invitadorPorCodigo(normalizado) is not { } invitador)
            return Error.Validacion(new ErroresValidacion().Agregar("codigoInvitacion", "Ese código de invitación no existe. Revisalo (empieza con AMIGO)."));
        if (invitador == invitadoUsuarioId)
            return Error.Validacion(new ErroresValidacion().Agregar("codigoInvitacion", "No podés usar tu propio código."));
        return invitador;
    }

    internal Task registrar(long invitadoUsuarioId, long invitadorUsuarioId, string? codigo) =>
        repo.insertar(invitadoUsuarioId, invitadorUsuarioId, ReglasFidelizacion.NormalizarCodigo(codigo), Ahora);

    /// <summary>Un cliente que todavía no compró carga el código de quien lo invitó.</summary>
    public async Task<Resultado<MiInvitacionDto>> usarCodigo(PeticionCodigoInvitacion p)
    {
        if (await clienteActual() is not { } cliente) return Error.Prohibido("Es solo para cuentas de clientes.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        if (await repo.invitadoPor(cliente) is not null) return Error.Conflicto("Ya cargaste el código de quien te invitó.");
        if (await repo.compras(cliente) > 0) return Error.Conflicto("El código de invitación se carga antes de la primera compra.");
        var invitador = await validarCodigo(p.Codigo, cliente);
        if (!invitador.Exito) return invitador.Error!;
        try
        {
            await registrar(cliente, invitador.Valor, p.Codigo);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya cargaste el código de quien te invitó.");
        }
        await auditor.registrar(AccionesInvitacion.Usada, ResultadosAuditoria.Exito, "usuario", cliente, detalle: new { invitador = invitador.Valor });
        var dto = await armar(cliente);
        await tx.confirmar();
        return dto;
    }
}

internal static class AccionesInvitacion
{
    public const string Usada = "fidelizacion.invitacion";
}
