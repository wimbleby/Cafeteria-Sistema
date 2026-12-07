
namespace BonBun.Control.Servicios;

/// <summary>
/// Inicio y cierre de sesión, renovación de sesiones, cambio de contraseña
/// y registro de clientes.
/// </summary>
public sealed class ServicioAutenticacion
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloUsuarios usuarios;
    private readonly modeloPerfiles perfiles;
    private readonly modeloRoles roles;
    private readonly modeloSesiones sesiones;
    private readonly HasherPasswords hasher;
    private readonly GeneradorTokens tokens;
    private readonly GeneradorSecretos secretos;
    private readonly ServicioPoliticas politicas;
    private readonly ServicioPerfiles servicioPerfiles;
    private readonly ServicioInvitaciones invitaciones;
    private readonly Auditor auditor;
    private readonly ContextoUsuario contexto;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioAutenticacion(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloUsuarios usuarios,
        modeloPerfiles perfiles,
        modeloRoles roles,
        modeloSesiones sesiones,
        HasherPasswords hasher,
        GeneradorTokens tokens,
        GeneradorSecretos secretos,
        ServicioPoliticas politicas,
        ServicioPerfiles servicioPerfiles,
        ServicioInvitaciones invitaciones,
        Auditor auditor,
        ContextoUsuario contexto,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.usuarios = usuarios;
        this.perfiles = perfiles;
        this.roles = roles;
        this.sesiones = sesiones;
        this.hasher = hasher;
        this.tokens = tokens;
        this.secretos = secretos;
        this.politicas = politicas;
        this.servicioPerfiles = servicioPerfiles;
        this.invitaciones = invitaciones;
        this.auditor = auditor;
        this.contexto = contexto;
        this.reloj = reloj;
    }

    /// <summary>
    /// Mensaje único para cualquier falla de login: no revela si el email
    /// existe, si la cuenta está desactivada o si está bloqueada.
    /// </summary>
    public const string MensajeCredencialesInvalidas =
        "Email o contraseña incorrectos, o la cuenta no está disponible en este momento.";

    public const string MensajeSesionInvalida = "La sesión expiró o no es válida. Iniciá sesión nuevamente.";

    private static string? _hashFicticio;

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    // -----------------------------------------------------------------
    // Inicio de sesión
    // -----------------------------------------------------------------
    public async Task<Resultado<RespuestaSesion>> iniciarSesion(PeticionLogin peticion)
    {
        if (string.IsNullOrWhiteSpace(peticion.Email) || string.IsNullOrEmpty(peticion.Password))
            return Error.Validacion(new ErroresValidacion()
                .AgregarSi(string.IsNullOrWhiteSpace(peticion.Email), "email", "Ingresá tu email.")
                .AgregarSi(string.IsNullOrEmpty(peticion.Password), "password", "Ingresá tu contraseña."));

        if (peticion.Password.Length > PoliticaPassword.LongitudMaxima || peticion.Email.Length > 254)
            return Error.NoAutenticado(MensajeCredencialesInvalidas);

        var politica = await politicas.obtener();
        var ahora = Ahora;
        var emailNormalizado = ReglasDatos.NormalizarEmail(peticion.Email);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var usuario = await usuarios.obtenerPorEmail(emailNormalizado, bloquearFila: true);

        if (usuario is null)
        {
            // Se verifica igual contra un hash ficticio para que el tiempo de
            // respuesta no delate si el email existe.
            hasher.Verificar(HashFicticio(), peticion.Password);
            await auditor.registrar(AccionesAuditoria.Login, ResultadosAuditoria.Fallo, "usuario", motivo: "Cuenta inexistente");
            await tx.confirmar();
            return Error.NoAutenticado(MensajeCredencialesInvalidas);
        }

        if (!usuario.Activo || usuario.EstaBloqueado(ahora))
        {
            hasher.Verificar(HashFicticio(), peticion.Password);
            var motivo = !usuario.Activo ? "Cuenta desactivada" : "Cuenta bloqueada temporalmente";
            await auditor.registrar(AccionesAuditoria.Login, ResultadosAuditoria.Fallo, "usuario", usuario.Id, motivo, usuarioId: usuario.Id);
            await tx.confirmar();
            return Error.NoAutenticado(MensajeCredencialesInvalidas);
        }

        var verificacion = hasher.Verificar(usuario.PasswordHash, peticion.Password);
        if (verificacion == ResultadoVerificacionPassword.Fallida)
        {
            var estado = PoliticaBloqueo.RegistrarFallo(usuario.IntentosFallidos, politica.MaxIntentosLogin, politica.MinutosBloqueo, ahora);
            await usuarios.actualizarBloqueo(usuario.Id, estado.IntentosFallidos, estado.BloqueadoHasta, ahora);
            var motivo = estado.QuedoBloqueada
                ? $"Contraseña incorrecta; cuenta bloqueada {politica.MinutosBloqueo} minutos"
                : "Contraseña incorrecta";
            await auditor.registrar(AccionesAuditoria.Login, ResultadosAuditoria.Fallo, "usuario", usuario.Id, motivo, usuarioId: usuario.Id);
            await tx.confirmar();
            return Error.NoAutenticado(MensajeCredencialesInvalidas);
        }

        if (verificacion == ResultadoVerificacionPassword.ExitosaRequiereRehash)
            await usuarios.actualizarHash(usuario.Id, hasher.Hashear(peticion.Password), ahora);

        await usuarios.registrarLoginExitoso(usuario.Id, ahora);
        usuario.UltimoAccesoEn = ahora;
        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;

        var respuesta = await crearSesion(usuario, politica, peticion.Dispositivo, ahora);
        await auditor.registrar(AccionesAuditoria.Login, ResultadosAuditoria.Exito, "usuario", usuario.Id, usuarioId: usuario.Id);
        await tx.confirmar();
        return respuesta;
    }

    // -----------------------------------------------------------------
    // Renovación de sesión con rotación del token de refresco
    // -----------------------------------------------------------------
    public async Task<Resultado<RespuestaSesion>> refrescar(PeticionRefresco peticion)
    {
        if (string.IsNullOrWhiteSpace(peticion.TokenRefresco) || peticion.TokenRefresco.Length > 200)
            return Error.NoAutenticado(MensajeSesionInvalida);

        var ahora = Ahora;
        var hash = secretos.HashToken(peticion.TokenRefresco.Trim());

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var sesion = await sesiones.obtenerPorHash(hash, bloquearFila: true);
        if (sesion is null)
            return Error.NoAutenticado(MensajeSesionInvalida);

        if (sesion.RevocadaEn is not null)
        {
            if (sesion.MotivoRevocacion == MotivosRevocacion.Rotada)
            {
                // Alguien usó un token que ya había sido reemplazado: posible robo.
                // Se cierran todas las sesiones del usuario por precaución.
                var cerradas = await sesiones.revocarTodas(sesion.UsuarioId, MotivosRevocacion.Reutilizacion, ahora);
                await auditor.registrar(AccionesAuditoria.RefrescoReutilizado, ResultadosAuditoria.Denegado, "sesion", sesion.Id,
                    "Token de refresco reutilizado; se cerraron todas las sesiones", new { sesionesCerradas = cerradas }, usuarioId: sesion.UsuarioId);
                await tx.confirmar();
            }
            return Error.NoAutenticado(MensajeSesionInvalida);
        }

        if (sesion.ExpiraEn <= ahora)
            return Error.NoAutenticado(MensajeSesionInvalida);

        var usuario = await usuarios.obtenerPorId(sesion.UsuarioId);
        if (usuario is null || !usuario.Activo)
        {
            await sesiones.revocar(sesion.Id, MotivosRevocacion.CuentaInactiva, ahora);
            await tx.confirmar();
            return Error.NoAutenticado(MensajeSesionInvalida);
        }

        var politica = await politicas.obtener();
        var (respuesta, nuevaSesionId) = await crearSesionConId(usuario, politica, peticion.Dispositivo ?? sesion.Dispositivo, ahora);
        await sesiones.revocar(sesion.Id, MotivosRevocacion.Rotada, ahora, nuevaSesionId);
        await tx.confirmar();
        return respuesta;
    }

    // -----------------------------------------------------------------
    // Cierre de sesión (idempotente: cerrar dos veces no es un error)
    // -----------------------------------------------------------------
    public async Task<Resultado> cerrarSesion(PeticionLogout peticion)
    {
        if (string.IsNullOrWhiteSpace(peticion.TokenRefresco) || peticion.TokenRefresco.Length > 200)
            return Resultado.Ok();

        var ahora = Ahora;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var sesion = await sesiones.obtenerPorHash(secretos.HashToken(peticion.TokenRefresco.Trim()), bloquearFila: true);
        if (sesion is not null && sesion.RevocadaEn is null)
        {
            // Solo el dueño de la sesión puede cerrarla con este endpoint.
            if (contexto.UsuarioId is { } actual && actual != sesion.UsuarioId)
                return Resultado.Ok();
            await sesiones.revocar(sesion.Id, MotivosRevocacion.Cierre, ahora);
            await auditor.registrar(AccionesAuditoria.Logout, ResultadosAuditoria.Exito, "sesion", sesion.Id, usuarioId: sesion.UsuarioId);
        }
        await tx.confirmar();
        return Resultado.Ok();
    }

    // -----------------------------------------------------------------
    // Cambio de contraseña del propio usuario
    // -----------------------------------------------------------------
    public async Task<Resultado<RespuestaSesion>> cambiarPassword(long usuarioId, PeticionCambioPassword peticion)
    {
        var politica = await politicas.obtener();
        var ahora = Ahora;

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var usuario = await usuarios.obtenerPorId(usuarioId, bloquearFila: true);
        if (usuario is null || !usuario.Activo)
            return Error.NoAutenticado(MensajeSesionInvalida);

        var errores = new ErroresValidacion();
        if (string.IsNullOrEmpty(peticion.PasswordActual))
            errores.Agregar("passwordActual", "Ingresá tu contraseña actual.");
        foreach (var e in PoliticaPassword.Validar(peticion.PasswordNueva, politica.LongitudMinimaPassword, usuario.Email))
            errores.Agregar("passwordNueva", e);
        if (!string.IsNullOrEmpty(peticion.PasswordActual) && peticion.PasswordActual == peticion.PasswordNueva)
            errores.Agregar("passwordNueva", "La nueva contraseña tiene que ser distinta de la actual.");
        if (errores.HayErrores)
            return Error.Validacion(errores);

        if (peticion.PasswordActual!.Length > PoliticaPassword.LongitudMaxima
            || hasher.Verificar(usuario.PasswordHash, peticion.PasswordActual) == ResultadoVerificacionPassword.Fallida)
        {
            await auditor.registrar(AccionesAuditoria.CambioPassword, ResultadosAuditoria.Fallo, "usuario", usuario.Id, "Contraseña actual incorrecta");
            await tx.confirmar();
            return Error.Validacion(new ErroresValidacion().Agregar("passwordActual", "La contraseña actual no es correcta."));
        }

        // Un sello nuevo invalida todos los tokens de acceso emitidos antes del cambio.
        usuario.SelloSeguridad = secretos.NuevoSello();
        usuario.DebeCambiarPassword = false;
        await usuarios.actualizarPassword(usuario.Id, hasher.Hashear(peticion.PasswordNueva!), false, usuario.SelloSeguridad, ahora);
        await sesiones.revocarTodas(usuario.Id, MotivosRevocacion.CambioPassword, ahora);

        var respuesta = await crearSesion(usuario, politica, peticion.Dispositivo, ahora);
        await auditor.registrar(AccionesAuditoria.CambioPassword, ResultadosAuditoria.Exito, "usuario", usuario.Id);
        await tx.confirmar();
        return respuesta;
    }

    // -----------------------------------------------------------------
    // Registro de clientes (autoservicio)
    // -----------------------------------------------------------------
    public const string MensajeApodo = "El apodo puede tener hasta 30 letras o números (también espacios, punto, guion o apóstrofo).";

    public async Task<Resultado<RespuestaSesion>> registrarCliente(PeticionRegistroCliente peticion)
    {
        var politica = await politicas.obtener();
        var ahora = Ahora;

        var errores = new ErroresValidacion()
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Nombre), "nombre", "Ingresá tu nombre (hasta 80 caracteres).")
            .AgregarSi(!ReglasDatos.NombreValido(peticion.Apellido), "apellido", "Ingresá tu apellido (hasta 80 caracteres).")
            .AgregarSi(!ReglasDatos.EmailValido(peticion.Email), "email", "Ingresá un email válido.")
            .AgregarSi(!ReglasDatos.TelefonoValido(peticion.Telefono), "telefono", "El teléfono no es válido.")
            .AgregarSi(!ReglasDatos.ApodoValido(peticion.Apodo), "apodo", MensajeApodo)
            .AgregarSi(!peticion.AceptaTerminos, "aceptaTerminos", "Para crear la cuenta tenés que aceptar los términos y la política de privacidad.");
        foreach (var e in PoliticaPassword.Validar(peticion.Password, politica.LongitudMinimaPassword, peticion.Email))
            errores.Agregar("password", e);
        if (peticion.FechaNacimiento is { } nacimiento)
        {
            var hoy = DateOnly.FromDateTime(ahora);
            errores.AgregarSi(nacimiento > hoy || nacimiento < hoy.AddYears(-120), "fechaNacimiento", "La fecha de nacimiento no es válida.");
        }
        if (errores.HayErrores)
            return Error.Validacion(errores);

        var emailNormalizado = ReglasDatos.NormalizarEmail(peticion.Email!);
        if (await usuarios.existeUsuario(emailNormalizado))
            return Error.Conflicto("Ya existe una cuenta con ese email. Si es tuya, iniciá sesión.");

        // "Trae a un amigo": el código de quien lo invitó (opcional).
        long? invitador = null;
        if (!string.IsNullOrWhiteSpace(peticion.CodigoInvitacion))
        {
            var r = await invitaciones.validarCodigo(peticion.CodigoInvitacion, null);
            if (!r.Exito) return r.Error!;
            invitador = r.Valor;
        }

        var rolesCliente = await roles.obtenerPorCodigos([RolesSistema.Cliente]);
        var rolCliente = rolesCliente.FirstOrDefault()
            ?? throw new InvalidOperationException("Falta el rol CLIENTE: ¿se aplicaron las migraciones?");

        var usuario = new Usuario
        {
            Email = peticion.Email!.Trim(),
            EmailNormalizado = emailNormalizado,
            PasswordHash = hasher.Hashear(peticion.Password!),
            Nombre = peticion.Nombre!.Trim(),
            Apellido = peticion.Apellido!.Trim(),
            Telefono = ReglasDatos.LimpiarOpcional(peticion.Telefono),
            TipoCuenta = TiposCuenta.Cliente,
            Activo = true,
            DebeCambiarPassword = false,
            SelloSeguridad = secretos.NuevoSello(),
            PasswordCambiadaEn = ahora,
            UltimoAccesoEn = ahora,
            CreadoEn = ahora,
            ActualizadoEn = ahora,
        };

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        try
        {
            usuario.Id = await usuarios.insertar(usuario);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya existe una cuenta con ese email. Si es tuya, iniciá sesión.");
        }

        await perfiles.insertarCliente(new Cliente
        {
            UsuarioId = usuario.Id,
            Apodo = ReglasDatos.LimpiarApodo(peticion.Apodo),
            FechaNacimiento = peticion.FechaNacimiento?.ToDateTime(TimeOnly.MinValue),
            AceptaComunicaciones = peticion.AceptaComunicaciones,
            ConsentimientoComunicacionesEn = peticion.AceptaComunicaciones ? ahora : null,
            TerminosAceptadosEn = ahora,
            CreadoEn = ahora,
            ActualizadoEn = ahora,
        });
        await usuarios.reemplazarRoles(usuario.Id, [rolCliente.Id], null, ahora);
        if (invitador is { } quienInvita) await invitaciones.registrar(usuario.Id, quienInvita, peticion.CodigoInvitacion);

        var respuesta = await crearSesion(usuario, politica, peticion.Dispositivo, ahora);
        await auditor.registrar(AccionesAuditoria.RegistroCliente, ResultadosAuditoria.Exito, "usuario", usuario.Id,
            detalle: new { aceptaComunicaciones = peticion.AceptaComunicaciones }, usuarioId: usuario.Id);
        await tx.confirmar();
        return respuesta;
    }

    // -----------------------------------------------------------------
    // Perfil propio
    // -----------------------------------------------------------------
    public async Task<Resultado<PerfilUsuario>> obtenerMiPerfil(long usuarioId)
    {
        var usuario = await usuarios.obtenerPorId(usuarioId);
        if (usuario is null || !usuario.Activo)
            return Error.NoAutenticado(MensajeSesionInvalida);
        return await servicioPerfiles.construir(usuario);
    }

    // -----------------------------------------------------------------
    // Auxiliares
    // -----------------------------------------------------------------
    private async Task<RespuestaSesion> crearSesion(Usuario usuario, PoliticaSeguridad politica, string? dispositivo, DateTime ahora) =>
        (await crearSesionConId(usuario, politica, dispositivo, ahora)).Respuesta;

    private async Task<(RespuestaSesion Respuesta, long SesionId)> crearSesionConId(
        Usuario usuario, PoliticaSeguridad politica, string? dispositivo, DateTime ahora)
    {
        var tokenRefresco = secretos.NuevoTokenRefresco();
        var sesion = new Sesion
        {
            UsuarioId = usuario.Id,
            TokenHash = secretos.HashToken(tokenRefresco),
            CreadaEn = ahora,
            ExpiraEn = ahora.AddDays(politica.DiasTokenRefresco),
            UltimoUsoEn = ahora,
            Ip = contexto.Ip,
            Dispositivo = string.IsNullOrWhiteSpace(dispositivo) ? null : dispositivo.Trim()[..Math.Min(dispositivo.Trim().Length, 200)],
        };
        sesion.Id = await sesiones.insertar(sesion);

        var acceso = tokens.GenerarTokenAcceso(usuario, politica.MinutosTokenAcceso);
        var perfil = await servicioPerfiles.construir(usuario);
        return (new RespuestaSesion(acceso.Token, acceso.ExpiraEn, tokenRefresco, sesion.ExpiraEn, perfil), sesion.Id);
    }

    private string HashFicticio() => _hashFicticio ??= hasher.Hashear("bonbun-hash-ficticio-para-igualar-tiempos");
}

public static class MotivosRevocacion
{
    public const string Rotada = "ROTADA";
    public const string Cierre = "CIERRE";
    public const string CambioPassword = "CAMBIO_PASSWORD";
    public const string Reutilizacion = "REUTILIZACION";
    public const string CuentaInactiva = "CUENTA_INACTIVA";
    public const string Desactivada = "DESACTIVADA";
    public const string Restablecida = "PASSWORD_RESTABLECIDA";
    public const string CuentaEliminada = "CUENTA_ELIMINADA";
}
