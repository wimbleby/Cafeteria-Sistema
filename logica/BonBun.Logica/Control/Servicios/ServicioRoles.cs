
namespace BonBun.Control.Servicios;

/// <summary>
/// Roles configurables. Reglas:
///  * El rol SUPERADMIN no se edita (siempre tiene todos sus permisos).
///  * Los roles del sistema no se pueden desactivar ni cambiar de código.
///  * Solo podés agregar o quitar permisos que vos mismo tenés.
/// </summary>
public sealed class ServicioRoles
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloRoles roles;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioRoles(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloRoles roles,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.roles = roles;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<PermisoDto>> listarPermisos() =>
        (await roles.listarPermisos())
            .OrderBy(p => p.Orden).ThenBy(p => p.Codigo, StringComparer.Ordinal)
            .Select(p => new PermisoDto(p.Codigo, p.Modulo, p.Nombre, p.Descripcion, p.Orden))
            .ToList();

    public async Task<IReadOnlyList<RolDto>> listarRoles()
    {
        var lista = await roles.listar();
        var permisosPorRol = await roles.obtenerPermisosPorRol();
        var usuariosPorRol = await roles.contarUsuariosPorRol();
        return lista.Select(r => ADto(r, permisosPorRol, usuariosPorRol)).ToList();
    }

    public async Task<Resultado<RolDto>> crear(PeticionCrearRol peticion)
    {
        var codigo = peticion.Codigo?.Trim().ToUpperInvariant();
        var tipo = peticion.TipoCuenta?.Trim().ToUpperInvariant();
        var codigosPermiso = NormalizarPermisos(peticion.Permisos);

        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasDatos.CodigoRolValido(codigo), "codigo",
                "El código debe tener entre 3 y 40 caracteres: letras mayúsculas, números o guion bajo, empezando con una letra.")
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Nombre), "nombre", "Ingresá un nombre (hasta 80 caracteres).")
            .AgregarSi(peticion.Descripcion is { Length: > 255 }, "descripcion", "La descripción no puede superar los 255 caracteres.")
            .AgregarSi(!TiposCuenta.EsValido(tipo), "tipoCuenta", "El tipo de cuenta debe ser CLIENTE o EMPLEADO.");
        if (errores.HayErrores)
            return Error.Validacion(errores);

        var (permisos, errorPermisos) = await validarPermisos(codigosPermiso, codigosPermiso);
        if (errorPermisos is not null)
            return errorPermisos;

        if (await roles.existeCodigo(codigo!))
            return Error.Conflicto("Ya existe un rol con ese código.");

        var ahora = Ahora;
        var rol = new Rol
        {
            Codigo = codigo!,
            Nombre = peticion.Nombre!.Trim(),
            Descripcion = ReglasDatos.LimpiarOpcional(peticion.Descripcion),
            TipoCuenta = tipo!,
            EsSistema = false,
            Activo = true,
        };

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            rol.Id = await roles.insertar(rol, ahora);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe un rol con ese código.");
        }
        await roles.reemplazarPermisos(rol.Id, permisos.Select(p => p.Id).ToList(), actor.UsuarioId, ahora);
        await auditor.registrar(AccionesAuditoria.RolCreado, ResultadosAuditoria.Exito, "rol", rol.Id,
            detalle: new { rol.Codigo, permisos = codigosPermiso });
        await tx.confirmar();

        return await obtenerDto(rol.Id);
    }

    public async Task<Resultado<RolDto>> actualizar(long id, PeticionActualizarRol peticion)
    {
        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Nombre), "nombre", "Ingresá un nombre (hasta 80 caracteres).")
            .AgregarSi(peticion.Descripcion is { Length: > 255 }, "descripcion", "La descripción no puede superar los 255 caracteres.");
        if (errores.HayErrores)
            return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var rol = await roles.obtenerPorId(id, bloquearFila: true);
        if (rol is null)
            return Error.NoEncontrado("No existe el rol.");
        if (rol.Codigo == RolesSistema.Superadministrador)
            return Error.Conflicto("El rol de superadministrador no se puede modificar.");

        var activo = peticion.Activo ?? rol.Activo;
        if (rol.EsSistema && !activo)
            return Error.Conflicto("Los roles del sistema no se pueden desactivar.");
        if (!PuedeGestionar((await roles.obtenerPermisosPorRol([rol.Id])).GetValueOrDefault(rol.Id)))
            return Error.Prohibido("No podés modificar un rol que tiene permisos que vos no tenés.");

        await roles.actualizar(rol.Id, peticion.Nombre!.Trim(), ReglasDatos.LimpiarOpcional(peticion.Descripcion), activo, Ahora);
        await auditor.registrar(AccionesAuditoria.RolActualizado, ResultadosAuditoria.Exito, "rol", rol.Id,
            detalle: new { antes = new { rol.Nombre, rol.Activo }, despues = new { nombre = peticion.Nombre.Trim(), activo } });
        await tx.confirmar();
        return await obtenerDto(rol.Id);
    }

    public async Task<Resultado<RolDto>> cambiarPermisos(long id, PeticionPermisosRol peticion)
    {
        var codigosNuevos = NormalizarPermisos(peticion.Permisos);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var rol = await roles.obtenerPorId(id, bloquearFila: true);
        if (rol is null)
            return Error.NoEncontrado("No existe el rol.");
        if (rol.Codigo == RolesSistema.Superadministrador)
            return Error.Conflicto("El rol de superadministrador siempre tiene todos sus permisos y no se puede modificar.");

        var actuales = (await roles.obtenerPermisosPorRol([rol.Id])).GetValueOrDefault(rol.Id)
            ?? new HashSet<string>(StringComparer.Ordinal);
        var agregados = codigosNuevos.Except(actuales, StringComparer.Ordinal).ToList();
        var quitados = actuales.Except(codigosNuevos, StringComparer.Ordinal).ToList();
        if (agregados.Count == 0 && quitados.Count == 0)
            return await obtenerDto(rol.Id);

        var (permisos, errorPermisos) = await validarPermisos(codigosNuevos, agregados.Concat(quitados).ToList());
        if (errorPermisos is not null)
        {
            if (errorPermisos.Tipo == TipoError.Prohibido)
            {
                await auditor.registrar(AccionesAuditoria.RolPermisosCambiados, ResultadosAuditoria.Denegado, "rol", rol.Id, errorPermisos.Mensaje);
                await tx.confirmar();
            }
            return errorPermisos;
        }

        await roles.reemplazarPermisos(rol.Id, permisos.Select(p => p.Id).ToList(), actor.UsuarioId, Ahora);
        await auditor.registrar(AccionesAuditoria.RolPermisosCambiados, ResultadosAuditoria.Exito, "rol", rol.Id,
            detalle: new { rol.Codigo, agregados, quitados });
        await tx.confirmar();
        return await obtenerDto(rol.Id);
    }

    // =================================================================

    private static List<string> NormalizarPermisos(IReadOnlyList<string>? codigos) =>
        (codigos ?? []).Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Verifica que existan todos los códigos y que el actor tenga los que
    /// se están tocando (agregando o quitando).
    /// </summary>
    private async Task<(IReadOnlyList<Permiso> Permisos, Error? Error)> validarPermisos(
        IReadOnlyCollection<string> codigos, IReadOnlyCollection<string> codigosQueSeTocan)
    {
        var catalogo = await roles.listarPermisos();
        var inexistentes = codigos.Where(c => catalogo.All(p => p.Codigo != c)).ToList();
        if (inexistentes.Count > 0)
            return ([], Error.Validacion(new ErroresValidacion().Agregar("permisos", $"No existen los permisos: {string.Join(", ", inexistentes)}.")));

        var ajenos = codigosQueSeTocan.Where(c => !actor.Tiene(c)).ToList();
        if (ajenos.Count > 0)
            return ([], Error.Prohibido($"Solo podés agregar o quitar permisos que vos tenés. Te faltan: {string.Join(", ", ajenos)}."));

        return (catalogo.Where(p => codigos.Contains(p.Codigo)).ToList(), null);
    }

    private bool PuedeGestionar(IReadOnlySet<string>? permisosDelRol) =>
        permisosDelRol is null || permisosDelRol.All(actor.Tiene);

    private async Task<RolDto> obtenerDto(long id)
    {
        var rol = await roles.obtenerPorId(id) ?? throw new InvalidOperationException($"El rol {id} desapareció.");
        var permisosPorRol = await roles.obtenerPermisosPorRol([id]);
        var usuariosPorRol = await roles.contarUsuariosPorRol();
        return ADto(rol, permisosPorRol, usuariosPorRol);
    }

    private RolDto ADto(Rol r, IReadOnlyDictionary<long, IReadOnlySet<string>> permisosPorRol, IReadOnlyDictionary<long, int> usuariosPorRol)
    {
        var permisos = permisosPorRol.GetValueOrDefault(r.Id);
        var gestionable = PuedeGestionar(permisos);
        return new RolDto(
            r.Id, r.Codigo, r.Nombre, r.Descripcion, r.TipoCuenta, r.EsSistema, r.Activo,
            usuariosPorRol.GetValueOrDefault(r.Id),
            (permisos ?? (IReadOnlySet<string>)new HashSet<string>()).OrderBy(p => p, StringComparer.Ordinal).ToList(),
            EditablePorMi: gestionable && r.Codigo != RolesSistema.Superadministrador && actor.Tiene(Permisos.RolesGestionar),
            AsignablePorMi: gestionable && r.Activo);
    }
}
