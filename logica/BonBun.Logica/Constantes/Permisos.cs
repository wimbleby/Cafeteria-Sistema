namespace BonBun.Constantes;

/// <summary>
/// Códigos de permiso que el código verifica. Deben coincidir con la tabla
/// "permiso" (migración V002). Los roles se arman con estos permisos desde
/// la aplicación, sin tocar código.
/// </summary>
public static class Permisos
{
    public const string PerfilPropio = "perfil.propio";

    public const string UsuariosVer = "usuarios.ver";
    public const string UsuariosCrear = "usuarios.crear";
    public const string UsuariosEditar = "usuarios.editar";
    public const string UsuariosActivar = "usuarios.activar";
    public const string UsuariosRestablecerPassword = "usuarios.restablecer_password";

    public const string RolesVer = "roles.ver";
    public const string RolesGestionar = "roles.gestionar";

    public const string AuditoriaVer = "auditoria.ver";

    public const string SucursalesVer = "sucursales.ver";
    public const string SucursalesGestionar = "sucursales.gestionar";
    public const string SucursalesTodas = "sucursales.todas";

    public const string CatalogoVer = "catalogo.ver";
    public const string CatalogoGestionar = "catalogo.gestionar";
    public const string PreciosGestionar = "precios.gestionar";
    public const string CatalogoDisponibilidad = "catalogo.disponibilidad";

    public const string PedidosPropios = "pedidos.propios";
    public const string PedidosCrear = "pedidos.crear";
    public const string PedidosVer = "pedidos.ver";
    public const string PedidosGestionar = "pedidos.gestionar";
    public const string PedidosCancelar = "pedidos.cancelar";
    public const string CajaOperar = "caja.operar";
    public const string CajaSupervisar = "caja.supervisar";
    public const string ComandasBarra = "comandas.barra";
    public const string ComandasCocina = "comandas.cocina";
    public const string MesasVer = "mesas.ver";
    public const string MesasGestionar = "mesas.gestionar";

    public const string InventarioVer = "inventario.ver";
    public const string InventarioGestionar = "inventario.gestionar";
    public const string InventarioAjustar = "inventario.ajustar";
    public const string RecetasVer = "recetas.ver";
    public const string RecetasGestionar = "recetas.gestionar";
    public const string ProveedoresGestionar = "proveedores.gestionar";
    public const string ComprasGestionar = "compras.gestionar";
    public const string ComprasAprobar = "compras.aprobar";

    public const string FidelizacionPropia = "fidelizacion.propia";
    public const string FidelizacionAtender = "fidelizacion.atender";
    public const string FidelizacionPremium = "fidelizacion.premium";
    public const string FidelizacionGestionar = "fidelizacion.gestionar";

    public const string PromocionesGestionar = "promociones.gestionar";
    public const string PromocionesAplicar = "promociones.aplicar";
    public const string EmpleadosGestionar = "empleados.gestionar";
    public const string TurnosGestionar = "turnos.gestionar";
    public const string AsistenciaRevisar = "asistencia.revisar";
    public const string JornadaPropia = "jornada.propia";
    public const string PersonalCostos = "personal.costos";
    public const string PersonalDatosSensibles = "personal.datos_sensibles";
    public const string ReportesSucursal = "reportes.sucursal";
    public const string ReportesGlobal = "reportes.global";

    public const string ConfiguracionVer = "configuracion.ver";
    public const string ConfiguracionGestionar = "configuracion.gestionar";
}
