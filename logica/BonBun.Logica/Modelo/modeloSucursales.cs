
namespace BonBun.Modelo;

public sealed class modeloSucursales : modeloBase
{
    private const string Columnas = "id, codigo, nombre, direccion, ciudad, telefono, email, zona_horaria, activa, latitud, longitud, " +
        "retiro_activo, delivery_activo, delivery_radio_km, delivery_costo, delivery_gratis_desde";

    public async Task<IReadOnlyList<Sucursal>> listar(IReadOnlyCollection<long>? soloIds)
    {
        if (soloIds is null)
            return await consultar<Sucursal>($"SELECT {Columnas} FROM sucursal ORDER BY nombre");
        if (soloIds.Count == 0)
            return [];
        return await consultar<Sucursal>($"SELECT {Columnas} FROM sucursal WHERE id IN @ids ORDER BY nombre", new { ids = soloIds.ToArray() });
    }

    public Task<Sucursal?> obtenerPorId(long id) =>
        consultarUno<Sucursal>($"SELECT {Columnas} FROM sucursal WHERE id = @id", new { id });

    public Task<Sucursal?> obtener(long id, bool bloquearFila = false) =>
        consultarUno<Sucursal>($"SELECT {Columnas} FROM sucursal WHERE id = @id{(bloquearFila ? " FOR UPDATE" : "")}", new { id });

    public async Task<IReadOnlyList<SucursalDetalleDto>> listarDetalle(IReadOnlyCollection<long>? soloIds)
    {
        if (soloIds is { Count: 0 }) return [];
        var filtro = soloIds is null ? "" : "WHERE s.id IN @ids";
        var filas = await consultar<FilaSucursal>(
            $"""
            SELECT s.id, s.codigo, s.nombre, s.direccion, s.ciudad, s.telefono, s.email, s.zona_horaria, s.activa,
                   s.latitud, s.longitud, s.retiro_activo, s.delivery_activo, s.delivery_radio_km, s.delivery_costo, s.delivery_gratis_desde,
                   (SELECT COUNT(*) FROM mesa me WHERE me.sucursal_id = s.id AND me.activa = 1) AS cantidad_mesas,
                   (SELECT COUNT(*) FROM empleado_sucursal es JOIN empleado e ON e.id = es.empleado_id
                    JOIN usuario u ON u.id = e.usuario_id WHERE es.sucursal_id = s.id AND u.activo = 1) AS cantidad_empleados,
                   (SELECT COUNT(*) FROM precio_sucursal_variante pv WHERE pv.sucursal_id = s.id)
                 + (SELECT COUNT(*) FROM precio_sucursal_complemento pc WHERE pc.sucursal_id = s.id) AS cantidad_precios
            FROM sucursal s {filtro}
            ORDER BY s.activa DESC, s.nombre
            """, new { ids = soloIds?.ToArray() ?? [] });
        return filas.Select(f => new SucursalDetalleDto(f.Id, f.Codigo, f.Nombre, f.Direccion, f.Ciudad, f.Telefono, f.Email,
            f.ZonaHoraria, f.Activa, (int)f.CantidadEmpleados, (int)f.CantidadPrecios, f.Latitud, f.Longitud, f.RetiroActivo,
            f.DeliveryActivo, f.DeliveryRadioKm, f.DeliveryCosto, f.DeliveryGratisDesde, (int)f.CantidadMesas)).ToList();
    }

    public async Task<bool> existeCodigo(string codigo, long? excepto = null) =>
        await escalar<long>("SELECT COUNT(*) FROM sucursal WHERE codigo = @codigo AND id <> @excepto",
            new { codigo, excepto = excepto ?? 0 }) > 0;

    public Task<long> insertar(Sucursal s, DateTime ahora) => insertar(
        """
        INSERT INTO sucursal (codigo, nombre, direccion, ciudad, telefono, email, zona_horaria, activa, creado_en, actualizado_en)
        VALUES (@Codigo, @Nombre, @Direccion, @Ciudad, @Telefono, @Email, @ZonaHoraria, @Activa, @ahora, @ahora)
        """, new { s.Codigo, s.Nombre, s.Direccion, s.Ciudad, s.Telefono, s.Email, s.ZonaHoraria, s.Activa, ahora });

    public Task actualizar(Sucursal s, DateTime ahora) => ejecutar(
        """
        UPDATE sucursal SET nombre = @Nombre, direccion = @Direccion, ciudad = @Ciudad, telefono = @Telefono, email = @Email,
            zona_horaria = @ZonaHoraria, activa = @Activa, actualizado_en = @ahora
        WHERE id = @Id
        """, new { s.Id, s.Nombre, s.Direccion, s.Ciudad, s.Telefono, s.Email, s.ZonaHoraria, s.Activa, ahora });

    public Task actualizarDelivery(Sucursal s, DateTime ahora) => ejecutar(
        """
        UPDATE sucursal SET latitud = @Latitud, longitud = @Longitud, retiro_activo = @RetiroActivo, delivery_activo = @DeliveryActivo,
            delivery_radio_km = @DeliveryRadioKm, delivery_costo = @DeliveryCosto, delivery_gratis_desde = @DeliveryGratisDesde,
            actualizado_en = @ahora
        WHERE id = @Id
        """, new { s.Id, s.Latitud, s.Longitud, s.RetiroActivo, s.DeliveryActivo, s.DeliveryRadioKm, s.DeliveryCosto, s.DeliveryGratisDesde, ahora });

    public async Task<int> contarActivas(bool bloquear) =>
        (int)await escalar<long>($"SELECT COUNT(*) FROM sucursal WHERE activa = 1{(bloquear ? " FOR UPDATE" : "")}");

    private sealed class FilaSucursal
    {
        public long Id { get; set; }
        public string Codigo { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Direccion { get; set; }
        public string? Ciudad { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string ZonaHoraria { get; set; } = "";
        public bool Activa { get; set; }
        public long CantidadEmpleados { get; set; }
        public long CantidadPrecios { get; set; }
        public decimal? Latitud { get; set; }
        public decimal? Longitud { get; set; }
        public bool RetiroActivo { get; set; }
        public bool DeliveryActivo { get; set; }
        public decimal DeliveryRadioKm { get; set; }
        public decimal DeliveryCosto { get; set; }
        public decimal? DeliveryGratisDesde { get; set; }
        public long CantidadMesas { get; set; }
    }
}
