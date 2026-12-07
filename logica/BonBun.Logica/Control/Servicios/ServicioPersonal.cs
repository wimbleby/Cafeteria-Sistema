using System.Security.Cryptography;

namespace BonBun.Control.Servicios;

/// <summary>
/// Ficha del empleado: datos personales reales, datos de salud y documentos
/// (DNI, ficha médica, currículum).
///
/// Quién ve qué:
///  * La ficha la ven quienes gestionan empleados o los dan de alta, y solo de
///    empleados de sus sucursales (salvo "sucursales.todas") y de cuentas que
///    podrían gestionar (no la de alguien con más permisos).
///  * Los datos de salud y la ficha médica, además, exigen "personal.datos_sensibles".
///    Cada vez que se muestran o se descarga un archivo queda en la auditoría.
/// </summary>
public sealed class ServicioPersonal
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloPersonal repo;
    private readonly modeloPerfiles perfiles;
    private readonly modeloUsuarios usuarios;
    private readonly modeloRoles roles;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioPersonal(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloPersonal repo,
        modeloPerfiles perfiles,
        modeloUsuarios usuarios,
        modeloRoles roles,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repo = repo;
        this.perfiles = perfiles;
        this.usuarios = usuarios;
        this.roles = roles;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;
    private DateOnly Hoy => DateOnly.FromDateTime(Ahora.AddHours(-3));

    private bool VeSalud => actor.Tiene(Permisos.PersonalDatosSensibles);
    private bool PuedeEditar => actor.Tiene(Permisos.EmpleadosGestionar) || actor.Tiene(Permisos.UsuariosCrear);

    // =================================================================
    // Validación (la usa también el alta de empleados)
    // =================================================================

    /// <summary>
    /// Valida y arma la ficha a partir de la petición. Los campos de salud se toman
    /// solo si <paramref name="conSalud"/>; si no, se copian de <paramref name="anterior"/>.
    /// </summary>
    public static (FichaEmpleado Ficha, ErroresValidacion Errores) Validar(
        PeticionFichaEmpleado p, bool conSalud, FichaEmpleado? anterior, DateOnly hoy)
    {
        var errores = new ErroresValidacion();
        var dni = ReglasPersonal.NormalizarDni(p.Dni);
        errores.AgregarSi(string.IsNullOrWhiteSpace(p.Dni), "dni", "Ingresá el DNI.")
            .AgregarSi(!string.IsNullOrWhiteSpace(p.Dni) && dni is null, "dni", "El DNI tiene que tener 7 u 8 números.");

        string? cuil = null;
        if (!string.IsNullOrWhiteSpace(p.Cuil))
        {
            cuil = ReglasPersonal.NormalizarCuil(p.Cuil);
            if (cuil is null) errores.Agregar("cuil", "El CUIL no es válido (revisá los 11 números y el último dígito).");
            else if (dni is not null && !ReglasPersonal.CuilCoincideConDni(cuil, dni))
                errores.Agregar("cuil", "El CUIL no corresponde a ese DNI.");
        }

        if (p.FechaNacimiento is not { } nacimiento) errores.Agregar("fechaNacimiento", "Ingresá la fecha de nacimiento.");
        else
        {
            var edad = ReglasPersonal.Edad(nacimiento, hoy);
            errores.AgregarSi(edad < ReglasPersonal.EdadMinima, "fechaNacimiento", $"Tiene que tener al menos {ReglasPersonal.EdadMinima} años.")
                .AgregarSi(edad > ReglasPersonal.EdadMaxima, "fechaNacimiento", "Revisá la fecha de nacimiento.");
        }

        var emergenciaNombre = ReglasDatos.LimpiarOpcional(p.EmergenciaNombre);
        var emergenciaTelefono = ReglasDatos.LimpiarOpcional(p.EmergenciaTelefono);
        errores.AgregarSi(Largo(p.Nacionalidad, 60), "nacionalidad", "Hasta 60 caracteres.")
            .AgregarSi(Largo(p.Domicilio, 160), "domicilio", "Hasta 160 caracteres.")
            .AgregarSi(Largo(p.Localidad, 80), "localidad", "Hasta 80 caracteres.")
            .AgregarSi(Largo(p.EmergenciaNombre, 100), "emergenciaNombre", "Hasta 100 caracteres.")
            .AgregarSi(Largo(p.EmergenciaVinculo, 40), "emergenciaVinculo", "Hasta 40 caracteres.")
            .AgregarSi(emergenciaTelefono is not null && !ReglasDatos.TelefonoValido(emergenciaTelefono), "emergenciaTelefono", "El teléfono no es válido.")
            .AgregarSi(emergenciaNombre is not null && emergenciaTelefono is null, "emergenciaTelefono", "Falta el teléfono del contacto de emergencia.")
            .AgregarSi(emergenciaNombre is null && emergenciaTelefono is not null, "emergenciaNombre", "Falta el nombre del contacto de emergencia.");

        var ficha = new FichaEmpleado
        {
            EmpleadoId = anterior?.EmpleadoId ?? 0,
            Dni = dni,
            Cuil = cuil,
            FechaNacimiento = p.FechaNacimiento?.ToDateTime(TimeOnly.MinValue),
            Nacionalidad = ReglasDatos.LimpiarOpcional(p.Nacionalidad),
            Domicilio = ReglasDatos.LimpiarOpcional(p.Domicilio),
            Localidad = ReglasDatos.LimpiarOpcional(p.Localidad),
            EmergenciaNombre = emergenciaNombre,
            EmergenciaVinculo = ReglasDatos.LimpiarOpcional(p.EmergenciaVinculo),
            EmergenciaTelefono = emergenciaTelefono,
        };

        if (conSalud)
        {
            string? grupo = null;
            if (!string.IsNullOrWhiteSpace(p.GrupoSanguineo))
            {
                grupo = ReglasPersonal.NormalizarGrupoSanguineo(p.GrupoSanguineo);
                errores.AgregarSi(grupo is null, "grupoSanguineo", "Elegí un grupo y factor (por ejemplo 0+ o A-).");
            }
            errores.AgregarSi(Largo(p.ObraSocial, 80), "obraSocial", "Hasta 80 caracteres.")
                .AgregarSi(Largo(p.ObraSocialNumero, 40), "obraSocialNumero", "Hasta 40 caracteres.")
                .AgregarSi(Largo(p.SaludObservaciones, 500), "saludObservaciones", "Hasta 500 caracteres.")
                .AgregarSi(p.AptoMedicoVence is { } vence && vence < hoy.AddYears(-5), "aptoMedicoVence", "Revisá la fecha de vencimiento del apto.");
            ficha.GrupoSanguineo = grupo;
            ficha.ObraSocial = ReglasDatos.LimpiarOpcional(p.ObraSocial);
            ficha.ObraSocialNumero = ReglasDatos.LimpiarOpcional(p.ObraSocialNumero);
            ficha.SaludObservaciones = ReglasDatos.LimpiarOpcional(p.SaludObservaciones);
            ficha.AptoMedicoVence = p.AptoMedicoVence?.ToDateTime(TimeOnly.MinValue);
        }
        else if (anterior is not null)
        {
            ficha.GrupoSanguineo = anterior.GrupoSanguineo;
            ficha.ObraSocial = anterior.ObraSocial;
            ficha.ObraSocialNumero = anterior.ObraSocialNumero;
            ficha.SaludObservaciones = anterior.SaludObservaciones;
            ficha.AptoMedicoVence = anterior.AptoMedicoVence;
        }
        return (ficha, errores);

        static bool Largo(string? v, int max) => v is not null && v.Trim().Length > max;
    }

    /// <summary>DNI o CUIL ya cargados en otro empleado.</summary>
    internal async Task<ErroresValidacion> verificarDuplicados(FichaEmpleado ficha, long empleadoId)
    {
        var errores = new ErroresValidacion();
        if (ficha.Dni is { } dni && await repo.dniEnUso(dni, empleadoId)) errores.Agregar("dni", "Ese DNI ya está cargado en otro empleado.");
        if (ficha.Cuil is { } cuil && await repo.cuilEnUso(cuil, empleadoId)) errores.Agregar("cuil", "Ese CUIL ya está cargado en otro empleado.");
        return errores;
    }

    internal async Task insertarFicha(FichaEmpleado ficha, long empleadoId)
    {
        ficha.EmpleadoId = empleadoId;
        ficha.ActualizadoEn = Ahora;
        ficha.ActualizadoPorId = actor.UsuarioId;
        await repo.guardarFicha(ficha);
    }

    // =================================================================
    // Consultar y editar
    // =================================================================

    private sealed record Objetivo(Usuario Usuario, Empleado Empleado);

    /// <summary>El empleado, si quien consulta puede verlo (si no, "no existe").</summary>
    private async Task<Resultado<Objetivo>> objetivo(long usuarioId)
    {
        if (!PuedeEditar) return Error.Prohibido("No tenés permiso para ver fichas de empleados.");
        var usuario = await usuarios.obtenerPorId(usuarioId);
        var empleado = usuario is { TipoCuenta: TiposCuenta.Empleado } ? await perfiles.obtenerEmpleado(usuarioId) : null;
        if (usuario is null || empleado is null) return Error.NoEncontrado("No existe el empleado.");
        if (!actor.Tiene(Permisos.SucursalesTodas))
        {
            var suyas = await perfiles.obtenerSucursales(usuarioId);
            if (!suyas.Any(s => actor.SucursalIds.Contains(s.Id))) return Error.NoEncontrado("No existe el empleado.");
        }
        // Mismo criterio que la gestión de cuentas: no la de alguien con permisos que vos no tenés.
        if (usuarioId != actor.UsuarioId)
        {
            var rolesObjetivo = await usuarios.obtenerRoles(usuarioId);
            if (rolesObjetivo.Count > 0)
            {
                var permisos = await roles.obtenerPermisosPorRol(rolesObjetivo.Select(r => r.Id).ToList());
                if (permisos.Values.Any(ps => !ps.All(actor.Tiene)))
                    return Error.Prohibido("No podés ver la ficha de alguien con permisos que vos no tenés.");
            }
        }
        return new Objetivo(usuario, empleado);
    }

    public async Task<Resultado<FichaEmpleadoDto>> obtener(long usuarioId)
    {
        var o = await objetivo(usuarioId);
        if (!o.Exito) return o.Error!;
        var dto = await armar(o.Valor!);
        if (VeSalud)
            await auditor.registrar(AccionesAuditoria.FichaEmpleadoSaludVista, ResultadosAuditoria.Exito, "usuario", usuarioId);
        return dto;
    }

    public async Task<Resultado<FichaEmpleadoDto>> guardar(long usuarioId, PeticionFichaEmpleado p)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var o = await objetivo(usuarioId);
        if (!o.Exito) return o.Error!;
        var empleado = o.Valor!.Empleado;
        var anterior = await repo.obtenerFicha(empleado.Id);
        var (ficha, errores) = Validar(p, VeSalud, anterior, Hoy);
        if (errores.HayErrores) return Error.Validacion(errores);
        var duplicados = await verificarDuplicados(ficha, empleado.Id);
        if (duplicados.HayErrores) return Error.Validacion(duplicados);
        try
        {
            await insertarFicha(ficha, empleado.Id);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ese DNI o CUIL ya está cargado en otro empleado.");
        }
        // En la auditoría van los campos que cambiaron, nunca los valores (son datos personales).
        await auditor.registrar(AccionesAuditoria.FichaEmpleadoActualizada, ResultadosAuditoria.Exito, "usuario", usuarioId,
            detalle: new { campos = CamposCambiados(anterior, ficha) });
        await tx.confirmar();
        return await armar(o.Valor!);
    }

    private static List<string> CamposCambiados(FichaEmpleado? a, FichaEmpleado b)
    {
        var cambios = new List<string>();
        void Ver(string nombre, object? x, object? y) { if (!Equals(x, y)) cambios.Add(nombre); }
        Ver("dni", a?.Dni, b.Dni);
        Ver("cuil", a?.Cuil, b.Cuil);
        Ver("fechaNacimiento", a?.FechaNacimiento, b.FechaNacimiento);
        Ver("nacionalidad", a?.Nacionalidad, b.Nacionalidad);
        Ver("domicilio", a?.Domicilio, b.Domicilio);
        Ver("localidad", a?.Localidad, b.Localidad);
        Ver("contactoEmergencia", (a?.EmergenciaNombre, a?.EmergenciaVinculo, a?.EmergenciaTelefono), (b.EmergenciaNombre, b.EmergenciaVinculo, b.EmergenciaTelefono));
        Ver("grupoSanguineo", a?.GrupoSanguineo, b.GrupoSanguineo);
        Ver("obraSocial", (a?.ObraSocial, a?.ObraSocialNumero), (b.ObraSocial, b.ObraSocialNumero));
        Ver("saludObservaciones", a?.SaludObservaciones, b.SaludObservaciones);
        Ver("aptoMedicoVence", a?.AptoMedicoVence, b.AptoMedicoVence);
        return cambios;
    }

    private async Task<FichaEmpleadoDto> armar(Objetivo o)
    {
        var (u, e) = (o.Usuario, o.Empleado);
        var f = await repo.obtenerFicha(e.Id);
        var salud = VeSalud;
        var hoy = Hoy;
        var documentos = (await repo.listarDocumentos(e.Id))
            .Where(d => salud || !TiposDocumentoEmpleado.EsSensible(d.Tipo))
            .Select(d => new DocumentoEmpleadoDto(d.Id, d.Tipo, d.NombreArchivo, d.TipoMime, d.TamanoBytes, d.Descripcion, d.SubidoEn, d.SubidoPor))
            .ToList();
        var nacimiento = f?.FechaNacimiento is { } n ? DateOnly.FromDateTime(n) : (DateOnly?)null;
        var apto = salud && f?.AptoMedicoVence is { } av ? DateOnly.FromDateTime(av) : (DateOnly?)null;

        var faltantes = new List<string>();
        if (f?.Dni is null) faltantes.Add("DNI");
        if (f?.Cuil is null) faltantes.Add("CUIL");
        if (f?.FechaNacimiento is null) faltantes.Add("Fecha de nacimiento");
        if (f?.Domicilio is null) faltantes.Add("Domicilio");
        if (f?.EmergenciaTelefono is null) faltantes.Add("Contacto de emergencia");
        if (documentos.All(d => d.Tipo != TiposDocumentoEmpleado.Dni)) faltantes.Add("Foto del DNI");
        if (documentos.All(d => d.Tipo != TiposDocumentoEmpleado.Curriculum)) faltantes.Add("Currículum");
        if (salud)
        {
            if (f?.GrupoSanguineo is null) faltantes.Add("Grupo sanguíneo");
            if (documentos.All(d => d.Tipo != TiposDocumentoEmpleado.FichaMedica)) faltantes.Add("Ficha médica");
        }

        return new FichaEmpleadoDto(
            u.Id, u.NombreCompleto, u.Email, u.Telefono, e.Legajo, e.FechaIngreso is { } fi ? DateOnly.FromDateTime(fi) : null, e.EstadoLaboral,
            f?.Dni, f?.Cuil is { } c ? ReglasPersonal.FormatearCuil(c) : null, nacimiento, nacimiento is { } nn ? ReglasPersonal.Edad(nn, hoy) : null,
            f?.Nacionalidad, f?.Domicilio, f?.Localidad, f?.EmergenciaNombre, f?.EmergenciaVinculo, f?.EmergenciaTelefono,
            salud, salud ? f?.GrupoSanguineo : null, salud ? f?.ObraSocial : null, salud ? f?.ObraSocialNumero : null,
            salud ? f?.SaludObservaciones : null, apto, apto is { } a && a < hoy,
            documentos, faltantes, f?.ActualizadoEn, PuedeEditar);
    }

    // =================================================================
    // Documentos
    // =================================================================

    public async Task<Resultado<DocumentoEmpleadoDto>> subirDocumento(long usuarioId, string? tipo, string? descripcion, string? nombreArchivo, byte[] datos)
    {
        tipo = tipo?.Trim().ToUpperInvariant();
        if (tipo is null || !TiposDocumentoEmpleado.Todos.Contains(tipo))
            return Error.Validacion(new ErroresValidacion().Agregar("tipo", "Elegí qué documento es."));
        if (TiposDocumentoEmpleado.EsSensible(tipo) && !VeSalud)
            return Error.Prohibido("Para adjuntar la ficha médica hace falta el permiso de datos sensibles.");
        descripcion = ReglasDatos.LimpiarOpcional(descripcion);
        if (descripcion is { Length: > 160 })
            return Error.Validacion(new ErroresValidacion().Agregar("descripcion", "Hasta 160 caracteres."));
        var (mime, error) = ReglasPersonal.ValidarDocumento(datos);
        if (mime is null) return Error.Validacion(new ErroresValidacion().Agregar("archivo", error!));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var o = await objetivo(usuarioId);
        if (!o.Exito) return o.Error!;
        var doc = new DocumentoEmpleado
        {
            EmpleadoId = o.Valor!.Empleado.Id,
            Tipo = tipo,
            NombreArchivo = ReglasPersonal.LimpiarNombreArchivo(nombreArchivo, mime),
            TipoMime = mime,
            TamanoBytes = datos.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(datos)).ToLowerInvariant(),
            Contenido = datos,
            Descripcion = descripcion,
            SubidoEn = Ahora,
            SubidoPorId = actor.UsuarioId,
        };
        doc.Id = await repo.insertarDocumento(doc);
        await auditor.registrar(AccionesAuditoria.DocumentoEmpleadoSubido, ResultadosAuditoria.Exito, "usuario", usuarioId,
            detalle: new { documento = doc.Id, doc.Tipo, doc.TipoMime, doc.TamanoBytes, doc.Sha256 });
        await tx.confirmar();
        return new DocumentoEmpleadoDto(doc.Id, doc.Tipo, doc.NombreArchivo, doc.TipoMime, doc.TamanoBytes, doc.Descripcion, doc.SubidoEn, null);
    }

    private async Task<Resultado<(DocumentoEmpleado Doc, long UsuarioId)>> documentoVisible(long documentoId, bool conContenido)
    {
        var doc = await repo.obtenerDocumento(documentoId, conContenido);
        if (doc is null || await repo.usuarioDeEmpleado(doc.EmpleadoId) is not { } usuarioId) return Error.NoEncontrado("No existe el documento.");
        var o = await objetivo(usuarioId);
        if (!o.Exito) return o.Error!;
        if (TiposDocumentoEmpleado.EsSensible(doc.Tipo) && !VeSalud) return Error.NoEncontrado("No existe el documento.");
        return (doc, usuarioId);
    }

    public async Task<Resultado<ArchivoDocumento>> descargarDocumento(long documentoId)
    {
        var r = await documentoVisible(documentoId, true);
        if (!r.Exito) return r.Error!;
        var (doc, usuarioId) = r.Valor;
        await auditor.registrar(AccionesAuditoria.DocumentoEmpleadoDescargado, ResultadosAuditoria.Exito, "usuario", usuarioId,
            detalle: new { documento = doc.Id, doc.Tipo });
        return new ArchivoDocumento(doc.NombreArchivo, doc.TipoMime, doc.Contenido);
    }

    public async Task<Resultado> borrarDocumento(long documentoId)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = await documentoVisible(documentoId, false);
        if (!r.Exito) return r.Error!;
        var (doc, usuarioId) = r.Valor;
        await repo.borrarDocumento(doc.Id);
        await auditor.registrar(AccionesAuditoria.DocumentoEmpleadoBorrado, ResultadosAuditoria.Exito, "usuario", usuarioId,
            detalle: new { documento = doc.Id, doc.Tipo, doc.Sha256 });
        await tx.confirmar();
        return Resultado.Ok();
    }
}
