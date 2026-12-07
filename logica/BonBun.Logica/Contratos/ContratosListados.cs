namespace BonBun.Contratos;

// Listados de Usuarios separados por tipo de cuenta, con filtros y orden.

/// <summary>
/// Orden: NOMBRE, ANTIGUEDAD (más antiguos primero), RECIENTES (ingresos más nuevos), HORAS (más horas en 30 días), LEGAJO.
/// </summary>
public sealed record FiltroEmpleados(
    string? Busqueda, bool? Activo, long? PuestoId, string? Rol, long? SucursalId, string? Orden, int? Pagina, int? Tamano);

public sealed record EmpleadoListadoDto(
    UsuarioResumen Usuario, long EmpleadoId, string EstadoLaboral, long? PuestoId, string? Puesto, string? PuestoColor,
    DateOnly? FechaIngreso, int? AntiguedadDias, int MinutosTrabajados30Dias, int Turnos30Dias);

/// <summary>
/// Segmento: TODOS, PREMIUM, RECURRENTES (3 o más compras en 90 días), NUEVOS (registrados en 30 días),
/// INACTIVOS (compraron alguna vez y no en 90 días), SIN_COMPRAS, CUMPLEANOS (cumplen este mes).
/// Orden: COMPRAS, GASTO, PUNTOS, ULTIMA_COMPRA, RECIENTES (registro más nuevo), ANTIGUOS, NOMBRE.
/// </summary>
public sealed record FiltroClientes(string? Busqueda, bool? Activo, string? Segmento, string? Orden, int? Pagina, int? Tamano);

public sealed record ClienteListadoDto(
    UsuarioResumen Usuario, string? Telefono, DateTime RegistradoEn, bool Premium, int Puntos,
    int Compras, int Compras90Dias, decimal Gastado, DateTime? UltimaCompra, string? CodigoTarjeta, DateOnly? Cumpleanos);
