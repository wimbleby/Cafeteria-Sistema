using System.Globalization;

namespace BonBun.Control.Servicios;

/// <summary>Un cupón del pedido, para que las promociones no den dos beneficios sobre la misma unidad.</summary>
public sealed record CuponEnPedido(string Tipo, long? VarianteId);

/// <summary>Datos del pedido que deciden qué promociones valen.</summary>
public sealed record ContextoPromocion(
    long PedidoId, long SucursalId, string Canal, string Origen, long? ClienteUsuarioId, DateTime MomentoUtc, decimal Subtotal);

/// <summary>Una promoción cargada a mano en el pedido (por código o manual).</summary>
public sealed record PromocionForzada(long PromocionId, string Origen);

/// <summary>
/// Promociones: alta, edición, pausa y el cálculo sobre cada pedido.
///
/// El cálculo lo hace siempre el servidor (<see cref="ReglasPromociones"/>):
///  * Valen solo para pedidos del local o de la app propia (no apps externas).
///  * Vigencia, días y horario se miran al momento en que se creó el pedido.
///  * Las unidades cubiertas por un cupón de producto no reciben otra promoción, y si el
///    pedido tiene un cupón de descuento solo entran las que se combinan con cupones.
///  * Cada aplicación queda guardada en el pedido (promoción, origen, descuento, detalle,
///    motivo y quién la cargó). Si el pedido se cancela, ese uso deja de contar.
/// </summary>
public sealed class ServicioPromociones
{
    // Atributos de instancia
    private readonly UnidadDeTrabajo unidadDeTrabajo;
    private readonly modeloPromociones repo;
    private readonly modeloSucursales sucursales;
    private readonly modeloCatalogo catalogo;
    private readonly ServicioFidelizacion fidelizacion;
    private readonly Auditor auditor;
    private readonly ContextoUsuario actor;
    private readonly TimeProvider reloj;

    // Constructores
    public ServicioPromociones(
        UnidadDeTrabajo unidadDeTrabajo,
        modeloPromociones repo,
        modeloSucursales sucursales,
        modeloCatalogo catalogo,
        ServicioFidelizacion fidelizacion,
        Auditor auditor,
        ContextoUsuario actor,
        TimeProvider reloj)
    {
        this.unidadDeTrabajo = unidadDeTrabajo;
        this.repo = repo;
        this.sucursales = sucursales;
        this.catalogo = catalogo;
        this.fidelizacion = fidelizacion;
        this.auditor = auditor;
        this.actor = actor;
        this.reloj = reloj;
    }

    public const int MaximoGrupos = 6;

    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private static DateTime ALocal(DateTime utc, string? zona) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(string.IsNullOrWhiteSpace(zona) ? "America/Argentina/Buenos_Aires" : zona, out var z)
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), z)
            : utc.AddHours(-3);

    private DateOnly Hoy => DateOnly.FromDateTime(ALocal(Ahora, null));

    // =================================================================
    // Gestión
    // =================================================================

    public async Task<Resultado<IReadOnlyList<PromocionDto>>> listar()
    {
        var promos = await repo.listar();
        var dtos = await armar(promos);
        return dtos.OrderBy(d => d.Estado switch { "ACTIVA" => 0, "PROGRAMADA" => 1, "PAUSADA" => 2, _ => 3 }).ThenBy(d => d.Nombre).ToList();
    }

    public async Task<Resultado<PromocionDto>> obtener(long id)
    {
        var p = await repo.obtener(id);
        if (p is null) return Error.NoEncontrado("No existe la promoción.");
        return (await armar([p]))[0];
    }

    public Task<Resultado<PromocionDto>> crear(PeticionPromocion p) => guardar(null, p);

    public Task<Resultado<PromocionDto>> actualizar(long id, PeticionPromocion p) => guardar(id, p);

    private async Task<Resultado<PromocionDto>> guardar(long? id, PeticionPromocion p)
    {
        var errores = new ErroresValidacion();
        var nombre = p.Nombre?.Trim() ?? "";
        var beneficio = p.Beneficio?.Trim().ToUpperInvariant() ?? "";
        var aplicacion = p.Aplicacion?.Trim().ToUpperInvariant() ?? AplicacionesPromocion.Automatica;
        var segmento = p.Segmento?.Trim().ToUpperInvariant() ?? SegmentosPromocion.Todos;
        var canales = p.Canales?.Trim().ToUpperInvariant() ?? CanalesPromocion.Todos;
        var codigo = aplicacion == AplicacionesPromocion.Codigo ? ReglasPromociones.NormalizarCodigo(p.Codigo) : null;
        var valor = p.Valor ?? 0;
        var grupos = (p.Grupos ?? []).ToList();

        errores.AgregarSi(nombre.Length is < 3 or > 80, "nombre", "El nombre va de 3 a 80 caracteres.")
            .AgregarSi(p.Descripcion is { Length: > 300 }, "descripcion", "Hasta 300 caracteres.")
            .AgregarSi(!BeneficiosPromocion.Todos.Contains(beneficio), "beneficio", "Elegí el tipo de beneficio.")
            .AgregarSi(!AplicacionesPromocion.Todas.Contains(aplicacion), "aplicacion", "Elegí cómo se aplica.")
            .AgregarSi(!SegmentosPromocion.Lista.Contains(segmento), "segmento", "Elegí para quién es.")
            .AgregarSi(!CanalesPromocion.Lista.Contains(canales), "canales", "Elegí en qué pedidos vale.")
            .AgregarSi(beneficio is BeneficiosPromocion.Porcentaje or BeneficiosPromocion.SegundaUnidad && valor is <= 0 or > 100,
                "valor", "El porcentaje va de 1 a 100 (100 en la 2.ª unidad es un 2x1).")
            .AgregarSi(beneficio is BeneficiosPromocion.Monto or BeneficiosPromocion.PrecioFijo && valor <= 0, "valor", "Ingresá el importe.")
            .AgregarSi(valor > 10_000_000, "valor", "El importe es demasiado alto.")
            .AgregarSi(beneficio == BeneficiosPromocion.PrecioFijo && grupos.Count == 0, "grupos", "Un precio especial necesita los productos del combo (al menos un grupo).")
            .AgregarSi(p.Tope is < 0, "tope", "El tope no puede ser negativo.")
            .AgregarSi(aplicacion == AplicacionesPromocion.Codigo && codigo is not { Length: >= 4 and <= 30 }, "codigo", "El código va de 4 a 30 letras o números.")
            .AgregarSi(p.MontoMinimo is < 0, "montoMinimo", "El monto mínimo no puede ser negativo.")
            .AgregarSi(p.VigenteDesde is { } d && p.VigenteHasta is { } h && d > h, "vigenteHasta", "Termina antes de empezar.")
            .AgregarSi(p.DiasSemana is < 1 or > 127, "diasSemana", "Elegí al menos un día.")
            .AgregarSi((p.HoraDesde is null) != (p.HoraHasta is null), "horaHasta", "Completá las dos horas o ninguna.")
            .AgregarSi(p.HoraDesde is { } hd && hd == p.HoraHasta, "horaHasta", "La hora de fin tiene que ser distinta de la de inicio.")
            .AgregarSi(p.LimiteUsos is < 1, "limiteUsos", "El límite tiene que ser 1 o más.")
            .AgregarSi(p.LimitePorCliente is < 1, "limitePorCliente", "El límite tiene que ser 1 o más.")
            .AgregarSi(p.Prioridad is < -100 or > 100, "prioridad", "La prioridad va de -100 a 100.")
            .AgregarSi(grupos.Count > MaximoGrupos, "grupos", $"Hasta {MaximoGrupos} grupos.")
            .AgregarSi(grupos.Any(g => g.Cantidad is < 1 or > 20), "grupos", "Cada grupo lleva de 1 a 20 unidades.")
            .AgregarSi(grupos.Any(g => g.Nombre is { Length: > 60 }), "grupos", "El nombre de cada grupo va hasta 60 caracteres.");

        var sucursalIds = (p.SucursalIds ?? []).Distinct().ToList();
        if (sucursalIds.Count > 0)
        {
            var existentes = (await sucursales.listar(sucursalIds)).Select(s => s.Id).ToHashSet();
            errores.AgregarSi(sucursalIds.Any(s => !existentes.Contains(s)), "sucursalIds", "Alguna sucursal no existe.");
        }
        if (grupos.Count > 0)
        {
            var productos = (await catalogo.listarProductos()).Select(x => x.Id).ToHashSet();
            var categorias = (await catalogo.listarCategorias()).Select(x => x.Id).ToHashSet();
            errores.AgregarSi(grupos.Any(g => (g.ProductoIds ?? []).Any(x => !productos.Contains(x)) || (g.CategoriaIds ?? []).Any(x => !categorias.Contains(x))),
                "grupos", "Algún producto o categoría elegido ya no existe.");
        }
        if (errores.HayErrores) return Error.Validacion(errores);

        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        Promocion promo;
        if (id is { } existente)
        {
            var cargada = await repo.obtener(existente);
            if (cargada is null) return Error.NoEncontrado("No existe la promoción.");
            promo = cargada;
        }
        else promo = new Promocion { CreadoEn = Ahora, Activa = false };

        promo.Nombre = nombre;
        promo.Descripcion = ReglasDatos.LimpiarOpcional(p.Descripcion);
        promo.Beneficio = beneficio;
        promo.Valor = beneficio == BeneficiosPromocion.Regalo ? 0 : valor;
        promo.Tope = p.Tope is > 0 ? p.Tope : null;
        promo.Aplicacion = aplicacion;
        promo.Codigo = codigo;
        promo.Segmento = segmento;
        promo.Canales = canales;
        promo.MontoMinimo = p.MontoMinimo is > 0 ? p.MontoMinimo : null;
        promo.VigenteDesde = p.VigenteDesde?.ToDateTime(TimeOnly.MinValue);
        promo.VigenteHasta = p.VigenteHasta?.ToDateTime(TimeOnly.MinValue);
        promo.DiasSemana = p.DiasSemana ?? 127;
        promo.HoraDesde = p.HoraDesde?.ToTimeSpan();
        promo.HoraHasta = p.HoraHasta?.ToTimeSpan();
        promo.LimiteUsos = p.LimiteUsos;
        promo.LimitePorCliente = p.LimitePorCliente;
        promo.LimiteClienteAnual = p.LimiteClienteAnual && p.LimitePorCliente is not null;
        promo.Prioridad = p.Prioridad ?? 0;
        promo.Combinable = p.Combinable;
        promo.CombinaConCupones = p.CombinaConCupones;
        promo.ActualizadoEn = Ahora;
        promo.ActualizadoPorId = actor.UsuarioId;
        try
        {
            if (id is null) promo.Id = await repo.insertar(promo);
            else await repo.actualizar(promo);
        }
        catch (ExcepcionDuplicado)
        {
            return Error.Conflicto("Ya hay una promoción con ese nombre o con ese código.");
        }
        await repo.reemplazarSucursales(promo.Id, sucursalIds);
        await repo.reemplazarGrupos(promo.Id, grupos.Select((g, i) => new GrupoPromocion
        {
            Nombre = string.IsNullOrWhiteSpace(g.Nombre) ? $"Grupo {i + 1}" : g.Nombre.Trim(),
            Cantidad = g.Cantidad ?? 1,
            Orden = i + 1,
            ProductoIds = (g.ProductoIds ?? []).Distinct().ToList(),
            CategoriaIds = (g.CategoriaIds ?? []).Distinct().ToList(),
        }).ToList());
        await auditor.registrar(id is null ? AccionesAuditoria.PromocionCreada : AccionesAuditoria.PromocionActualizada,
            ResultadosAuditoria.Exito, "promocion", promo.Id, detalle: new { promo.Nombre, promo.Beneficio, promo.Valor, promo.Aplicacion });
        await tx.confirmar();
        return (await armar([promo]))[0];
    }

    public async Task<Resultado<PromocionDto>> cambiarEstado(long id, bool activa)
    {
        await using var tx = await unidadDeTrabajo.iniciarTransaccion();
        var p = await repo.obtener(id);
        if (p is null) return Error.NoEncontrado("No existe la promoción.");
        await repo.cambiarEstado(id, activa, actor.UsuarioId, Ahora);
        await auditor.registrar(activa ? AccionesAuditoria.PromocionActivada : AccionesAuditoria.PromocionPausada,
            ResultadosAuditoria.Exito, "promocion", id, detalle: new { p.Nombre });
        await tx.confirmar();
        p.Activa = activa;
        return (await armar([p]))[0];
    }

    private string Estado(Promocion p)
    {
        var hoy = Hoy;
        if (p.VigenteHasta is { } h && DateOnly.FromDateTime(h) < hoy) return "VENCIDA";
        if (!p.Activa) return "PAUSADA";
        if (p.VigenteDesde is { } d && DateOnly.FromDateTime(d) > hoy) return "PROGRAMADA";
        return "ACTIVA";
    }

    private async Task<List<PromocionDto>> armar(IReadOnlyList<Promocion> promos)
    {
        var ids = promos.Select(p => p.Id).ToList();
        var grupos = (await repo.grupos(ids)).ToLookup(g => g.PromocionId);
        var porSucursal = await repo.sucursales();
        var usos = await repo.usos();
        var productos = (await catalogo.listarProductos()).ToDictionary(x => x.Id, x => x.Nombre);
        var categorias = (await catalogo.listarCategorias()).ToDictionary(x => x.Id, x => x.Nombre);
        return promos.Select(p =>
        {
            var gs = grupos[p.Id].OrderBy(g => g.Orden).Select(g => new GrupoPromocionDto(g.Nombre, g.Cantidad, g.ProductoIds, g.CategoriaIds,
                Contenido(g, productos, categorias))).ToList();
            var uso = usos.GetValueOrDefault(p.Id);
            return new PromocionDto(p.Id, p.Nombre, p.Descripcion, p.Beneficio, p.Valor, p.Tope, p.Aplicacion, p.Codigo, p.Segmento, p.Canales,
                p.MontoMinimo, p.VigenteDesde is { } d ? DateOnly.FromDateTime(d) : null, p.VigenteHasta is { } h ? DateOnly.FromDateTime(h) : null,
                p.DiasSemana, p.HoraDesde is { } hd ? TimeOnly.FromTimeSpan(hd) : null, p.HoraHasta is { } hh ? TimeOnly.FromTimeSpan(hh) : null,
                p.LimiteUsos, p.LimitePorCliente, p.LimiteClienteAnual, p.Prioridad, p.Combinable, p.CombinaConCupones, p.Activa, Estado(p),
                porSucursal.GetValueOrDefault(p.Id) ?? [], gs, uso?.Usos ?? 0, uso?.Total ?? 0, Resumen(p, gs));
        }).ToList();
    }

    private static string Contenido(GrupoPromocion g, IReadOnlyDictionary<long, string> productos, IReadOnlyDictionary<long, string> categorias)
    {
        var nombres = g.CategoriaIds.Select(c => categorias.GetValueOrDefault(c, "?"))
            .Concat(g.ProductoIds.Select(x => productos.GetValueOrDefault(x, "?"))).ToList();
        return nombres.Count == 0 ? "Cualquier producto" : string.Join(", ", nombres);
    }

    private static string N(decimal v) => v.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(",", "§").Replace(".", ",").Replace("§", ".");

    /// <summary>En una línea: "10% · Bebida caliente + Medialunas o tostadas · 07:00 a 12:00 · todos los días".</summary>
    public static string Resumen(Promocion p, IReadOnlyList<GrupoPromocionDto> grupos)
    {
        var partes = new List<string>
        {
            p.Beneficio switch
            {
                BeneficiosPromocion.Porcentaje => $"{N(p.Valor)}% de descuento" + (p.Tope is { } t ? $" (hasta $ {N(t)})" : ""),
                BeneficiosPromocion.Monto => $"$ {N(p.Valor)} menos",
                BeneficiosPromocion.PrecioFijo => $"Combo a $ {N(p.Valor)}",
                BeneficiosPromocion.SegundaUnidad => p.Valor >= 100 ? "2x1" : $"2.ª unidad al {N(p.Valor)}%",
                _ => "De regalo" + (p.Tope is { } tr ? $" (hasta $ {N(tr)})" : ""),
            },
        };
        if (grupos.Count > 0)
            partes.Add(string.Join(" + ", grupos.Select(g => (g.Cantidad > 1 ? $"{g.Cantidad} × " : "") + g.Nombre)));
        if (p.HoraDesde is { } hd && p.HoraHasta is { } hh) partes.Add($"{hd:hh\\:mm} a {hh:hh\\:mm}");
        if (p.DiasSemana != 127)
        {
            string[] dias = ["lun", "mar", "mié", "jue", "vie", "sáb", "dom"];
            partes.Add(p.DiasSemana == 31 ? "lunes a viernes" : string.Join(", ", dias.Where((_, i) => (p.DiasSemana & (1 << i)) != 0)));
        }
        if (p.Aplicacion == AplicacionesPromocion.Codigo) partes.Add($"código {p.Codigo}");
        if (p.Aplicacion == AplicacionesPromocion.Manual) partes.Add("la aplica el personal");
        return string.Join(" · ", partes);
    }

    // =================================================================
    // Cálculo sobre un pedido
    // =================================================================

    private static string NombreDia(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "lunes", DayOfWeek.Tuesday => "martes", DayOfWeek.Wednesday => "miércoles", DayOfWeek.Thursday => "jueves",
        DayOfWeek.Friday => "viernes", DayOfWeek.Saturday => "sábados", _ => "domingos",
    };

    /// <summary>Por qué no vale esta promoción en este pedido (null: vale).</summary>
    private async Task<string?> motivoNoAplica(Promocion p, IReadOnlyList<long> sucursalesPromo, ContextoPromocion c, DateTime local,
        Dictionary<long, (bool Premium, bool Cumpleanos)> segmentos)
    {
        var dia = DateOnly.FromDateTime(local);
        if (!p.Activa) return "La promoción está en pausa.";
        if (p.VigenteDesde is { } d && dia < DateOnly.FromDateTime(d)) return $"Empieza el {DateOnly.FromDateTime(d):dd/MM/yyyy}.";
        if (p.VigenteHasta is { } h && dia > DateOnly.FromDateTime(h)) return "Ya venció.";
        if (!ReglasPromociones.DiaHabilitado(p.DiasSemana, local.DayOfWeek)) return $"No vale los {NombreDia(local.DayOfWeek)}.";
        var desde = p.HoraDesde is { } hd ? TimeOnly.FromTimeSpan(hd) : (TimeOnly?)null;
        var hasta = p.HoraHasta is { } hh ? TimeOnly.FromTimeSpan(hh) : (TimeOnly?)null;
        if (!ReglasPromociones.EnHorario(desde, hasta, TimeOnly.FromDateTime(local))) return $"Vale de {desde:HH\\:mm} a {hasta:HH\\:mm}.";
        if (sucursalesPromo.Count > 0 && !sucursalesPromo.Contains(c.SucursalId)) return "No vale en esta sucursal.";
        if (!CanalesPromocion.Acepta(p.Canales, c.Canal))
            return p.Canales == CanalesPromocion.Local ? "Es solo para pedidos en el local." : "Es solo para pedidos desde la app.";
        if (p.MontoMinimo is { } min && c.Subtotal < min) return $"Vale desde $ {N(min)} en productos.";

        var necesitaCliente = p.Segmento != SegmentosPromocion.Todos || p.LimitePorCliente is not null;
        if (necesitaCliente && c.ClienteUsuarioId is null) return "Primero identificá al cliente (su código o QR).";
        if (c.ClienteUsuarioId is { } cliente)
        {
            if (p.Segmento == SegmentosPromocion.Nuevos && await repo.contarComprasCliente(cliente, c.PedidoId) > 0)
                return "Es solo para la primera compra.";
            if (p.Segmento == SegmentosPromocion.Invitados)
            {
                if (!await repo.esInvitado(cliente)) return "Es para quien se registró con el código de invitación de un cliente.";
                if (await repo.contarComprasCliente(cliente, c.PedidoId) > 0) return "Es solo para la primera compra del invitado.";
            }
            if (p.Segmento == SegmentosPromocion.Invitadores
                && await repo.invitacionesCompletadas(cliente) <= await repo.contarUsosCliente(p.Id, cliente, null, c.PedidoId))
                return "Se gana cuando un amigo invitado hace su primera compra.";
            if (p.Segmento is SegmentosPromocion.Premium or SegmentosPromocion.Cumpleanos)
            {
                if (!segmentos.TryGetValue(cliente, out var seg))
                {
                    seg = await fidelizacion.segmentosCliente(cliente);
                    segmentos[cliente] = seg;
                }
                if (p.Segmento == SegmentosPromocion.Premium && !seg.Premium) return "Es para clientes premium.";
                if (p.Segmento == SegmentosPromocion.Cumpleanos && !seg.Cumpleanos) return "Es para los días cerca del cumpleaños del cliente.";
            }
            if (p.LimitePorCliente is { } lc)
            {
                var desdeAnio = p.LimiteClienteAnual ? new DateTime(local.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(3) : (DateTime?)null;
                if (await repo.contarUsosCliente(p.Id, cliente, desdeAnio, c.PedidoId) >= lc)
                    return p.LimiteClienteAnual ? "El cliente ya la usó este año." : "El cliente ya la usó.";
            }
        }
        if (p.LimiteUsos is { } lu && await repo.contarUsos(p.Id, c.PedidoId) >= lu) return "Se agotaron los usos de esta promoción.";
        return null;
    }

    /// <summary>Calcula las promociones del pedido. Devuelve las que aplican y las forzadas (con su motivo si no aplican).</summary>
    public async Task<List<(Promocion Promo, PromoCalculada Calculo, string Origen)>> calcular(
        ContextoPromocion c, IReadOnlyList<PedidoItem> items, IReadOnlyList<CuponEnPedido> cupones, decimal descuentoCupones,
        IReadOnlyList<PromocionForzada> forzadas)
    {
        var resultado = new List<(Promocion, PromoCalculada, string)>();
        var promos = await repo.listar();
        var forzadasPorId = forzadas.ToDictionary(f => f.PromocionId, f => f.Origen);

        if (!ReglasFidelizacion.OrigenSumaPuntos(c.Origen))
        {
            foreach (var p in promos.Where(p => forzadasPorId.ContainsKey(p.Id)))
                resultado.Add((p, new PromoCalculada(p.Id, 0, "Las promociones no valen para pedidos de apps externas."), forzadasPorId[p.Id]));
            return resultado;
        }

        var sucursal = await sucursales.obtenerPorId(c.SucursalId);
        var local = ALocal(c.MomentoUtc, sucursal?.ZonaHoraria);
        var porSucursal = await repo.sucursales();
        var grupos = (await repo.grupos()).ToLookup(g => g.PromocionId);
        var conDescuento = cupones.Any(x => x.Tipo == TiposRecompensa.Descuento);
        var segmentos = new Dictionary<long, (bool, bool)>();

        var candidatas = new List<PromoParaPedido>();
        foreach (var p in promos)
        {
            var forzada = forzadasPorId.ContainsKey(p.Id);
            if (!forzada && (!p.Activa || p.Aplicacion != AplicacionesPromocion.Automatica)) continue;
            var motivo = await motivoNoAplica(p, porSucursal.GetValueOrDefault(p.Id) ?? [], c, local, segmentos);
            if (motivo is null && conDescuento && !p.CombinaConCupones) motivo = "No se combina con cupones de descuento.";
            if (motivo is not null)
            {
                if (forzada) resultado.Add((p, new PromoCalculada(p.Id, 0, motivo), forzadasPorId[p.Id]));
                continue;
            }
            candidatas.Add(new PromoParaPedido(p.Id, p.Nombre, p.Beneficio, p.Valor, p.Tope, p.Prioridad, p.Combinable, forzada,
                grupos[p.Id].OrderBy(g => g.Orden).Select(g => new GrupoPromo(g.Nombre, g.Cantidad, g.ProductoIds.ToHashSet(), g.CategoriaIds.ToHashSet())).ToList()));
        }
        if (candidatas.Count == 0) return resultado;

        // Unidades del pedido, sin las que ya cubre un cupón de producto (la más cara de ese tamaño).
        var activos = items.Where(i => !i.Anulado).ToList();
        var categorias = await repo.categoriasDeProductos(activos.Select(i => i.ProductoId).Distinct().ToList());
        var cantidades = activos.Select(i => i.Cantidad).ToArray();
        foreach (var cupon in cupones.Where(x => x.Tipo == TiposRecompensa.Producto && x.VarianteId is not null))
        {
            var k = Enumerable.Range(0, activos.Count).Where(j => activos[j].VarianteId == cupon.VarianteId && cantidades[j] > 0)
                .OrderByDescending(j => activos[j].PrecioUnitario).Cast<int?>().FirstOrDefault();
            if (k is { } j) cantidades[j]--;
        }
        var unidades = ReglasPromociones.Unidades(activos.Select((i, j) => (i.Id != 0 ? i.Id : -(j + 1), i.ProductoId,
            categorias.GetValueOrDefault(i.ProductoId), i.NombreProducto, i.PrecioUnitario, i.Complementos.Sum(x => x.Precio), cantidades[j])));

        var calculos = ReglasPromociones.Resolver(candidatas, unidades, c.Subtotal - descuentoCupones);
        var porId = promos.ToDictionary(p => p.Id);
        foreach (var calc in calculos)
            resultado.Add((porId[calc.PromocionId], calc, forzadasPorId.GetValueOrDefault(calc.PromocionId, AplicacionesPromocion.Automatica)));
        return resultado;
    }

    /// <summary>Recalcula y guarda las promociones de un pedido. Devuelve el descuento total por promociones.</summary>
    internal async Task<decimal> recalcularPedido(Pedido pedido, IReadOnlyList<PedidoItem> items, decimal subtotal,
        IReadOnlyList<Cupon> cupones, decimal descuentoCupones)
    {
        var existentes = await repo.dePedido(pedido.Id);
        // Un pedido terminado no cambia: se respeta lo que se cobró.
        if (EstadosPedido.EsFinal(pedido.Estado)) return existentes.Sum(e => e.Descuento);
        var forzadas = existentes.Where(e => e.Origen != AplicacionesPromocion.Automatica)
            .Select(e => new PromocionForzada(e.PromocionId, e.Origen)).ToList();
        var contexto = new ContextoPromocion(pedido.Id, pedido.SucursalId, pedido.Canal, pedido.Origen, pedido.ClienteUsuarioId, pedido.CreadoEn, subtotal);
        var calculos = await calcular(contexto, items, cupones.Select(x => new CuponEnPedido(x.Tipo, x.VarianteId)).ToList(), descuentoCupones, forzadas);

        var ahora = Ahora;
        foreach (var (promo, calc, origen) in calculos)
        {
            var anterior = existentes.FirstOrDefault(e => e.PromocionId == promo.Id);
            if (anterior is not null && anterior.Descuento == calc.Descuento && anterior.Detalle == calc.Detalle
                && anterior.ClienteUsuarioId == pedido.ClienteUsuarioId) continue;
            await repo.guardarEnPedido(new PedidoPromocion
            {
                PedidoId = pedido.Id, PromocionId = promo.Id, Nombre = anterior?.Nombre ?? promo.Nombre, Origen = origen,
                Descuento = calc.Descuento, Detalle = calc.Detalle, Motivo = anterior?.Motivo, ClienteUsuarioId = pedido.ClienteUsuarioId,
                AplicadaPorId = anterior?.AplicadaPorId, CreadoEn = anterior?.CreadoEn ?? ahora, ActualizadoEn = ahora,
            });
        }
        // Las automáticas que dejaron de aplicar se quitan.
        foreach (var e in existentes.Where(e => e.Origen == AplicacionesPromocion.Automatica && calculos.All(x => x.Promo.Id != e.PromocionId)))
            await repo.quitarDePedido(pedido.Id, e.PromocionId);

        var total = calculos.Sum(x => x.Calculo.Descuento);
        await repo.actualizarDescuentoPedido(pedido.Id, total);
        return total;
    }

    internal async Task<IReadOnlyList<PromocionAplicadaDto>> dePedido(long pedidoId) =>
        (await repo.dePedido(pedidoId)).OrderByDescending(x => x.Descuento)
        .Select(x => new PromocionAplicadaDto(x.PromocionId, x.Nombre, x.Origen, x.Descuento, x.Detalle, x.Motivo, x.AplicadaPor)).ToList();

    internal Task<Promocion?> porCodigo(string? codigo) => repo.obtenerPorCodigo(ReglasPromociones.NormalizarCodigo(codigo));

    internal Task<Promocion?> porId(long id) => repo.obtener(id);

    internal Task guardarForzada(PedidoPromocion pp) => repo.guardarEnPedido(pp);

    internal Task quitarDePedido(long pedidoId, long promocionId) => repo.quitarDePedido(pedidoId, promocionId);

    /// <summary>Las que se pueden cargar a mano en el pedido (con código o manuales) y valen ahora.</summary>
    internal async Task<IReadOnlyList<PromocionDisponibleDto>> disponibles(Pedido pedido)
    {
        var promos = (await repo.listar()).Where(p => p.Activa && p.Aplicacion != AplicacionesPromocion.Automatica).ToList();
        var grupos = (await repo.grupos()).ToLookup(g => g.PromocionId);
        var hoy = Hoy;
        return promos.Where(p => (p.VigenteDesde is null || DateOnly.FromDateTime(p.VigenteDesde.Value) <= hoy)
                                 && (p.VigenteHasta is null || DateOnly.FromDateTime(p.VigenteHasta.Value) >= hoy))
            .OrderBy(p => p.Nombre)
            .Select(p => new PromocionDisponibleDto(p.Id, p.Nombre, p.Descripcion, p.Aplicacion,
                Resumen(p, grupos[p.Id].Select(g => new GrupoPromocionDto(g.Nombre, g.Cantidad, g.ProductoIds, g.CategoriaIds, "")).ToList())))
            .ToList();
    }
}
