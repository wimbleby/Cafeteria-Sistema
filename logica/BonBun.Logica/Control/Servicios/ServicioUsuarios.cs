
namespace BonBun.Control.Servicios;

/// <summary>
/// Administración de cuentas: listado, alta de empleados, asignación de
/// roles, activación/desactivación y restablecimiento de contraseñas.
///
/// Reglas de jerarquía (evitan que alguien se dé más poder del que tiene):
///  * Solo podés asignar o quitar un rol si tenés TODOS sus permisos.
///  * Solo podés gestionar a un usuario si tenés todos los permisos de cada
///    uno de sus roles (un encargado no puede desactivar a un gerente).
///  * Sin "sucursales.todas", solo ves empleados de tus sucursales.
///  * Siempre tiene que quedar al menos un superadministrador activo.
///  * No podés desactivarte ni restablecer tu propia contraseña desde acá.
/// </summary>
public sealed class ServicioUsuarios
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloUsuarios usuarios;
    private readonly modeloPerfiles perfiles;
    private readonly modeloRoles roles;
    private readonly modeloSucursales sucursales;
    private readonly modeloSesiones sesiones;
    private readonly HasherPasswords hasher;
    private readonly GeneradorSecretos secretos;
    private readonly ServicioPoliticas politicas;
    private readonly ServicioPerfiles servicioPerfiles;
    private readonly ServicioPersonal personal;
    private readonly modeloTurnos turnos;
    private readonly modeloListadosUsuarios listados;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioUsuarios(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloUsuarios usuarios,
        modeloPerfiles perfiles,
        modeloRoles roles,
        modeloSucursales sucursales,
        modeloSesiones sesiones,
        HasherPasswords hasher,
        GeneradorSecretos secretos,
        ServicioPoliticas politicas,
        ServicioPerfiles servicioPerfiles,
        ServicioPersonal personal,
        modeloTurnos turnos,
        modeloListadosUsuarios listados,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.usuarios = usuarios;
        this.perfiles = perfiles;
        this.roles = roles;
        this.sucursales = sucursales;
        this.sesiones = sesiones;
        this.hasher = hasher;
        this.secretos = secretos;
        this.politicas = politicas;
        this.servicioPerfiles = servicioPerfiles;
        this.personal = personal;
        this.turnos = turnos;
        this.listados = listados;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private IReadOnlyCollection<long>? SucursalesVisibles =>
        actor.Tiene(Permisos.SucursalesTodas) ? null : actor.SucursalIds;

    // -----------------------------------------------------------------
    public async Task<Resultado<Paginado<UsuarioResumen>>> listar(FiltroUsuarios filtro)
    {
        if (filtro.TipoCuenta is not null && !TiposCuenta.EsValido(filtro.TipoCuenta))
            return Error.Validacion("El tipo de cuenta debe ser CLIENTE o EMPLEADO.");
        if (filtro.Busqueda is { Length: > 100 })
            return Error.Validacion("La búsqueda no puede superar los 100 caracteres.");

        var (pagina, tamano) = Paginacion.Normalizar(filtro.Pagina, filtro.Tamano);
        return await usuarios.listar(ReglasDatos.LimpiarOpcional(filtro.Busqueda), filtro.TipoCuenta, filtro.Activo,
            pagina, tamano, SucursalesVisibles, Ahora);
    }

    private static readonly string[] OrdenesEmpleados = ["NOMBRE", "ANTIGUEDAD", "RECIENTES", "HORAS", "LEGAJO"];
    private static readonly string[] SegmentosClientes = ["TODOS", "PREMIUM", "RECURRENTES", "NUEVOS", "INACTIVOS", "SIN_COMPRAS", "CUMPLEANOS"];
    private static readonly string[] OrdenesClientes = ["COMPRAS", "GASTO", "PUNTOS", "ULTIMA_COMPRA", "RECIENTES", "ANTIGUOS", "NOMBRE"];

    /// <summary>Empleados con su puesto, antigüedad y horas trabajadas en los últimos 30 días (solo de las sucursales visibles).</summary>
    public async Task<Resultado<Paginado<EmpleadoListadoDto>>> listarEmpleados(FiltroEmpleados f)
    {
        var orden = f.Orden?.Trim().ToUpperInvariant();
        if (orden is not null && !OrdenesEmpleados.Contains(orden)) return Error.Validacion("Orden desconocido.");
        if (f.Busqueda is { Length: > 100 }) return Error.Validacion("La búsqueda no puede superar los 100 caracteres.");
        if (f.SucursalId is { } s && SucursalesVisibles is { } visibles && !visibles.Contains(s))
            return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        var (pagina, tamano) = Paginacion.Normalizar(f.Pagina, f.Tamano);
        var ahora = Ahora;
        return await listados.empleados(
            f with { Busqueda = ReglasDatos.LimpiarOpcional(f.Busqueda), Orden = orden, Rol = ReglasDatos.LimpiarOpcional(f.Rol)?.ToUpperInvariant() },
            pagina, tamano, SucursalesVisibles, ahora, DateOnly.FromDateTime(ahora.AddHours(-3)));
    }

    /// <summary>Clientes con sus compras, gasto, puntos y si son premium.</summary>
    public async Task<Resultado<Paginado<ClienteListadoDto>>> listarClientes(FiltroClientes f)
    {
        var orden = f.Orden?.Trim().ToUpperInvariant();
        var segmento = f.Segmento?.Trim().ToUpperInvariant();
        if (orden is not null && !OrdenesClientes.Contains(orden)) return Error.Validacion("Orden desconocido.");
        if (segmento is not null && !SegmentosClientes.Contains(segmento)) return Error.Validacion("Segmento desconocido.");
        if (f.Busqueda is { Length: > 100 }) return Error.Validacion("La búsqueda no puede superar los 100 caracteres.");
        var (pagina, tamano) = Paginacion.Normalizar(f.Pagina, f.Tamano);
        var ahora = Ahora;
        return await listados.clientes(f with { Busqueda = ReglasDatos.LimpiarOpcional(f.Busqueda), Orden = orden, Segmento = segmento },
            pagina, tamano, ahora, DateOnly.FromDateTime(ahora.AddHours(-3)));
    }

    // -----------------------------------------------------------------
    public async Task<Resultado<DetalleUsuario>> obtener(long id)
    {
        var usuario = await usuarios.obtenerPorId(id);
        if (usuario is null || !await esVisible(usuario))
            return Error.NoEncontrado("No existe el usuario.");
        return await construirDetalle(usuario);
    }

    // -----------------------------------------------------------------
    public async Task<Resultado<RespuestaCredencialTemporal>> crearEmpleado(PeticionCrearEmpleado peticion)
    {
        var politica = await politicas.obtener();
        var ahora = Ahora;
        var codigosRoles = (peticion.Roles ?? []).Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim().ToUpperInvariant()).Distinct().ToList();
        var legajo = ReglasDatos.LimpiarOpcional(peticion.Legajo)?.ToUpperInvariant();

        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Nombre), "nombre", "Ingresá el nombre (hasta 80 caracteres).")
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Apellido), "apellido", "Ingresá el apellido (hasta 80 caracteres).")
            .AgregarSi(!ReglasDatos.EmailValido(peticion.Email), "email", "Ingresá un email válido.")
            .AgregarSi(!ReglasDatos.TelefonoValido(peticion.Telefono), "telefono", "El teléfono no es válido.")
            .AgregarSi(peticion.SucursalId is null, "sucursalId", "Elegí la sucursal principal.")
            .AgregarSi(codigosRoles.Count == 0, "roles", "Elegí al menos un rol.")
            .AgregarSi(legajo is { Length: > 20 }, "legajo", "El legajo no puede superar los 20 caracteres.");
        // Datos reales del empleado (opcionales en la API; la app los pide al dar de alta).
        FichaEmpleado? ficha = null;
        if (peticion.Ficha is { } datosFicha)
        {
            var (armada, erroresFicha) = ServicioPersonal.Validar(datosFicha, actor.Tiene(Permisos.PersonalDatosSensibles), null,
                DateOnly.FromDateTime(ahora.AddHours(-3)));
            foreach (var (campo, mensajes) in erroresFicha.ComoDiccionario())
                foreach (var m in mensajes) errores.Agregar(campo, m);
            ficha = armada;
        }
        if (errores.HayErrores)
            return Error.Validacion(errores);

        var sucursal = await sucursales.obtenerPorId(peticion.SucursalId!.Value);
        if (sucursal is null || !sucursal.Activa || !SucursalVisible(sucursal.Id))
            return Error.Validacion(new ErroresValidacion().Agregar("sucursalId", "La sucursal no existe o no tenés acceso a ella."));

        var (rolesValidos, errorRoles) = await validarRolesAsignables(codigosRoles, TiposCuenta.Empleado);
        if (errorRoles is not null)
            return errorRoles;

        var emailNormalizado = ReglasDatos.NormalizarEmail(peticion.Email!);
        if (await usuarios.existeUsuario(emailNormalizado))
            return Error.Conflicto("Ya existe una cuenta con ese email.");
        if (legajo is not null && await perfiles.existeLegajo(legajo))
            return Error.Conflicto("Ya existe un empleado con ese legajo.");
        if (ficha is not null && await personal.verificarDuplicados(ficha, 0) is { HayErrores: true } duplicados)
            return Error.Validacion(duplicados);

        var passwordTemporal = secretos.NuevaPasswordTemporal(politica.LongitudPasswordTemporal);
        var usuario = new Usuario
        {
            Email = peticion.Email!.Trim(),
            EmailNormalizado = emailNormalizado,
            PasswordHash = hasher.Hashear(passwordTemporal),
            Nombre = peticion.Nombre!.Trim(),
            Apellido = peticion.Apellido!.Trim(),
            Telefono = ReglasDatos.LimpiarOpcional(peticion.Telefono),
            TipoCuenta = TiposCuenta.Empleado,
            Activo = true,
            DebeCambiarPassword = true,
            SelloSeguridad = secretos.NuevoSello(),
            CreadoEn = ahora,
            ActualizadoEn = ahora,
            CreadoPorId = actor.UsuarioId,
        };

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            usuario.Id = await usuarios.insertar(usuario);
            var empleadoId = await perfiles.insertarEmpleado(new Empleado
            {
                UsuarioId = usuario.Id,
                Legajo = legajo ?? $"BB-{usuario.Id:D5}",
                FechaIngreso = peticion.FechaIngreso?.ToDateTime(TimeOnly.MinValue),
                EstadoLaboral = EstadosLaborales.Activo,
                CreadoEn = ahora,
                ActualizadoEn = ahora,
            });
            await perfiles.asignarSucursal(empleadoId, sucursal.Id, true, ahora);
            if (ficha is not null) await personal.insertarFicha(ficha, empleadoId);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe una cuenta con ese email, un empleado con ese legajo o con ese DNI o CUIL.");
        }
        await usuarios.reemplazarRoles(usuario.Id, rolesValidos.Select(r => r.Id).ToList(), actor.UsuarioId, ahora);
        await turnos.asignarPuestoSegunRoles(usuario.Id, ahora);
        await auditor.registrar(AccionesAuditoria.UsuarioCreado, ResultadosAuditoria.Exito, "usuario", usuario.Id,
            detalle: new { roles = rolesValidos.Select(r => r.Codigo), sucursal = sucursal.Codigo }, sucursalId: sucursal.Id);
        await tx.confirmar();

        return new RespuestaCredencialTemporal(await construirDetalle(usuario), passwordTemporal);
    }

    // -----------------------------------------------------------------
    public async Task<Resultado<DetalleUsuario>> asignarRoles(long id, PeticionAsignarRoles peticion)
    {
        var codigos = (peticion.Roles ?? []).Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim().ToUpperInvariant()).Distinct().ToList();
        if (codigos.Count == 0)
            return Error.Validacion(new ErroresValidacion().Agregar("roles", "Elegí al menos un rol."));

        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var usuario = await usuarios.obtenerPorId(id, bloquearFila: true);
        if (usuario is null || !await esVisible(usuario))
            return Error.NoEncontrado("No existe el usuario.");

        var (nuevos, errorRoles) = await validarRolesAsignables(codigos, usuario.TipoCuenta);
        if (errorRoles is not null)
            return errorRoles;

        var actuales = await usuarios.obtenerRoles(usuario.Id);
        var quitados = actuales.Where(a => nuevos.All(n => n.Id != a.Id)).ToList();
        var agregados = nuevos.Where(n => actuales.All(a => a.Id != n.Id)).ToList();
        if (quitados.Count == 0 && agregados.Count == 0)
            return await construirDetalle(usuario);

        // Para quitar un rol también hay que poder gestionarlo.
        var permisosPorRol = await roles.obtenerPermisosPorRol(quitados.Select(r => r.Id).ToList());
        var noGestionable = quitados.FirstOrDefault(r => !PuedeGestionarRol(permisosPorRol, r.Id));
        if (noGestionable is not null)
            return await denegar(AccionesAuditoria.UsuarioRolesAsignados, usuario.Id, tx,
                $"No podés quitar el rol \"{noGestionable.Nombre}\" porque tiene permisos que vos no tenés.");

        if (quitados.Any(r => r.Codigo == RolesSistema.Superadministrador) && usuario.Activo
            && await usuarios.contarSuperadminsActivos(bloquear: true) <= 1)
            return Error.Conflicto("Tiene que quedar al menos un superadministrador activo.");

        await usuarios.reemplazarRoles(usuario.Id, nuevos.Select(r => r.Id).ToList(), actor.UsuarioId, ahora);
        if (usuario.TipoCuenta == TiposCuenta.Empleado) await turnos.asignarPuestoSegunRoles(usuario.Id, ahora);
        await auditor.registrar(AccionesAuditoria.UsuarioRolesAsignados, ResultadosAuditoria.Exito, "usuario", usuario.Id,
            detalle: new { agregados = agregados.Select(r => r.Codigo), quitados = quitados.Select(r => r.Codigo) });
        await tx.confirmar();
        return await construirDetalle(usuario);
    }

    // -----------------------------------------------------------------
    public async Task<Resultado<DetalleUsuario>> cambiarEstado(long id, bool activar, PeticionCambioEstado peticion)
    {
        var motivo = ReglasDatos.LimpiarOpcional(peticion.Motivo);
        if (!activar && (motivo is null || motivo.Length < 3))
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo de la desactivación."));
        if (motivo is { Length: > 255 })
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "El motivo no puede superar los 255 caracteres."));
        if (actor.UsuarioId == id)
            return Error.Conflicto("No podés cambiar el estado de tu propia cuenta.");

        var accion = activar ? AccionesAuditoria.UsuarioActivado : AccionesAuditoria.UsuarioDesactivado;
        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var usuario = await usuarios.obtenerPorId(id, bloquearFila: true);
        if (usuario is null || !await esVisible(usuario))
            return Error.NoEncontrado("No existe el usuario.");

        var denegacion = await verificarJerarquia(usuario, accion, tx);
        if (denegacion is not null)
            return denegacion;

        if (usuario.Activo == activar && (!activar || !usuario.EstaBloqueado(ahora)))
            return await construirDetalle(usuario);

        if (!activar)
        {
            var esSuperadmin = (await usuarios.obtenerRoles(usuario.Id)).Any(r => r.Codigo == RolesSistema.Superadministrador);
            if (esSuperadmin && await usuarios.contarSuperadminsActivos(bloquear: true) <= 1)
                return Error.Conflicto("Tiene que quedar al menos un superadministrador activo.");
        }

        usuario.Activo = activar;
        usuario.SelloSeguridad = secretos.NuevoSello();
        await usuarios.actualizarActivo(usuario.Id, activar, usuario.SelloSeguridad, ahora);
        if (activar)
        {
            usuario.IntentosFallidos = 0;
            usuario.BloqueadoHasta = null;
        }
        else
        {
            await sesiones.revocarTodas(usuario.Id, MotivosRevocacion.Desactivada, ahora);
        }
        await auditor.registrar(accion, ResultadosAuditoria.Exito, "usuario", usuario.Id, motivo);
        await tx.confirmar();
        return await construirDetalle(usuario);
    }

    // -----------------------------------------------------------------
    public async Task<Resultado<RespuestaCredencialTemporal>> restablecerPassword(long id)
    {
        if (actor.UsuarioId == id)
            return Error.Conflicto("Para cambiar tu propia contraseña usá \"Cambiar contraseña\".");

        var politica = await politicas.obtener();
        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var usuario = await usuarios.obtenerPorId(id, bloquearFila: true);
        if (usuario is null || !await esVisible(usuario))
            return Error.NoEncontrado("No existe el usuario.");

        var denegacion = await verificarJerarquia(usuario, AccionesAuditoria.UsuarioPasswordRestablecida, tx);
        if (denegacion is not null)
            return denegacion;

        var passwordTemporal = secretos.NuevaPasswordTemporal(politica.LongitudPasswordTemporal);
        usuario.SelloSeguridad = secretos.NuevoSello();
        usuario.DebeCambiarPassword = true;
        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;
        await usuarios.actualizarPassword(usuario.Id, hasher.Hashear(passwordTemporal), true, usuario.SelloSeguridad, ahora);
        await sesiones.revocarTodas(usuario.Id, MotivosRevocacion.Restablecida, ahora);
        await auditor.registrar(AccionesAuditoria.UsuarioPasswordRestablecida, ResultadosAuditoria.Exito, "usuario", usuario.Id);
        await tx.confirmar();

        return new RespuestaCredencialTemporal(await construirDetalle(usuario), passwordTemporal);
    }

    // =================================================================
    // Auxiliares
    // =================================================================

    private bool SucursalVisible(long sucursalId) =>
        SucursalesVisibles is not { } visibles || visibles.Contains(sucursalId);

    /// <summary>Los clientes son globales; los empleados solo si comparten sucursal.</summary>
    private async Task<bool> esVisible(Usuario usuario)
    {
        if (SucursalesVisibles is not { } visibles || usuario.TipoCuenta == TiposCuenta.Cliente)
            return true;
        var suyas = await perfiles.obtenerSucursales(usuario.Id);
        return suyas.Any(s => visibles.Contains(s.Id));
    }

    private bool PuedeGestionarRol(IReadOnlyDictionary<long, IReadOnlySet<string>> permisosPorRol, long rolId) =>
        !permisosPorRol.TryGetValue(rolId, out var permisos) || permisos.All(actor.Tiene);

    private async Task<(IReadOnlyList<Rol> Roles, Error? Error)> validarRolesAsignables(
        IReadOnlyCollection<string> codigos, string tipoCuenta)
    {
        var encontrados = await roles.obtenerPorCodigos(codigos);
        var faltantes = codigos.Where(c => encontrados.All(r => r.Codigo != c)).ToList();
        if (faltantes.Count > 0)
            return ([], Error.Validacion(new ErroresValidacion().Agregar("roles", $"No existen los roles: {string.Join(", ", faltantes)}.")));

        var inactivo = encontrados.FirstOrDefault(r => !r.Activo);
        if (inactivo is not null)
            return ([], Error.Validacion(new ErroresValidacion().Agregar("roles", $"El rol \"{inactivo.Nombre}\" está desactivado.")));

        var otroTipo = encontrados.FirstOrDefault(r => r.TipoCuenta != tipoCuenta);
        if (otroTipo is not null)
            return ([], Error.Validacion(new ErroresValidacion().Agregar("roles",
                $"El rol \"{otroTipo.Nombre}\" no se puede asignar a una cuenta de tipo {tipoCuenta.ToLowerInvariant()}.")));

        var permisosPorRol = await roles.obtenerPermisosPorRol(encontrados.Select(r => r.Id).ToList());
        var noAsignable = encontrados.FirstOrDefault(r => !PuedeGestionarRol(permisosPorRol, r.Id));
        if (noAsignable is not null)
            return ([], Error.Prohibido($"No podés asignar el rol \"{noAsignable.Nombre}\" porque tiene permisos que vos no tenés."));

        return (encontrados, null);
    }

    /// <summary>Devuelve un error si el actor no puede gestionar al usuario objetivo.</summary>
    private async Task<Error?> verificarJerarquia(Usuario objetivo, string accion, Transaccion tx)
    {
        var rolesObjetivo = await usuarios.obtenerRoles(objetivo.Id);
        if (rolesObjetivo.Count == 0)
            return null;
        var permisosPorRol = await roles.obtenerPermisosPorRol(rolesObjetivo.Select(r => r.Id).ToList());
        var superior = rolesObjetivo.FirstOrDefault(r => !PuedeGestionarRol(permisosPorRol, r.Id));
        if (superior is null)
            return null;
        return await denegar(accion, objetivo.Id, tx,
            $"No podés gestionar esta cuenta porque tiene el rol \"{superior.Nombre}\", con permisos que vos no tenés.");
    }

    private async Task<Error> denegar(string accion, long usuarioObjetivoId, Transaccion tx, string mensaje)
    {
        await auditor.registrar(accion, ResultadosAuditoria.Denegado, "usuario", usuarioObjetivoId, mensaje);
        await tx.confirmar();
        return Error.Prohibido(mensaje);
    }

    private async Task<DetalleUsuario> construirDetalle(Usuario usuario)
    {
        var perfil = await servicioPerfiles.construir(usuario);
        var ahora = Ahora;
        return new DetalleUsuario(perfil, usuario.Activo, usuario.EstaBloqueado(ahora),
            usuario.EstaBloqueado(ahora) ? usuario.BloqueadoHasta : null, usuario.CreadoEn);
    }
}
