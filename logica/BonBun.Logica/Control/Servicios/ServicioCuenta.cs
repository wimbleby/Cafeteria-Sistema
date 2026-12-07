
namespace BonBun.Control.Servicios;

/// <summary>
/// La cuenta propia: editar datos, favoritos, preferencias y los derechos
/// sobre los datos personales (Ley 25.326): acceso (descargar todo lo que
/// se guarda) y supresión (eliminar la cuenta).
///
/// Eliminar una cuenta de cliente borra sus datos personales y la deja
/// inactiva; la fila se conserva anonimizada para no romper la historia
/// (pedidos, auditoría). El email queda libre para registrarse de nuevo.
/// </summary>
public sealed class ServicioCuenta
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloUsuarios usuarios;
    private readonly modeloPerfiles perfiles;
    private readonly modeloCuentas cuenta;
    private readonly modeloCatalogo catalogo;
    private readonly modeloSucursales sucursales;
    private readonly modeloSesiones sesiones;
    private readonly modeloDirecciones direcciones;
    private readonly modeloPedidos pedidos;
    private readonly ServicioPerfiles servicioPerfiles;
    private readonly HasherPasswords hasher;
    private readonly GeneradorSecretos secretos;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioCuenta(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloUsuarios usuarios,
        modeloPerfiles perfiles,
        modeloCuentas cuenta,
        modeloCatalogo catalogo,
        modeloSucursales sucursales,
        modeloSesiones sesiones,
        modeloDirecciones direcciones,
        modeloPedidos pedidos,
        ServicioPerfiles servicioPerfiles,
        HasherPasswords hasher,
        GeneradorSecretos secretos,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.usuarios = usuarios;
        this.perfiles = perfiles;
        this.cuenta = cuenta;
        this.catalogo = catalogo;
        this.sucursales = sucursales;
        this.sesiones = sesiones;
        this.direcciones = direcciones;
        this.pedidos = pedidos;
        this.servicioPerfiles = servicioPerfiles;
        this.hasher = hasher;
        this.secretos = secretos;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const string TextoConfirmacionEliminar = "ELIMINAR";
    private const string SoloClientes = "Esta opción es para cuentas de cliente.";

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    // =================================================================
    // Perfil
    // =================================================================

    public async Task<Resultado<PerfilUsuario>> actualizarPerfil(PeticionActualizarPerfil peticion)
    {
        var usuario = await usuarioActual();
        if (usuario is null) return Error.NoAutenticado("Tenés que iniciar sesión.");
        var cliente = usuario.TipoCuenta == TiposCuenta.Cliente ? await perfiles.obtenerCliente(usuario.Id) : null;

        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Nombre), "nombre", "Ingresá tu nombre (hasta 80 caracteres).")
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Apellido), "apellido", "Ingresá tu apellido (hasta 80 caracteres).")
            .AgregarSi(!ReglasDatos.TelefonoValido(peticion.Telefono), "telefono", "El teléfono no es válido.");
        if (cliente is not null)
        {
            if (peticion.FechaNacimiento is { } nacimiento)
            {
                var hoy = DateOnly.FromDateTime(Ahora);
                errores.AgregarSi(nacimiento > hoy || nacimiento < hoy.AddYears(-120), "fechaNacimiento", "La fecha de nacimiento no es válida.");
            }
            errores.AgregarSi(!ReglasDatos.ApodoValido(peticion.Apodo), "apodo", ServicioAutenticacion.MensajeApodo);
            if (peticion.SucursalPreferidaId is { } sucursalId
                && await sucursales.obtenerPorId(sucursalId) is not { Activa: true })
                errores.Agregar("sucursalPreferidaId", "Esa sucursal no existe o está cerrada.");
        }
        if (errores.HayErrores) return Error.Validacion(errores);

        var ahora = Ahora;
        var nombre = peticion.Nombre!.Trim();
        var apellido = peticion.Apellido!.Trim();
        var telefono = ReglasDatos.LimpiarOpcional(peticion.Telefono);
        var cambios = new List<string>();
        if (nombre != usuario.Nombre) cambios.Add("nombre");
        if (apellido != usuario.Apellido) cambios.Add("apellido");
        if (telefono != usuario.Telefono) cambios.Add("telefono");

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        if (cambios.Count > 0)
            await cuenta.actualizarIdentidad(usuario.Id, nombre, apellido, telefono, ahora);

        if (cliente is not null)
        {
            var nacimiento = peticion.FechaNacimiento?.ToDateTime(TimeOnly.MinValue);
            var acepta = peticion.AceptaComunicaciones ?? cliente.AceptaComunicaciones;
            // El consentimiento guarda cuándo se dio; si se retira, se borra la fecha.
            DateTime? consentimiento = acepta ? (cliente.AceptaComunicaciones ? cliente.ConsentimientoComunicacionesEn ?? ahora : ahora) : null;
            if (nacimiento != cliente.FechaNacimiento) cambios.Add("fechaNacimiento");
            if (acepta != cliente.AceptaComunicaciones) cambios.Add(acepta ? "aceptaComunicaciones:si" : "aceptaComunicaciones:no");
            if (peticion.SucursalPreferidaId != cliente.SucursalPreferidaId) cambios.Add("sucursalPreferida");
            var apodo = ReglasDatos.LimpiarApodo(peticion.Apodo);
            if (apodo != cliente.Apodo) cambios.Add("apodo");
            await cuenta.actualizarCliente(cliente.Id, apodo, nacimiento, acepta, consentimiento, peticion.SucursalPreferidaId, ahora);
        }

        if (cambios.Count > 0)
            // Solo qué campos cambiaron, no los valores (son datos personales).
            await auditor.registrar(AccionesAuditoria.PerfilActualizado, ResultadosAuditoria.Exito, "usuario", usuario.Id,
                detalle: new { campos = cambios });
        await tx.confirmar();

        var actualizado = await usuarios.obtenerPorId(usuario.Id);
        return await servicioPerfiles.construir(actualizado!);
    }

    // =================================================================
    // Favoritos
    // =================================================================

    public async Task<Resultado<IReadOnlyList<FavoritoDto>>> listarFavoritos()
    {
        var cliente = await clienteActual();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        return Resultado<IReadOnlyList<FavoritoDto>>.Ok(await cuenta.listarFavoritos(cliente.Id));
    }

    public async Task<Resultado> agregarFavorito(long productoId)
    {
        var cliente = await clienteActual();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        if (await catalogo.obtenerProducto(productoId) is not { Activo: true })
            return Error.NoEncontrado("El producto no está en la carta.");
        await cuenta.agregarFavorito(cliente.Id, productoId, Ahora);
        return Resultado.Ok();
    }

    public async Task<Resultado> quitarFavorito(long productoId)
    {
        var cliente = await clienteActual();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        await cuenta.quitarFavorito(cliente.Id, productoId);
        return Resultado.Ok();
    }

    // =================================================================
    // Preferencias ("siempre con leche de avena")
    // =================================================================

    public async Task<Resultado<PreferenciasDto>> obtenerPreferencias()
    {
        var cliente = await clienteActual();
        if (cliente is null) return Error.Prohibido(SoloClientes);
        return new PreferenciasDto(cliente.NotasPreferencias, await armarPreferencias(cliente.Id));
    }

    public async Task<Resultado<PreferenciasDto>> guardarPreferencias(PeticionPreferencias peticion)
    {
        var cliente = await clienteActual();
        if (cliente is null) return Error.Prohibido(SoloClientes);

        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasCatalogo.OpcionalValido(peticion.Notas, 300), "notas", "Las notas no pueden superar los 300 caracteres.");
        var grupos = (await catalogo.listarGrupos()).ToDictionary(g => g.Id);
        var complementos = (await catalogo.listarComplementos()).ToDictionary(c => c.Id);
        var elegidas = new Dictionary<long, long>();
        foreach (var e in peticion.Elecciones ?? [])
        {
            if (!grupos.TryGetValue(e.GrupoId, out var grupo) || !grupo.Activo || grupo.Maximo != 1)
            {
                errores.Agregar("elecciones", "Alguno de los grupos no admite una preferencia.");
                continue;
            }
            if (e.ComplementoId is not { } complementoId) continue;
            if (!complementos.TryGetValue(complementoId, out var c) || c.GrupoId != grupo.Id || !c.Activo)
                errores.Agregar("elecciones", $"La opción elegida para \"{grupo.Nombre}\" no es válida.");
            else
                elegidas[grupo.Id] = complementoId;
        }
        if (errores.HayErrores) return Error.Validacion(errores);

        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await cuenta.actualizarNotas(cliente.Id, ReglasDatos.LimpiarOpcional(peticion.Notas), ahora);
        await cuenta.reemplazarPreferencias(cliente.Id, elegidas, ahora);
        await tx.confirmar();
        return new PreferenciasDto(ReglasDatos.LimpiarOpcional(peticion.Notas), await armarPreferencias(cliente.Id));
    }

    private async Task<IReadOnlyList<PreferenciaGrupoDto>> armarPreferencias(long clienteId)
    {
        var elegidas = await cuenta.listarPreferencias(clienteId);
        var complementos = await catalogo.listarComplementos();
        return (await catalogo.listarGrupos())
            .Where(g => g.Activo && g.Maximo == 1)
            .OrderBy(g => g.Orden).ThenBy(g => g.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(g =>
            {
                var opciones = complementos.Where(c => c.GrupoId == g.Id && c.Activo).OrderBy(c => c.Orden)
                    .Select(c => new OpcionSimpleDto(c.Id, c.Nombre)).ToList();
                long? elegida = elegidas.TryGetValue(g.Id, out var id) && opciones.Any(o => o.Id == id) ? id : null;
                return new PreferenciaGrupoDto(g.Id, g.Nombre, elegida, opciones);
            })
            .Where(p => p.Opciones.Count > 0)
            .ToList();
    }

    // =================================================================
    // Derechos sobre los datos personales
    // =================================================================

    public async Task<Resultado<DatosPersonalesDto>> exportarDatos()
    {
        var usuario = await usuarioActual();
        if (usuario is null) return Error.NoAutenticado("Tenés que iniciar sesión.");
        var ahora = Ahora;
        var cliente = usuario.TipoCuenta == TiposCuenta.Cliente ? await perfiles.obtenerCliente(usuario.Id) : null;

        string? sucursalPreferida = null;
        if (cliente?.SucursalPreferidaId is { } sid)
            sucursalPreferida = (await sucursales.obtenerPorId(sid))?.Nombre;

        var datos = new DatosPersonalesDto(
            ahora,
            await servicioPerfiles.construir(usuario),
            usuario.CreadoEn,
            sucursalPreferida,
            cliente?.NotasPreferencias,
            cliente?.ConsentimientoComunicacionesEn,
            cliente?.TerminosAceptadosEn,
            cliente is null ? [] : await cuenta.listarFavoritos(cliente.Id),
            cliente is null ? [] : await armarPreferencias(cliente.Id),
            await cuenta.listarSesiones(usuario.Id, ahora),
            await cuenta.listarActividad(usuario.Id, 500),
            cliente is null ? [] : (await direcciones.listar(cliente.Id)).Where(d => d.Activa).Select(ServicioDirecciones.ADto).ToList(),
            cliente is null ? [] : (await pedidos.listar(new FiltroPedidos(null, null, null, null, 1, 100), 1, 100, null, usuario.Id)).Elementos);

        await auditor.registrar(AccionesAuditoria.DatosExportados, ResultadosAuditoria.Exito, "usuario", usuario.Id);
        return datos;
    }

    public async Task<Resultado> eliminarCuenta(PeticionEliminarCuenta peticion)
    {
        var usuario = await usuarioActual();
        if (usuario is null) return Error.NoAutenticado("Tenés que iniciar sesión.");
        if (usuario.TipoCuenta != TiposCuenta.Cliente)
            return Error.Prohibido("Las cuentas del equipo las da de baja un administrador.");
        var cliente = await perfiles.obtenerCliente(usuario.Id);
        if (cliente is null) return Error.Prohibido(SoloClientes);

        if (!string.Equals(peticion.Confirmacion?.Trim(), TextoConfirmacionEliminar, StringComparison.OrdinalIgnoreCase))
            return Error.Validacion(new ErroresValidacion().Agregar("confirmacion", $"Escribí {TextoConfirmacionEliminar} para confirmar."));
        if (string.IsNullOrEmpty(peticion.Password) || hasher.Verificar(usuario.PasswordHash, peticion.Password) == ResultadoVerificacionPassword.Fallida)
        {
            await auditor.registrar(AccionesAuditoria.CuentaEliminada, ResultadosAuditoria.Fallo, "usuario", usuario.Id, "Contraseña incorrecta");
            return Error.Validacion(new ErroresValidacion().Agregar("password", "La contraseña no es correcta."));
        }

        var ahora = Ahora;
        var sello = secretos.NuevoSello();
        // La contraseña queda reemplazada por una aleatoria que nadie conoce.
        var hashInutil = hasher.Hashear(secretos.NuevoTokenRefresco());
        var emailAnonimo = $"eliminado-{usuario.Id}-{sello[..8]}@bonbun.invalid";

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await cuenta.anonimizarCliente(usuario.Id, cliente.Id, emailAnonimo, hashInutil, sello, ahora);
        await direcciones.desactivarTodas(cliente.Id, ahora);
        await pedidos.anonimizarPedidosDelCliente(usuario.Id);
        await sesiones.revocarTodas(usuario.Id, MotivosRevocacion.CuentaEliminada, ahora);
        await auditor.registrar(AccionesAuditoria.CuentaEliminada, ResultadosAuditoria.Exito, "usuario", usuario.Id);
        await tx.confirmar();
        return Resultado.Ok();
    }

    // =================================================================

    private async Task<Usuario?> usuarioActual() =>
        actor.UsuarioId is { } id ? await usuarios.obtenerPorId(id) : null;

    private async Task<Cliente?> clienteActual() =>
        actor.UsuarioId is { } id ? await perfiles.obtenerCliente(id) : null;
}
