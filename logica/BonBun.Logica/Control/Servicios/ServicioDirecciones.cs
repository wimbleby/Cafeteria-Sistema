
namespace BonBun.Control.Servicios;

/// <summary>
/// Direcciones de entrega del cliente. Esta versión no las busca en un mapa por internet:
/// el envío se cobra con el costo fijo de la sucursal.
/// </summary>
public sealed class ServicioDirecciones
{
    // Atributos de instancia
    private readonly modeloDirecciones direcciones;
    private readonly modeloPerfiles perfiles;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioDirecciones(
        modeloDirecciones direcciones,
        modeloPerfiles perfiles,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.direcciones = direcciones;
        this.perfiles = perfiles;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoDirecciones = 10;
    private const string SoloClientes = "Las direcciones de entrega son para cuentas de cliente.";

    public async Task<Resultado<IReadOnlyList<DireccionDto>>> listar()
    {
        var cliente = await this.cliente();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        return Resultado<IReadOnlyList<DireccionDto>>.Ok((await direcciones.listar(cliente.Id)).Where(d => d.Activa).Select(ADto).ToList());
    }

    public async Task<Resultado<DireccionDto>> crear(PeticionDireccion p)
    {
        var cliente = await this.cliente();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        var errores = Validar(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        if ((await direcciones.listar(cliente.Id)).Count(d => d.Activa) >= MaximoDirecciones)
            return Error.Conflicto($"Podés guardar hasta {MaximoDirecciones} direcciones.");

        var direccion = new ClienteDireccion { ClienteId = cliente.Id, Activa = true };
        await Completar(direccion, p);
        direccion.Id = await direcciones.insertar(direccion, reloj.GetUtcNow().UtcDateTime);
        return ADto(direccion);
    }

    public async Task<Resultado<DireccionDto>> actualizar(long id, PeticionDireccion p)
    {
        var cliente = await this.cliente();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        var direccion = await direcciones.obtener(id);
        if (direccion is null || direccion.ClienteId != cliente.Id || !direccion.Activa) return Error.NoEncontrado("No existe la dirección.");
        var errores = Validar(p);
        if (errores.HayErrores) return Error.Validacion(errores);
        await Completar(direccion, p);
        await direcciones.actualizar(direccion, reloj.GetUtcNow().UtcDateTime);
        return ADto(direccion);
    }

    public async Task<Resultado> eliminar(long id)
    {
        var cliente = await this.cliente();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        var direccion = await direcciones.obtener(id);
        if (direccion is null || direccion.ClienteId != cliente.Id || !direccion.Activa) return Error.NoEncontrado("No existe la dirección.");
        direccion.Activa = false;
        await direcciones.actualizar(direccion, reloj.GetUtcNow().UtcDateTime);
        return Resultado.Ok();
    }

    private async Task Completar(ClienteDireccion d, PeticionDireccion p)
    {
        var calle = p.CalleNumero!.Trim();
        var ciudad = p.Ciudad!.Trim();
        var cambioUbicacion = d.Id == 0 || calle != d.CalleNumero || ciudad != d.Ciudad || d.Latitud is null;
        d.Alias = p.Alias!.Trim();
        d.CalleNumero = calle;
        d.PisoDepto = ReglasDatos.LimpiarOpcional(p.PisoDepto);
        d.Ciudad = ciudad;
        d.Referencias = ReglasDatos.LimpiarOpcional(p.Referencias);
        // Esta versión no busca la dirección en un mapa por internet: si cambia la calle o la ciudad,
        // se borran las coordenadas viejas y el envío se cobra con el costo fijo de la sucursal.
        if (cambioUbicacion)
        {
            d.Latitud = null;
            d.Longitud = null;
        }
        await Task.CompletedTask;
    }

    private static ErroresValidacion Validar(PeticionDireccion p) => new ErroresValidacion()
        .AgregarSi(!ReglasCatalogo.TextoValido(p.Alias, 40), "alias", "Poné un nombre para reconocerla (Casa, Trabajo...).")
        .AgregarSi(!ReglasCatalogo.TextoValido(p.CalleNumero, 120) || p.CalleNumero!.Trim().Length < 3 || !p.CalleNumero.Any(char.IsDigit),
            "calleNumero", "Escribí la calle y el número (por ejemplo: Alsina 123).")
        .AgregarSi(!ReglasCatalogo.OpcionalValido(p.PisoDepto, 40), "pisoDepto", "Piso y departamento: hasta 40 caracteres.")
        .AgregarSi(!ReglasCatalogo.TextoValido(p.Ciudad, 80) || p.Ciudad!.Trim().Length < 2, "ciudad", "Escribí la ciudad.")
        .AgregarSi(!ReglasCatalogo.OpcionalValido(p.Referencias, 200), "referencias", "Las referencias no pueden superar los 200 caracteres.");

    private async Task<Cliente?> cliente() => actor.UsuarioId is { } id ? await perfiles.obtenerCliente(id) : null;

    public static DireccionDto ADto(ClienteDireccion d) =>
        new(d.Id, d.Alias, d.CalleNumero, d.PisoDepto, d.Ciudad, d.Referencias, d.Latitud is not null && d.Longitud is not null);
}
