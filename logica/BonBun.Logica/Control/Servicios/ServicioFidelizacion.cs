
namespace BonBun.Control.Servicios;

/// <summary>
/// Programa de fidelización: puntos, recompensas, cupones, premium y cumpleaños.
///
/// Reglas:
///  * Suman los pedidos propios (app, caja, mozo) con el cliente identificado:
///    1 punto cada "pesos por punto" de lo pagado por los productos (sin el envío).
///  * Los puntos vencen a los "meses de vigencia"; al canjear se usan primero los que vencen antes.
///  * Canjear descuenta los puntos y da un cupón con código (vale "días del cupón").
///    Un cupón de producto o de descuento se aplica a un pedido; uno de objeto se entrega en mano.
///  * Si se anula un cupón sin usar, vuelven los puntos que todavía no vencieron.
///  * Premium: automático con "compras premium" en "días premium" (dura "meses premium"),
///    o a mano (encargado o gerente). Quitarlo a mano frena el automático hasta que se vuelva a dar.
///  * Cumpleaños: una vez por año, cerca de la fecha, una recompensa marcada para cumpleaños o puntos de regalo.
///  * Los movimientos de puntos no se borran ni se cambian.
/// </summary>
public sealed class ServicioFidelizacion
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloFidelizacion repo;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioFidelizacion(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloFidelizacion repo,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repo = repo;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const string NivelPuntos = "PUNTOS";
    public const string NivelPremium = "PREMIUM";
    public const int MaximoMovimientos = 50;
    public const int MaximoCupones = 40;
    public const int HorasParaSumarDespues = 24;

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    /// <summary>La fecha en Argentina (los vencimientos y el cumpleaños son por día).</summary>
    private DateOnly Hoy
    {
        get
        {
            var local = TimeZoneInfo.TryFindSystemTimeZoneById("America/Argentina/Buenos_Aires", out var zona)
                ? TimeZoneInfo.ConvertTimeFromUtc(Ahora, zona)
                : Ahora.AddHours(-3);
            return DateOnly.FromDateTime(local);
        }
    }

    private static DateTime Fecha(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);

    private bool VeSucursal(long sucursalId) => actor.Tiene(Permisos.SucursalesTodas) || actor.SucursalIds.Contains(sucursalId);

    // =================================================================
    // Cuenta, saldo y vencimientos
    // =================================================================

    /// <summary>La cuenta del cliente (se crea la primera vez, con su código de tarjeta). Usar dentro de una transacción.</summary>
    internal async Task<CuentaFidelizacion> cuenta(long usuarioId, bool bloquear = false)
    {
        for (var intento = 0; ; intento++)
        {
            if (await repo.obtenerCuenta(usuarioId, bloquear) is { } existente) return existente;
            var nueva = new CuentaFidelizacion
            {
                UsuarioId = usuarioId, Codigo = ReglasFidelizacion.NuevoCodigo("BB", 8), CreadoEn = Ahora, ActualizadoEn = Ahora,
            };
            try
            {
                await repo.insertarCuenta(nueva);
            }
            catch (ExcepcionDuplicado) when (intento < 4)
            {
                // Código repetido (o la creó otro pedido al mismo tiempo): se vuelve a buscar o a intentar.
            }
        }
    }

    private bool EsPremium(CuentaFidelizacion c) =>
        ReglasFidelizacion.EsPremium(c.PremiumDesde, c.PremiumHasta is { } h ? DateOnly.FromDateTime(h) : null, Hoy);

    private string Nivel(CuentaFidelizacion c) => EsPremium(c) ? NivelPremium : NivelPuntos;

    private DateOnly? PremiumHasta(CuentaFidelizacion c) => EsPremium(c) && c.PremiumHasta is { } h ? DateOnly.FromDateTime(h) : null;

    private async Task<int> saldo(long usuarioId) => ReglasFidelizacion.Saldo(await repo.listarLotes(usuarioId), Hoy);

    /// <summary>Los lotes vencidos quedan en 0 (con su movimiento) y los cupones vencidos pasan a VENCIDO.</summary>
    private async Task procesarVencimientos(long usuarioId)
    {
        var perdidos = await repo.vaciarLotesVencidos(usuarioId, Fecha(Hoy));
        if (perdidos > 0)
            await repo.insertarMovimiento(usuarioId, TiposMovimientoPuntos.Vencidos, -perdidos, await this.saldo(usuarioId), null, null,
                "Vencieron sin usar", null, Ahora);
        await repo.vencerCupones(usuarioId, Fecha(Hoy));
    }

    private VencimientoPuntosDto? ProximoVencimiento(IReadOnlyList<LotePuntos> lotes)
    {
        var hoy = Hoy;
        var proximo = lotes.Where(l => l.Restante > 0 && l.VenceEn >= hoy).GroupBy(l => l.VenceEn).OrderBy(g => g.Key).FirstOrDefault();
        return proximo is null ? null : new VencimientoPuntosDto(proximo.Sum(l => l.Restante), proximo.Key);
    }

    private async Task<int> acreditar(long usuarioId, string tipo, int puntos, long? pedidoId, string? motivo, ProgramaFidelizacion programa)
    {
        var saldo = await this.saldo(usuarioId) + puntos;
        var movimiento = await repo.insertarMovimiento(usuarioId, tipo, puntos, saldo, pedidoId, null, motivo, actor.UsuarioId, Ahora);
        await repo.insertarLote(usuarioId, movimiento, puntos, Fecha(ReglasFidelizacion.VenceEn(Hoy, programa.MesesVigencia)));
        return saldo;
    }

    /// <summary>Descuenta puntos de los lotes que vencen primero. False si no alcanzan.</summary>
    private async Task<bool> debitar(long usuarioId, string tipo, int puntos, long? cuponId, string? motivo)
    {
        var lotes = await repo.listarLotes(usuarioId);
        var consumo = ReglasFidelizacion.Consumir(lotes, puntos, Hoy);
        if (consumo is null) return false;
        foreach (var (loteId, cantidad) in consumo)
        {
            await repo.sumarALote(loteId, -cantidad);
            if (cuponId is { } c) await repo.insertarCuponLote(c, loteId, cantidad);
        }
        await repo.insertarMovimiento(usuarioId, tipo, -puntos, ReglasFidelizacion.Saldo(lotes, Hoy) - puntos, null, cuponId, motivo,
            actor.UsuarioId, Ahora);
        return true;
    }

    // =================================================================
    // Cliente: mi tarjeta, canjes y cumpleaños
    // =================================================================

    private async Task<DatosClientePrograma?> datosPropios() => actor.UsuarioId is { } id ? await repo.datosCliente(id) : null;

    private static Error SoloClientes() => Error.Prohibido("El programa de puntos es para cuentas de cliente.");

    public async Task<Resultado<MiFidelizacionDto>> miCuenta()
    {
        if (await datosPropios() is not { } datos) return SoloClientes();
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var dto = await armarMiCuenta(datos);
        await tx.confirmar();
        return dto;
    }

    private async Task<MiFidelizacionDto> armarMiCuenta(DatosClientePrograma d)
    {
        var programa = await repo.obtenerPrograma();
        var cuenta = await this.cuenta(d.UsuarioId, bloquear: true);
        await procesarVencimientos(d.UsuarioId);
        var lotes = await repo.listarLotes(d.UsuarioId);
        var saldo = ReglasFidelizacion.Saldo(lotes, Hoy);
        var premium = EsPremium(cuenta);
        var recompensas = (await repo.listarRecompensas()).Where(r => r.Recompensa.Activa)
            .Select(r => ADto(r.Recompensa, r.Producto, saldo, premium, programa.Activo)).ToList();
        var compras = await repo.contarCompras(d.UsuarioId, Ahora.AddDays(-programa.PremiumDias));
        var cupones = (await repo.listarCupones(d.UsuarioId, false, MaximoCupones)).Select(ADto).ToList();
        var movimientos = await repo.listarMovimientos(d.UsuarioId, MaximoMovimientos);
        return new MiFidelizacionDto(cuenta.Codigo, d.Nombre, d.Apodo, Nivel(cuenta), PremiumHasta(cuenta), saldo, ProximoVencimiento(lotes), compras,
            ADto(programa), Cumpleanos(d, cuenta, programa, recompensas, premium), recompensas, cupones, movimientos);
    }

    private CumpleanosDto Cumpleanos(DatosClientePrograma d, CuentaFidelizacion cuenta, ProgramaFidelizacion programa,
        IReadOnlyList<RecompensaDto> recompensas, bool premium)
    {
        var opciones = recompensas.Where(r => r.RegaloCumpleanos && (!r.SoloPremium || premium) && r.Stock is null or > 0)
            .Select(r => r with { PuedeCanjear = programa.Activo, MotivoNoCanjeable = null }).ToList();
        if (d.FechaNacimiento is not { } nacimiento) return new CumpleanosDto("SIN_FECHA", null, null, null, programa.CumpleanosPuntos, opciones);
        var hoy = Hoy;
        var nac = DateOnly.FromDateTime(nacimiento);
        if (ReglasFidelizacion.CumpleanosCercano(nac, hoy, programa.CumpleanosDias) is { } cumple)
        {
            var estado = cuenta.UltimoCumpleanos == cumple.Year ? "YA_ELEGIDO" : programa.Activo ? "DISPONIBLE" : "FUERA_DE_FECHA";
            return new CumpleanosDto(estado, cumple, cumple.AddDays(-programa.CumpleanosDias), cumple.AddDays(programa.CumpleanosDias),
                programa.CumpleanosPuntos, opciones);
        }
        // El próximo cumpleaños, para avisar desde cuándo se puede elegir.
        var proximo = Enumerable.Range(0, 2).Select(i => hoy.Year + i)
            .Select(a => new DateOnly(a, nac.Month, Math.Min(nac.Day, DateTime.DaysInMonth(a, nac.Month))))
            .First(f => f.AddDays(programa.CumpleanosDias) >= hoy);
        return new CumpleanosDto("FUERA_DE_FECHA", proximo, proximo.AddDays(-programa.CumpleanosDias), proximo.AddDays(programa.CumpleanosDias),
            programa.CumpleanosPuntos, opciones);
    }

    public async Task<Resultado<CuponDto>> canjear(PeticionCanje p)
    {
        if (await datosPropios() is not { } datos) return SoloClientes();
        if (p.RecompensaId is not { } recompensaId)
            return Error.Validacion(new ErroresValidacion().Agregar("recompensaId", "Elegí qué querés canjear."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var programa = await repo.obtenerPrograma();
        if (!programa.Activo) return Error.Conflicto("El programa de puntos está en pausa: por ahora no se puede canjear.");
        var cuenta = await this.cuenta(datos.UsuarioId, bloquear: true);
        await procesarVencimientos(datos.UsuarioId);
        var r = await repo.obtenerRecompensa(recompensaId, bloquearFila: true);
        if (r is null || !r.Activa) return Error.NoEncontrado("Esa recompensa ya no está disponible.");
        if (r.SoloPremium && !EsPremium(cuenta)) return Error.Conflicto("Esta recompensa es solo para clientes premium.");
        if (r.Stock is 0) return Error.Conflicto("Se agotó. Elegí otra recompensa.");
        var saldo = await this.saldo(datos.UsuarioId);
        if (saldo < r.Puntos) return Error.Conflicto($"Te faltan {Miles(r.Puntos - saldo)} puntos para \"{r.Nombre}\".");

        var cupon = await emitirCupon(datos.UsuarioId, r, r.Puntos, OrigenesCupon.Puntos, programa);
        if (!await debitar(datos.UsuarioId, TiposMovimientoPuntos.Canje, r.Puntos, cupon.Id, r.Nombre))
            return Error.Conflicto($"Te faltan puntos para \"{r.Nombre}\".");
        await tx.confirmar();
        return ADto(new CuponConDatos(cupon, null, r.VarianteId is { } v ? await repo.nombreVariante(v) : null));
    }

    private async Task<Cupon> emitirCupon(long usuarioId, Recompensa r, int puntos, string origen, ProgramaFidelizacion programa)
    {
        if (r.Stock is not null) await repo.cambiarStock(r.Id, -1);
        var cupon = new Cupon
        {
            UsuarioId = usuarioId, RecompensaId = r.Id, Nombre = r.Nombre, Tipo = r.Tipo, VarianteId = r.VarianteId, Porcentaje = r.Porcentaje,
            Tope = r.Tope, Puntos = puntos, Origen = origen, Estado = EstadosCupon.Disponible, VenceEn = Fecha(Hoy.AddDays(programa.CuponDias)),
            CreadoEn = Ahora, ActualizadoEn = Ahora,
        };
        for (var intento = 0; ; intento++)
        {
            cupon.Codigo = ReglasFidelizacion.NuevoCodigo("C", 7);
            try
            {
                cupon.Id = await repo.insertarCupon(cupon);
                return cupon;
            }
            catch (ExcepcionDuplicado) when (intento < 4)
            {
            }
        }
    }

    public async Task<Resultado<MiFidelizacionDto>> elegirCumpleanos(PeticionCumpleanos p)
    {
        if (await datosPropios() is not { } datos) return SoloClientes();
        var quierePuntos = p.Puntos == true;
        if (quierePuntos == (p.RecompensaId is not null))
            return Error.Validacion(new ErroresValidacion().Agregar("recompensaId", "Elegí un regalo: una de las opciones o los puntos."));
        if (datos.FechaNacimiento is not { } nacimiento)
            return Error.Validacion(new ErroresValidacion().Agregar("fechaNacimiento",
                "Cargá tu fecha de nacimiento en Mi cuenta para recibir tu regalo de cumpleaños."));

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var programa = await repo.obtenerPrograma();
        if (!programa.Activo) return Error.Conflicto("El programa de puntos está en pausa.");
        var cuenta = await this.cuenta(datos.UsuarioId, bloquear: true);
        await procesarVencimientos(datos.UsuarioId);
        if (ReglasFidelizacion.CumpleanosCercano(DateOnly.FromDateTime(nacimiento), Hoy, programa.CumpleanosDias) is not { } cumple)
            return Error.Conflicto($"El regalo se elige desde {programa.CumpleanosDias} días antes hasta {programa.CumpleanosDias} días después de tu cumpleaños.");
        if (cuenta.UltimoCumpleanos == cumple.Year) return Error.Conflicto("Ya elegiste tu regalo de este cumpleaños. ¡Feliz cumple!");

        if (quierePuntos)
        {
            if (programa.CumpleanosPuntos <= 0) return Error.Conflicto("Este año el regalo de cumpleaños no incluye puntos: elegí otra opción.");
            await acreditar(datos.UsuarioId, TiposMovimientoPuntos.Cumpleanos, programa.CumpleanosPuntos, null, "Regalo de cumpleaños", programa);
        }
        else
        {
            var r = await repo.obtenerRecompensa(p.RecompensaId!.Value, bloquearFila: true);
            if (r is null || !r.Activa || !r.RegaloCumpleanos)
                return Error.Validacion(new ErroresValidacion().Agregar("recompensaId", "Esa opción no es un regalo de cumpleaños."));
            if (r.SoloPremium && !EsPremium(cuenta)) return Error.Conflicto("Esa opción es solo para clientes premium.");
            if (r.Stock is 0) return Error.Conflicto("Se agotó. Elegí otra opción.");
            await emitirCupon(datos.UsuarioId, r, 0, OrigenesCupon.Cumpleanos, programa);
        }
        await repo.marcarCumpleanos(datos.UsuarioId, cumple.Year, Ahora);
        cuenta.UltimoCumpleanos = cumple.Year;
        var dto = await armarMiCuenta(datos);
        await tx.confirmar();
        return dto;
    }

    /// <summary>El cliente devuelve un cupón que no usó: vuelven los puntos (los que no vencieron).</summary>
    public async Task<Resultado<MiFidelizacionDto>> devolverMiCupon(long cuponId)
    {
        if (await datosPropios() is not { } datos) return SoloClientes();
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await this.cuenta(datos.UsuarioId, bloquear: true);
        await procesarVencimientos(datos.UsuarioId);
        var cupon = await repo.obtenerCupon(cuponId, bloquearFila: true);
        if (cupon is null || cupon.UsuarioId != datos.UsuarioId) return Error.NoEncontrado("No existe el cupón.");
        if (cupon.Origen == OrigenesCupon.Cumpleanos) return Error.Conflicto("Los regalos de cumpleaños no se devuelven.");
        if (cupon.Estado != EstadosCupon.Disponible) return Error.Conflicto("Ese cupón ya no está disponible.");
        await anularCupon(cupon, "Devuelto por el cliente");
        var dto = await armarMiCuenta(datos);
        await tx.confirmar();
        return dto;
    }

    private async Task<int> anularCupon(Cupon cupon, string motivo)
    {
        cupon.Estado = EstadosCupon.Anulado;
        cupon.MotivoAnulacion = motivo;
        cupon.ActualizadoEn = Ahora;
        await repo.actualizarCupon(cupon);
        await repo.cambiarStock(cupon.RecompensaId, +1);
        var devueltos = 0;
        foreach (var (loteId, puntos, venceEn) in await repo.lotesDeCupon(cupon.Id))
        {
            if (DateOnly.FromDateTime(venceEn) < Hoy) continue;
            await repo.sumarALote(loteId, puntos);
            devueltos += puntos;
        }
        if (devueltos > 0)
            await repo.insertarMovimiento(cupon.UsuarioId, TiposMovimientoPuntos.Devolucion, devueltos, await this.saldo(cupon.UsuarioId), null,
                cupon.Id, motivo, actor.UsuarioId, Ahora);
        return devueltos;
    }

    // =================================================================
    // Personal: reglas y recompensas
    // =================================================================

    public async Task<Resultado<ProgramaFidelizacionDto>> programa() => ADto(await repo.obtenerPrograma());

    public async Task<Resultado<ProgramaFidelizacionDto>> guardarPrograma(PeticionProgramaFidelizacion p)
    {
        var e = new ErroresValidacion()
            .AgregarSi(p.PesosPorPunto is not (>= 1 and <= 1_000_000), "pesosPorPunto", "Escribí cuántos pesos hacen 1 punto (por ejemplo 140).")
            .AgregarSi(p.MesesVigencia is not (>= 1 and <= 60), "mesesVigencia", "Los puntos tienen que durar entre 1 y 60 meses.")
            .AgregarSi(p.PremiumCompras is not (>= 1 and <= 500), "premiumCompras", "Escribí cuántas compras hacen falta (entre 1 y 500).")
            .AgregarSi(p.PremiumDias is not (>= 1 and <= 365), "premiumDias", "El período tiene que ser de 1 a 365 días.")
            .AgregarSi(p.PremiumMeses is not (>= 1 and <= 60), "premiumMeses", "El premium tiene que durar entre 1 y 60 meses.")
            .AgregarSi(p.CumpleanosPuntos is not (>= 0 and <= 100_000), "cumpleanosPuntos", "Escribí los puntos de regalo (0 = sin esa opción).")
            .AgregarSi(p.CumpleanosDias is not (>= 0 and <= 31), "cumpleanosDias", "Entre 0 y 31 días.")
            .AgregarSi(p.CuponDias is not (>= 1 and <= 365), "cuponDias", "Los cupones tienen que valer entre 1 y 365 días.");
        if (e.HayErrores) return Error.Validacion(e);
        var programa = new ProgramaFidelizacion
        {
            PesosPorPunto = Math.Round(p.PesosPorPunto!.Value, 2), MesesVigencia = p.MesesVigencia!.Value, PremiumCompras = p.PremiumCompras!.Value,
            PremiumDias = p.PremiumDias!.Value, PremiumMeses = p.PremiumMeses!.Value, CumpleanosPuntos = p.CumpleanosPuntos!.Value,
            CumpleanosDias = p.CumpleanosDias!.Value, CuponDias = p.CuponDias!.Value, Activo = p.Activo ?? true,
        };
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        await repo.guardarPrograma(programa, actor.UsuarioId, Ahora);
        await auditor.registrar(AccionesAuditoria.ProgramaFidelizacionActualizado, ResultadosAuditoria.Exito, "programa_fidelizacion", 1,
            detalle: ADto(programa));
        await tx.confirmar();
        return ADto(programa);
    }

    public async Task<Resultado<IReadOnlyList<RecompensaDto>>> recompensas()
    {
        var todas = actor.Tiene(Permisos.FidelizacionGestionar);
        return (await repo.listarRecompensas()).Where(r => todas || r.Recompensa.Activa)
            .Select(r => ADto(r.Recompensa, r.Producto, null, false, false)).ToList();
    }

    public Task<Resultado<RecompensaDto>> crearRecompensa(PeticionRecompensa p) => guardarRecompensa(null, p);

    public Task<Resultado<RecompensaDto>> actualizarRecompensa(long id, PeticionRecompensa p) => guardarRecompensa(id, p);

    private async Task<Resultado<RecompensaDto>> guardarRecompensa(long? id, PeticionRecompensa p)
    {
        var tipo = p.Tipo?.Trim().ToUpperInvariant();
        var nombre = ReglasDatos.LimpiarOpcional(p.Nombre);
        var e = new ErroresValidacion()
            .AgregarSi(nombre is null || nombre.Length is < 2 or > 80, "nombre", "Escribí un nombre (de 2 a 80 caracteres).")
            .AgregarSi(p.Descripcion is { Length: > 300 }, "descripcion", "La descripción no puede superar los 300 caracteres.")
            .AgregarSi(!TiposRecompensa.EsValido(tipo), "tipo", "Elegí si es un producto, un descuento o un objeto.")
            .AgregarSi(p.Puntos is not (>= 1 and <= 1_000_000), "puntos", "Escribí cuántos puntos cuesta (un número entero mayor que 0).")
            .AgregarSi(tipo == TiposRecompensa.Producto && p.VarianteId is null, "varianteId", "Elegí el producto (y el tamaño) que cubre.")
            .AgregarSi(tipo == TiposRecompensa.Descuento && p.Porcentaje is not (> 0 and <= 100), "porcentaje", "Escribí el porcentaje (de 1 a 100).")
            .AgregarSi(tipo == TiposRecompensa.Descuento && p.Tope is <= 0, "tope", "El tope tiene que ser mayor que 0 (o dejalo vacío).")
            .AgregarSi(p.Stock is < 0, "stock", "El stock no puede ser negativo (vacío = sin control de stock).");
        if (e.HayErrores) return Error.Validacion(e);
        if (tipo == TiposRecompensa.Producto && await repo.nombreVariante(p.VarianteId!.Value) is null)
            return Error.Validacion(new ErroresValidacion().Agregar("varianteId", "Ese producto no existe."));
        if (await repo.existeRecompensa(nombre!, id)) return Error.Conflicto($"Ya existe la recompensa \"{nombre}\".");

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var r = id is { } existente ? await repo.obtenerRecompensa(existente, bloquearFila: true) : new Recompensa();
        if (r is null) return Error.NoEncontrado("No existe la recompensa.");
        r.Nombre = nombre!;
        r.Descripcion = ReglasDatos.LimpiarOpcional(p.Descripcion);
        r.Tipo = tipo!;
        r.Puntos = p.Puntos!.Value;
        r.VarianteId = tipo == TiposRecompensa.Producto ? p.VarianteId : null;
        r.Porcentaje = tipo == TiposRecompensa.Descuento ? Math.Round(p.Porcentaje!.Value, 2) : null;
        r.Tope = tipo == TiposRecompensa.Descuento ? p.Tope : null;
        r.Stock = p.Stock;
        r.SoloPremium = p.SoloPremium ?? false;
        r.RegaloCumpleanos = p.RegaloCumpleanos ?? false;
        r.Activa = p.Activa ?? true;
        r.Orden = p.Orden ?? r.Orden;
        if (id is null)
        {
            r.Id = await repo.insertarRecompensa(r, Ahora);
            await auditor.registrar(AccionesAuditoria.RecompensaCreada, ResultadosAuditoria.Exito, "recompensa", r.Id, detalle: new { r.Nombre, r.Tipo, r.Puntos });
        }
        else
        {
            await repo.actualizarRecompensa(r, Ahora);
            await auditor.registrar(AccionesAuditoria.RecompensaActualizada, ResultadosAuditoria.Exito, "recompensa", r.Id,
                detalle: new { r.Nombre, r.Tipo, r.Puntos, r.Activa });
        }
        await tx.confirmar();
        return ADto(r, r.VarianteId is { } v ? await repo.nombreVariante(v) : null, null, false, false);
    }

    // =================================================================
    // Personal: clientes
    // =================================================================

    public async Task<Resultado<IReadOnlyList<ClienteProgramaDto>>> buscarClientes(string? texto)
    {
        var t = texto?.Trim() ?? "";
        if (t.Length < 2) return Error.Validacion(new ErroresValidacion().Agregar("texto", "Escribí al menos 2 letras del nombre, el email o el código."));
        var encontrados = await repo.buscarClientes(t, 20);
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var lista = new List<ClienteProgramaDto>();
        foreach (var d in encontrados) lista.Add(await resumenCliente(d));
        await tx.confirmar();
        return lista;
    }

    private async Task<ClienteProgramaDto> resumenCliente(DatosClientePrograma d)
    {
        var cuenta = await this.cuenta(d.UsuarioId, bloquear: true);
        await procesarVencimientos(d.UsuarioId);
        var disponibles = (await repo.listarCupones(d.UsuarioId, true, MaximoCupones)).Select(ADto).ToList();
        return new ClienteProgramaDto(d.UsuarioId, d.Nombre, d.Apodo, d.Email, cuenta.Codigo, Nivel(cuenta), PremiumHasta(cuenta), EsPremium(cuenta) ? cuenta.PremiumOrigen : null,
            await this.saldo(d.UsuarioId), disponibles);
    }

    public async Task<Resultado<ClienteProgramaDetalleDto>> cliente(long usuarioId)
    {
        if (await repo.datosCliente(usuarioId) is not { } d) return Error.NoEncontrado("No existe el cliente.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var dto = await detalleCliente(d);
        await tx.confirmar();
        return dto;
    }

    private async Task<ClienteProgramaDetalleDto> detalleCliente(DatosClientePrograma d)
    {
        var resumen = await resumenCliente(d);
        var programa = await repo.obtenerPrograma();
        var compras = await repo.contarCompras(d.UsuarioId, Ahora.AddDays(-programa.PremiumDias));
        var cupones = (await repo.listarCupones(d.UsuarioId, false, MaximoCupones)).Select(ADto).ToList();
        return new ClienteProgramaDetalleDto(resumen, compras, d.FechaNacimiento is not null, ProximoVencimiento(await repo.listarLotes(d.UsuarioId)),
            cupones, await repo.listarMovimientos(d.UsuarioId, MaximoMovimientos));
    }

    public async Task<Resultado<ClienteProgramaDetalleDto>> premium(long usuarioId, PeticionPremium p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        var e = new ErroresValidacion()
            .AgregarSi(p.Premium is null, "premium", "Indicá si se da o se quita el premium.")
            .AgregarSi(motivo is null || motivo.Length > 200, "motivo", "Indicá el motivo (hasta 200 caracteres).")
            .AgregarSi(p.Hasta is { } h && h < Hoy, "hasta", "La fecha de fin no puede ser anterior a hoy.");
        if (e.HayErrores) return Error.Validacion(e);
        if (await repo.datosCliente(usuarioId) is not { } d) return Error.NoEncontrado("No existe el cliente.");

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var cuenta = await this.cuenta(usuarioId, bloquear: true);
        if (p.Premium == true)
        {
            if (!EsPremium(cuenta)) cuenta.PremiumDesde = Ahora;
            cuenta.PremiumHasta = p.Hasta is { } hasta ? Fecha(hasta) : null;
            cuenta.PremiumOrigen = OrigenesPremium.Manual;
            cuenta.PremiumAutomaticoBloqueado = false;
        }
        else
        {
            if (!EsPremium(cuenta)) return Error.Conflicto($"{d.Nombre} no es premium.");
            cuenta.PremiumDesde = null;
            cuenta.PremiumHasta = null;
            cuenta.PremiumOrigen = null;
            cuenta.PremiumAutomaticoBloqueado = true;
        }
        await repo.actualizarPremium(cuenta, Ahora);
        await auditor.registrar(p.Premium == true ? AccionesAuditoria.PremiumOtorgado : AccionesAuditoria.PremiumQuitado, ResultadosAuditoria.Exito,
            "cliente", usuarioId, motivo, new { p.Hasta });
        var dto = await detalleCliente(d);
        await tx.confirmar();
        return dto;
    }

    public async Task<Resultado<ClienteProgramaDetalleDto>> ajustarPuntos(long usuarioId, PeticionAjustePuntos p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        var e = new ErroresValidacion()
            .AgregarSi(p.Puntos is null or 0 or > 100_000 or < -100_000, "puntos", "Escribí los puntos a sumar (o a restar, con signo menos).")
            .AgregarSi(motivo is null || motivo.Length > 200, "motivo", "Indicá el motivo (hasta 200 caracteres).");
        if (e.HayErrores) return Error.Validacion(e);
        if (await repo.datosCliente(usuarioId) is not { } d) return Error.NoEncontrado("No existe el cliente.");

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var programa = await repo.obtenerPrograma();
        await this.cuenta(usuarioId, bloquear: true);
        await procesarVencimientos(usuarioId);
        var puntos = p.Puntos!.Value;
        if (puntos > 0) await acreditar(usuarioId, TiposMovimientoPuntos.Ajuste, puntos, null, motivo, programa);
        else if (!await debitar(usuarioId, TiposMovimientoPuntos.Ajuste, -puntos, null, motivo))
            return Error.Conflicto($"{d.Nombre} tiene {Miles(await this.saldo(usuarioId))} puntos: no se pueden restar {Miles(-puntos)}.");
        await auditor.registrar(AccionesAuditoria.AjustePuntos, ResultadosAuditoria.Exito, "cliente", usuarioId, motivo, new { puntos });
        var dto = await detalleCliente(d);
        await tx.confirmar();
        return dto;
    }

    /// <summary>Anular un cupón sin usar (por ejemplo, se canjeó por error): vuelven los puntos que no vencieron.</summary>
    public async Task<Resultado<ClienteProgramaDetalleDto>> anularCupon(long cuponId, PeticionMotivo p)
    {
        var motivo = ReglasDatos.LimpiarOpcional(p.Motivo);
        if (motivo is null || motivo.Length > 200)
            return Error.Validacion(new ErroresValidacion().Agregar("motivo", "Indicá el motivo (hasta 200 caracteres)."));
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var cupon = await repo.obtenerCupon(cuponId, bloquearFila: true);
        if (cupon is null || await repo.datosCliente(cupon.UsuarioId) is not { } d) return Error.NoEncontrado("No existe el cupón.");
        await this.cuenta(cupon.UsuarioId, bloquear: true);
        if (cupon.Estado != EstadosCupon.Disponible)
            return Error.Conflicto(cupon.PedidoId is not null ? "El cupón está aplicado a un pedido: quitalo del pedido primero." : "Ese cupón ya no está disponible.");
        var devueltos = await anularCupon(cupon, motivo);
        await auditor.registrar(AccionesAuditoria.CuponAnulado, ResultadosAuditoria.Exito, "cupon", cupon.Id, motivo, new { cupon.Codigo, devueltos });
        var dto = await detalleCliente(d);
        await tx.confirmar();
        return dto;
    }

    /// <summary>Lo que la caja ve al escanear o escribir el código de un cupón.</summary>
    public async Task<Resultado<CuponDto>> cuponPorCodigo(string? codigo)
    {
        var cupon = await repo.obtenerCuponPorCodigo(ReglasFidelizacion.NormalizarCodigo(codigo));
        if (cupon is null) return Error.NoEncontrado("No encontramos ese cupón. Revisá el código.");
        if (cupon.Estado == EstadosCupon.Disponible && DateOnly.FromDateTime(cupon.VenceEn) < Hoy) cupon.Estado = EstadosCupon.Vencido;
        return ADto(new CuponConDatos(cupon, null, cupon.VarianteId is { } v ? await repo.nombreVariante(v) : null));
    }

    /// <summary>Se entrega un objeto canjeado (sticker, libreta, peluche…).</summary>
    public async Task<Resultado<CuponDto>> entregarObjeto(PeticionCodigo p)
    {
        if (p.SucursalId is not { } sucursalId || !VeSucursal(sucursalId)) return Error.NoEncontrado("No existe la sucursal o no la tenés asignada.");
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var cupon = await repo.obtenerCuponPorCodigo(ReglasFidelizacion.NormalizarCodigo(p.Codigo), bloquearFila: true);
        if (cupon is null) return Error.NoEncontrado("No encontramos ese cupón. Revisá el código.");
        if (ValidarDisponible(cupon) is { } error) return error;
        if (cupon.Tipo != TiposRecompensa.Objeto) return Error.Conflicto("Ese cupón no es de un objeto: se aplica a un pedido.");
        cupon.Estado = EstadosCupon.Usado;
        cupon.SucursalId = sucursalId;
        cupon.UsadoEn = Ahora;
        cupon.UsadoPorId = actor.UsuarioId;
        cupon.ActualizadoEn = Ahora;
        await repo.actualizarCupon(cupon);
        await auditor.registrar(AccionesAuditoria.ObjetoEntregado, ResultadosAuditoria.Exito, "cupon", cupon.Id, null, new { cupon.Codigo, cupon.Nombre },
            sucursalId: sucursalId);
        await tx.confirmar();
        return ADto(new CuponConDatos(cupon, null, null));
    }

    /// <summary>1500 → "1.500" (como se escriben los números en Argentina).</summary>
    private static string Miles(int n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", ".");

    private Error? ValidarDisponible(Cupon cupon) => cupon.Estado switch
    {
        EstadosCupon.Usado => Error.Conflicto($"El cupón {cupon.Codigo} ya se usó."),
        EstadosCupon.Anulado => Error.Conflicto($"El cupón {cupon.Codigo} está anulado."),
        EstadosCupon.Vencido => Error.Conflicto($"El cupón {cupon.Codigo} venció."),
        _ when DateOnly.FromDateTime(cupon.VenceEn) < Hoy => Error.Conflicto($"El cupón {cupon.Codigo} venció el {cupon.VenceEn:dd/MM/yyyy}."),
        _ => null,
    };

    // =================================================================
    // Pedidos (se llaman dentro de la transacción del pedido)
    // =================================================================

    /// <summary>Busca la tarjeta del cliente por su código (el del QR).</summary>
    internal async Task<Resultado<(CuentaFidelizacion Cuenta, DatosClientePrograma Datos)>> tarjetaPorCodigo(string? codigo)
    {
        var normalizado = ReglasFidelizacion.NormalizarCodigo(codigo);
        if (normalizado.Length == 0)
            return Error.Validacion(new ErroresValidacion().Agregar("codigo", "Escaneá el QR de la tarjeta o escribí su código."));
        var cuenta = await repo.obtenerCuentaPorCodigo(normalizado);
        if (cuenta is null || await repo.datosCliente(cuenta.UsuarioId) is not { } datos)
            return Error.Validacion(new ErroresValidacion().Agregar("codigo", "No encontramos esa tarjeta. Revisá el código."));
        return (cuenta, datos);
    }

    internal async Task<string?> nombreCliente(long usuarioId) => (await repo.datosCliente(usuarioId))?.Nombre;

    /// <summary>
    /// Suma los puntos de un pedido terminado (una sola vez). Sin cliente identificado no hace nada:
    /// se puede identificar después (dentro de las 24 horas) y ahí suma.
    /// </summary>
    internal async Task acreditarPedido(Pedido pedido)
    {
        if (pedido.PuntosGanados is not null || pedido.ClienteUsuarioId is not { } usuarioId) return;
        if (!ReglasFidelizacion.OrigenSumaPuntos(pedido.Origen) || await repo.datosCliente(usuarioId) is null)
        {
            await repo.marcarPuntosPedido(pedido.Id, 0);
            pedido.PuntosGanados = 0;
            return;
        }
        var programa = await repo.obtenerPrograma();
        var cuenta = await this.cuenta(usuarioId, bloquear: true);
        await procesarVencimientos(usuarioId);
        var puntos = programa.Activo
            ? ReglasFidelizacion.PuntosPorMonto(ReglasFidelizacion.MontoQueSuma(pedido.Total, pedido.CostoEnvio), programa.PesosPorPunto)
            : 0;
        await repo.marcarPuntosPedido(pedido.Id, puntos);
        pedido.PuntosGanados = puntos;
        if (puntos == 0) return;
        await acreditar(usuarioId, TiposMovimientoPuntos.Ganados, puntos, pedido.Id, $"Pedido #{pedido.Numero}", programa);

        // Premium automático por compras frecuentes.
        if (cuenta.PremiumAutomaticoBloqueado) return;
        var vigente = EsPremium(cuenta);
        if (vigente && cuenta.PremiumOrigen == OrigenesPremium.Manual) return;
        var compras = await repo.contarCompras(usuarioId, Ahora.AddDays(-programa.PremiumDias));
        if (!ReglasFidelizacion.CalificaPremium(compras, programa.PremiumCompras)) return;
        cuenta.PremiumDesde = vigente ? cuenta.PremiumDesde : Ahora;
        cuenta.PremiumHasta = Fecha(Hoy.AddMonths(programa.PremiumMeses));
        cuenta.PremiumOrigen = OrigenesPremium.Automatico;
        await repo.actualizarPremium(cuenta, Ahora);
    }

    /// <summary>Valida un cupón para usarlo en un pedido de ese cliente (null = sirve).</summary>
    internal Error? ValidarCuponParaPedido(Cupon? cupon, long? clienteUsuarioId, IReadOnlyList<Cupon> yaAplicados)
    {
        if (cupon is null) return Error.Validacion(new ErroresValidacion().Agregar("codigo", "No encontramos ese cupón. Revisá el código."));
        if (ValidarDisponible(cupon) is { } error) return error;
        if (!TiposRecompensa.SeAplicaAPedido(cupon.Tipo))
            return Error.Conflicto("Ese cupón es de un objeto: se entrega en mano desde Fidelización, no se aplica a un pedido.");
        if (clienteUsuarioId is { } c && c != cupon.UsuarioId) return Error.Conflicto("Ese cupón es de otro cliente.");
        if (cupon.Tipo == TiposRecompensa.Descuento && yaAplicados.Any(x => x.Tipo == TiposRecompensa.Descuento && x.Id != cupon.Id))
            return Error.Conflicto("El pedido ya tiene un cupón de descuento: se usa uno por pedido.");
        return null;
    }

    internal async Task<Cupon?> cuponPorCodigoParaUsar(string? codigo) =>
        await repo.obtenerCuponPorCodigo(ReglasFidelizacion.NormalizarCodigo(codigo), bloquearFila: true);

    internal Task<IReadOnlyList<Cupon>> cuponesDePedido(long pedidoId) => repo.cuponesDePedido(pedidoId);

    /// <summary>Para las promociones por segmento: si el cliente es premium y si está cerca de su cumpleaños.</summary>
    internal async Task<(bool Premium, bool Cumpleanos)> segmentosCliente(long usuarioId)
    {
        var cuenta = await repo.obtenerCuenta(usuarioId);
        var premium = cuenta is not null && EsPremium(cuenta);
        var datos = await repo.datosCliente(usuarioId);
        var programa = await repo.obtenerPrograma();
        var cumple = datos?.FechaNacimiento is { } n
                     && ReglasFidelizacion.CumpleanosCercano(DateOnly.FromDateTime(n), Hoy, programa.CumpleanosDias) is not null;
        return (premium, cumple);
    }

    internal async Task marcarCuponUsado(Cupon cupon, Pedido pedido)
    {
        cupon.Estado = EstadosCupon.Usado;
        cupon.PedidoId = pedido.Id;
        cupon.SucursalId = pedido.SucursalId;
        cupon.UsadoEn = Ahora;
        cupon.UsadoPorId = actor.UsuarioId;
        cupon.ActualizadoEn = Ahora;
        await repo.actualizarCupon(cupon);
    }

    /// <summary>Vuelve a dejar disponible un cupón que estaba en el pedido.</summary>
    internal async Task liberarCupon(Cupon cupon)
    {
        cupon.Estado = EstadosCupon.Disponible;
        cupon.PedidoId = null;
        cupon.Descuento = null;
        cupon.SucursalId = null;
        cupon.UsadoEn = null;
        cupon.UsadoPorId = null;
        cupon.ActualizadoEn = Ahora;
        await repo.actualizarCupon(cupon);
    }

    /// <summary>Si el pedido se cancela, los cupones vuelven a estar disponibles.</summary>
    internal async Task liberarCupones(long pedidoId)
    {
        foreach (var c in await repo.cuponesDePedido(pedidoId)) await liberarCupon(c);
    }

    internal static IReadOnlyList<ItemParaCupon> ItemsParaCupon(IEnumerable<PedidoItem> items) =>
        items.Where(i => !i.Anulado).Select((i, n) => new ItemParaCupon(i.Id != 0 ? i.Id : -(n + 1), i.VarianteId,
            ReglasFidelizacion.PrecioBase(i.PrecioUnitario, i.Complementos.Sum(c => c.Precio)), i.Cantidad)).ToList();

    /// <summary>Recalcula el descuento de cada cupón del pedido y devuelve el total a descontar.</summary>
    internal async Task<decimal> recalcularDescuento(long pedidoId, IReadOnlyList<PedidoItem> items)
    {
        var cupones = await repo.cuponesDePedido(pedidoId);
        if (cupones.Count == 0) return 0;
        var descuentos = ReglasFidelizacion.Descuentos(
            cupones.Select(c => new CuponParaPedido(c.Id, c.Tipo, c.VarianteId, c.Porcentaje, c.Tope)).ToList(), ItemsParaCupon(items));
        foreach (var c in cupones)
        {
            var d = descuentos.GetValueOrDefault(c.Id);
            if (c.Descuento == d) continue;
            c.Descuento = d;
            c.ActualizadoEn = Ahora;
            await repo.actualizarCupon(c);
        }
        return descuentos.Values.Sum();
    }

    internal Task actualizarImportesPedido(long pedidoId, decimal subtotal, decimal descuento, decimal total, DateTime ahora) =>
        repo.actualizarImportesPedido(pedidoId, subtotal, descuento, total, ahora);

    internal Task asignarClientePedido(long pedidoId, long? usuarioId, string? nombre) => repo.asignarClientePedido(pedidoId, usuarioId, nombre, Ahora);

    internal async Task<IReadOnlyList<CuponAplicadoDto>> cuponesAplicados(long pedidoId) =>
        (await repo.cuponesDePedido(pedidoId)).Select(c => new CuponAplicadoDto(c.Id, c.Codigo, c.Nombre, c.Tipo, c.Descuento ?? 0)).ToList();

    /// <summary>El cliente del programa en el pedido, como lo ve la caja (saldo y cupones para usar).</summary>
    internal async Task<ClientePedidoDto?> clienteDePedido(long usuarioId)
    {
        if (await repo.datosCliente(usuarioId) is not { } d || await repo.obtenerCuenta(usuarioId) is not { } cuenta) return null;
        var hoy = Hoy;
        var cupones = (await repo.listarCupones(usuarioId, true, MaximoCupones))
            .Where(c => DateOnly.FromDateTime(c.Cupon.VenceEn) >= hoy).Select(ADto).ToList();
        return new ClientePedidoDto(usuarioId, d.Apodo is { } apodo ? $"{d.Nombre} ({apodo})" : d.Nombre, cuenta.Codigo, Nivel(cuenta),
            ReglasFidelizacion.Saldo(await repo.listarLotes(usuarioId), hoy), cupones);
    }

    /// <summary>Asegura que el cliente tenga su tarjeta (al identificarlo con su código ya la tiene).</summary>
    internal Task<CuentaFidelizacion> asegurarCuenta(long usuarioId) => this.cuenta(usuarioId);

    // =================================================================

    private static ProgramaFidelizacionDto ADto(ProgramaFidelizacion p) =>
        new(p.PesosPorPunto, p.MesesVigencia, p.PremiumCompras, p.PremiumDias, p.PremiumMeses, p.CumpleanosPuntos, p.CumpleanosDias, p.CuponDias, p.Activo);

    /// <summary>Para el cliente (con saldo) dice si puede canjear y, si no, por qué.</summary>
    private static RecompensaDto ADto(Recompensa r, string? producto, int? saldo, bool premium, bool programaActivo)
    {
        string? motivo = null;
        if (saldo is { } s)
        {
            motivo = !programaActivo ? "El programa está en pausa."
                : r.SoloPremium && !premium ? "Solo para clientes premium."
                : r.Stock is 0 ? "Sin stock por ahora."
                : s < r.Puntos ? $"Te faltan {Miles(r.Puntos - s)} puntos."
                : null;
        }
        return new RecompensaDto(r.Id, r.Nombre, r.Descripcion, r.Tipo, r.Puntos, r.VarianteId, producto, r.Porcentaje, r.Tope, r.Stock, r.SoloPremium,
            r.RegaloCumpleanos, r.Activa, r.Orden, saldo is not null && motivo is null, motivo);
    }

    private static CuponDto ADto(CuponConDatos x)
    {
        var c = x.Cupon;
        return new CuponDto(c.Id, c.Codigo, c.Nombre, c.Tipo, ReglasFidelizacion.Detalle(c.Tipo, x.Producto, c.Porcentaje, c.Tope), c.Origen, c.Estado,
            c.Puntos, DateOnly.FromDateTime(c.VenceEn), c.PedidoId, x.PedidoNumero, c.Descuento, c.UsadoEn, c.CreadoEn);
    }
}
