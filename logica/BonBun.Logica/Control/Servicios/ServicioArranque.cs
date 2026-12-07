
namespace BonBun.Control.Servicios;

public sealed record DatosSuperadminInicial(string? Email, string? Nombre, string? Apellido, string? PasswordTemporal);

public enum ResultadoArranque
{
    YaExistia,
    Creado,
    FaltanDatos,
}

/// <summary>
/// Crea el primer superadministrador si todavía no existe ninguno.
/// Los datos salen de la configuración "Arranque" (secretos de usuario o
/// variables de entorno), nunca del código. Queda obligado a cambiar la
/// contraseña en el primer inicio de sesión.
/// </summary>
public sealed class ServicioArranque
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloUsuarios usuarios;
    private readonly modeloPerfiles perfiles;
    private readonly modeloRoles roles;
    private readonly modeloSucursales sucursales;
    private readonly HasherPasswords hasher;
    private readonly GeneradorSecretos secretos;
    private readonly ServicioPoliticas politicas;
    private readonly Auditor auditor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioArranque(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloUsuarios usuarios,
        modeloPerfiles perfiles,
        modeloRoles roles,
        modeloSucursales sucursales,
        HasherPasswords hasher,
        GeneradorSecretos secretos,
        ServicioPoliticas politicas,
        Auditor auditor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.usuarios = usuarios;
        this.perfiles = perfiles;
        this.roles = roles;
        this.sucursales = sucursales;
        this.hasher = hasher;
        this.secretos = secretos;
        this.politicas = politicas;
        this.auditor = auditor;
        this.reloj = reloj;
    }

    public async Task<(ResultadoArranque Resultado, string Detalle)> asegurarSuperadmin(DatosSuperadminInicial datos)
    {
        if (await usuarios.existeSuperadmin())
            return (ResultadoArranque.YaExistia, "Ya existe al menos un superadministrador.");

        var politica = await politicas.obtener();
        var problemas = new List<string>();
        if (!ReglasDatos.EmailValido(datos.Email)) problemas.Add("Arranque:SuperadminEmail no es un email válido");
        if (!ReglasDatos.NombreValido(datos.Nombre)) problemas.Add("falta Arranque:SuperadminNombre");
        if (!ReglasDatos.NombreValido(datos.Apellido)) problemas.Add("falta Arranque:SuperadminApellido");
        problemas.AddRange(PoliticaPassword.Validar(datos.PasswordTemporal, politica.LongitudMinimaPassword, datos.Email)
            .Select(p => "Arranque:SuperadminPasswordTemporal: " + p));
        if (problemas.Count > 0)
            return (ResultadoArranque.FaltanDatos, string.Join("; ", problemas));

        var rol = (await roles.obtenerPorCodigos([RolesSistema.Superadministrador])).FirstOrDefault()
            ?? throw new InvalidOperationException("Falta el rol SUPERADMIN: ¿se aplicaron las migraciones?");
        var sucursal = (await sucursales.listar(null)).Where(s => s.Activa).OrderBy(s => s.Id).FirstOrDefault()
            ?? throw new InvalidOperationException("No hay ninguna sucursal activa: ¿se aplicaron las migraciones?");

        var ahora = reloj.GetUtcNow().UtcDateTime;
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var usuario = new Usuario
        {
            Email = datos.Email!.Trim(),
            EmailNormalizado = ReglasDatos.NormalizarEmail(datos.Email),
            PasswordHash = hasher.Hashear(datos.PasswordTemporal!),
            Nombre = datos.Nombre!.Trim(),
            Apellido = datos.Apellido!.Trim(),
            TipoCuenta = TiposCuenta.Empleado,
            Activo = true,
            DebeCambiarPassword = true,
            SelloSeguridad = secretos.NuevoSello(),
            CreadoEn = ahora,
            ActualizadoEn = ahora,
        };
        usuario.Id = await usuarios.insertar(usuario);
        var empleadoId = await perfiles.insertarEmpleado(new Empleado
        {
            UsuarioId = usuario.Id,
            Legajo = $"BB-{usuario.Id:D5}",
            EstadoLaboral = EstadosLaborales.Activo,
            CreadoEn = ahora,
            ActualizadoEn = ahora,
        });
        await perfiles.asignarSucursal(empleadoId, sucursal.Id, true, ahora);
        await usuarios.reemplazarRoles(usuario.Id, [rol.Id], null, ahora);
        await auditor.registrar(AccionesAuditoria.SistemaSuperadminCreado, ResultadosAuditoria.Exito, "usuario", usuario.Id,
            "Superadministrador inicial creado desde la configuración de arranque", usuarioId: usuario.Id);
        await tx.confirmar();
        return (ResultadoArranque.Creado, $"Superadministrador inicial creado: {usuario.Email}");
    }
}
