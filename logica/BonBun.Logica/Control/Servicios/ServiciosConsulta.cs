
namespace BonBun.Control.Servicios;

/// <summary>Consulta del registro de auditoría, limitada a las sucursales visibles.</summary>
public sealed class ServicioAuditoria
{
    // Atributos de instancia
    private readonly modeloAuditoria repositorio;
    private readonly ContextoUsuario actor;

    // Constructores
    public ServicioAuditoria(
        modeloAuditoria repositorio,
        ContextoUsuario actor)
    {
        this.repositorio = repositorio;
        this.actor = actor;
    }

    public async Task<Resultado<Paginado<RegistroAuditoriaDto>>> listar(FiltroAuditoria filtro)
    {
        if (filtro.Desde is { } desde && filtro.Hasta is { } hasta && desde > hasta)
            return Error.Validacion("La fecha \"desde\" no puede ser posterior a \"hasta\".");
        if (filtro.Resultado is not null
            && filtro.Resultado is not (ResultadosAuditoria.Exito or ResultadosAuditoria.Fallo or ResultadosAuditoria.Denegado))
            return Error.Validacion("El resultado debe ser EXITO, FALLO o DENEGADO.");
        if (filtro.Accion is { Length: > 60 })
            return Error.Validacion("La acción no puede superar los 60 caracteres.");

        var (pagina, tamano) = Paginacion.Normalizar(filtro.Pagina, filtro.Tamano);
        var visibles = actor.Tiene(Permisos.SucursalesTodas) ? null : actor.SucursalIds;
        return await repositorio.listar(filtro, pagina, tamano, visibles);
    }
}

/// <summary>
/// Sucursales: consulta (solo las visibles) y alta o modificación (superadministrador).
/// Siempre tiene que quedar al menos una sucursal activa.
/// </summary>
public sealed class ServicioSucursales
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloSucursales repositorio;
    private readonly modeloCaja cajas;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioSucursales(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloSucursales repositorio,
        modeloCaja cajas,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repositorio = repositorio;
        this.cajas = cajas;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const string ZonaPorDefecto = "America/Argentina/Buenos_Aires";

    public Task<IReadOnlyList<SucursalDetalleDto>> listar() =>
        repositorio.listarDetalle(actor.Tiene(Permisos.SucursalesTodas) ? null : actor.SucursalIds);

    public async Task<Resultado<SucursalDetalleDto>> crear(PeticionSucursal peticion)
    {
        var errores = Validar(peticion, exigirCodigo: true);
        if (errores.HayErrores) return Error.Validacion(errores);
        var codigo = peticion.Codigo!.Trim().ToUpperInvariant();
        if (await repositorio.existeCodigo(codigo))
            return Error.Conflicto("Ya existe una sucursal con ese código.");

        var sucursal = Armar(new Sucursal { Codigo = codigo }, peticion);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            sucursal.Id = await repositorio.insertar(sucursal, reloj.GetUtcNow().UtcDateTime);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe una sucursal con ese código.");
        }
        // Toda sucursal nueva arranca con una caja para poder cobrar.
        await cajas.insertarCaja(new Caja { SucursalId = sucursal.Id, Nombre = "Caja 1", Activa = true }, reloj.GetUtcNow().UtcDateTime);
        await auditor.registrar(AccionesAuditoria.SucursalCreada, ResultadosAuditoria.Exito, "sucursal", sucursal.Id,
            detalle: new { sucursal.Codigo, sucursal.Nombre }, sucursalId: sucursal.Id);
        await tx.confirmar();
        return (await repositorio.listarDetalle([sucursal.Id])).First();
    }

    public async Task<Resultado<SucursalDetalleDto>> actualizar(long id, PeticionSucursal peticion)
    {
        var errores = Validar(peticion, exigirCodigo: false);
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var sucursal = await repositorio.obtener(id, bloquearFila: true);
        if (sucursal is null) return Error.NoEncontrado("No existe la sucursal.");
        var antes = new { sucursal.Nombre, sucursal.Activa };
        var activa = peticion.Activa ?? sucursal.Activa;
        if (sucursal.Activa && !activa && await repositorio.contarActivas(bloquear: true) <= 1)
            return Error.Conflicto("Tiene que quedar al menos una sucursal activa.");

        Armar(sucursal, peticion);
        sucursal.Activa = activa;
        await repositorio.actualizar(sucursal, reloj.GetUtcNow().UtcDateTime);
        await auditor.registrar(AccionesAuditoria.SucursalActualizada, ResultadosAuditoria.Exito, "sucursal", id,
            detalle: new { antes, despues = new { sucursal.Nombre, sucursal.Activa } }, sucursalId: id);
        await tx.confirmar();
        return (await repositorio.listarDetalle([id])).First();
    }

    /// <summary>
    /// Retiro y delivery de la sucursal: radio, envío fijo y monto para envío gratis.
    /// Lo configura quien gestiona precios y tiene la sucursal asignada. Para hacer
    /// delivery la sucursal necesita su ubicación (se toma de la dirección o se carga a mano).
    /// </summary>
    public async Task<Resultado<SucursalDetalleDto>> actualizarDelivery(long id, PeticionDeliverySucursal p)
    {
        if (!actor.Tiene(Permisos.SucursalesTodas) && !actor.SucursalIds.Contains(id))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var errores = new ErroresValidacion()
            .AgregarSi(p.RadioKm is { } r && r is < ReglasDelivery.RadioMinimoKm or > ReglasDelivery.RadioMaximoKm, "radioKm",
                $"El radio debe estar entre {ReglasDelivery.RadioMinimoKm} y {ReglasDelivery.RadioMaximoKm:0} km.")
            .AgregarSi(p.CostoEnvio is not null && !ReglasPrecio.Valido(p.CostoEnvio, permiteCero: true), "costoEnvio", "El costo de envío no es válido.")
            .AgregarSi(p.GratisDesde is not null && !ReglasPrecio.Valido(p.GratisDesde, permiteCero: false), "gratisDesde",
                "El monto para envío gratis debe ser mayor a 0 (o dejalo vacío).")
            .AgregarSi((p.Latitud is null) != (p.Longitud is null) || (p.Latitud is not null && !ReglasDelivery.CoordenadasValidas(p.Latitud, p.Longitud)),
                "latitud", "Cargá latitud y longitud juntas, por ejemplo -38.7183 y -62.2663.");
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var s = await repositorio.obtener(id, bloquearFila: true);
        if (s is null) return Error.NoEncontrado("No existe la sucursal.");
        s.RetiroActivo = p.RetiroActivo ?? s.RetiroActivo;
        s.DeliveryActivo = p.DeliveryActivo ?? s.DeliveryActivo;
        s.DeliveryRadioKm = p.RadioKm ?? s.DeliveryRadioKm;
        s.DeliveryCosto = p.CostoEnvio ?? s.DeliveryCosto;
        s.DeliveryGratisDesde = p.GratisDesde;
        if (p.Latitud is not null)
        {
            s.Latitud = Math.Round(p.Latitud.Value, 6);
            s.Longitud = Math.Round(p.Longitud!.Value, 6);
        }
        await repositorio.actualizarDelivery(s, reloj.GetUtcNow().UtcDateTime);
        await auditor.registrar(AccionesAuditoria.DeliveryConfigurado, ResultadosAuditoria.Exito, "sucursal", id,
            detalle: new { s.RetiroActivo, s.DeliveryActivo, s.DeliveryRadioKm, s.DeliveryCosto, s.DeliveryGratisDesde }, sucursalId: id);
        await tx.confirmar();
        return (await repositorio.listarDetalle([id])).First();
    }

    private static Sucursal Armar(Sucursal s, PeticionSucursal p)
    {
        s.Nombre = p.Nombre!.Trim();
        s.Direccion = ReglasDatos.LimpiarOpcional(p.Direccion);
        s.Ciudad = ReglasDatos.LimpiarOpcional(p.Ciudad);
        s.Telefono = ReglasDatos.LimpiarOpcional(p.Telefono);
        s.Email = ReglasDatos.LimpiarOpcional(p.Email);
        s.ZonaHoraria = ReglasDatos.LimpiarOpcional(p.ZonaHoraria) ?? (string.IsNullOrEmpty(s.ZonaHoraria) ? ZonaPorDefecto : s.ZonaHoraria);
        s.Activa = p.Activa ?? (s.Id == 0 || s.Activa);
        return s;
    }

    private static ErroresValidacion Validar(PeticionSucursal p, bool exigirCodigo) => new ErroresValidacion()
        .AgregarSi(exigirCodigo && !CodigoValido(p.Codigo), "codigo",
            "El código debe tener entre 2 y 20 caracteres: letras, números, guion o guion bajo (por ejemplo NORTE o BAHIA_2).")
        .AgregarSi(!ReglasCatalogo.TextoValido(p.Nombre, 100), "nombre", "Ingresá un nombre (hasta 100 caracteres).")
        .AgregarSi(!ReglasCatalogo.OpcionalValido(p.Direccion, 200), "direccion", "La dirección no puede superar los 200 caracteres.")
        .AgregarSi(!ReglasCatalogo.OpcionalValido(p.Ciudad, 80), "ciudad", "La ciudad no puede superar los 80 caracteres.")
        .AgregarSi(!ReglasDatos.TelefonoValido(p.Telefono), "telefono", "El teléfono no es válido.")
        .AgregarSi(!string.IsNullOrWhiteSpace(p.Email) && !ReglasDatos.EmailValido(p.Email), "email", "El email no es válido.")
        .AgregarSi(!ZonaValida(p.ZonaHoraria), "zonaHoraria", "La zona horaria no es válida (por ejemplo America/Argentina/Buenos_Aires).");

    private static bool CodigoValido(string? codigo)
    {
        var c = codigo?.Trim().ToUpperInvariant();
        return c is { Length: >= 2 and <= 20 } && c.All(x => x is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-');
    }

    private static bool ZonaValida(string? zona)
    {
        if (string.IsNullOrWhiteSpace(zona)) return true;
        var z = zona.Trim();
        if (z.Length > 64) return false;
        if (z.StartsWith("America/Argentina/", StringComparison.Ordinal) && z.Length > 18 && z[18..].All(c => char.IsLetter(c) || c == '_'))
            return true;
        return TimeZoneInfo.TryFindSystemTimeZoneById(z, out _);
    }
}
