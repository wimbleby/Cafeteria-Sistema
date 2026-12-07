namespace BonBun.Constantes;

/// <summary>Tipos de cuenta: identidad común, perfiles distintos.</summary>
public static class TiposCuenta
{
    public const string Cliente = "CLIENTE";
    public const string Empleado = "EMPLEADO";

    public static bool EsValido(string? tipo) => tipo is Cliente or Empleado;
}

/// <summary>Códigos de los roles que crea la migración V002.</summary>
public static class RolesSistema
{
    public const string Cliente = "CLIENTE";
    public const string Mozo = "MOZO";
    public const string Cajero = "CAJERO";
    public const string Barista = "BARISTA";
    public const string Cocinero = "COCINERO";
    public const string Encargado = "ENCARGADO";
    public const string Gerente = "GERENTE";
    public const string Administrador = "ADMIN";
    public const string Superadministrador = "SUPERADMIN";
}

public static class EstadosLaborales
{
    public const string Activo = "ACTIVO";
    public const string Licencia = "LICENCIA";
    public const string Baja = "BAJA";
}

public static class ResultadosAuditoria
{
    public const string Exito = "EXITO";
    public const string Fallo = "FALLO";
    public const string Denegado = "DENEGADO";
}

/// <summary>Acciones que se registran en la auditoría.</summary>
public static class AccionesAuditoria
{
    public const string Login = "auth.login";
    public const string Logout = "auth.logout";
    public const string RefrescoReutilizado = "auth.refresco_reutilizado";
    public const string CambioPassword = "auth.cambio_password";
    public const string RegistroCliente = "auth.registro_cliente";

    public const string UsuarioCreado = "usuarios.crear";
    public const string UsuarioRolesAsignados = "usuarios.asignar_roles";
    public const string UsuarioActivado = "usuarios.activar";
    public const string UsuarioDesactivado = "usuarios.desactivar";
    public const string UsuarioPasswordRestablecida = "usuarios.restablecer_password";

    public const string RolCreado = "roles.crear";
    public const string RolActualizado = "roles.actualizar";
    public const string RolPermisosCambiados = "roles.cambiar_permisos";

    public const string CategoriaCreada = "catalogo.crear_categoria";
    public const string CategoriaActualizada = "catalogo.actualizar_categoria";
    public const string ProductoCreado = "catalogo.crear_producto";
    public const string ProductoActualizado = "catalogo.actualizar_producto";
    public const string ProductoImagen = "catalogo.imagen_producto";
    public const string GrupoComplementoCreado = "catalogo.crear_grupo";
    public const string GrupoComplementoActualizado = "catalogo.actualizar_grupo";
    public const string PreciosSucursal = "catalogo.precios_sucursal";
    public const string Disponibilidad = "catalogo.disponibilidad";

    public const string MesaCreada = "mesas.crear";
    public const string MesaActualizada = "mesas.actualizar";
    public const string PedidoCancelado = "pedidos.cancelar";
    public const string PedidoRechazado = "pedidos.rechazar";
    public const string ItemAnulado = "pedidos.anular_item";
    public const string DeliveryConfigurado = "sucursales.delivery";

    public const string InsumoCreado = "inventario.crear_insumo";
    public const string InsumoActualizado = "inventario.actualizar_insumo";
    public const string MinimoActualizado = "inventario.minimo";
    public const string Merma = "inventario.merma";
    public const string AjusteInventario = "inventario.ajuste";
    public const string ProductoDesechado = "inventario.desecho";
    public const string RecetaActualizada = "recetas.actualizar";
    public const string ProveedorCreado = "proveedores.crear";
    public const string ProveedorActualizado = "proveedores.actualizar";
    public const string OrdenCreada = "compras.crear";
    public const string OrdenActualizada = "compras.actualizar";
    public const string OrdenEnviada = "compras.enviar";
    public const string OrdenAprobada = "compras.aprobar";
    public const string OrdenRechazada = "compras.rechazar";
    public const string OrdenRecibida = "compras.recibir";
    public const string OrdenCancelada = "compras.cancelar";

    public const string ProgramaFidelizacionActualizado = "fidelizacion.programa";
    public const string RecompensaCreada = "fidelizacion.recompensa_crear";
    public const string RecompensaActualizada = "fidelizacion.recompensa_actualizar";
    public const string PremiumOtorgado = "fidelizacion.premium_otorgar";
    public const string PremiumQuitado = "fidelizacion.premium_quitar";
    public const string AjustePuntos = "fidelizacion.ajuste_puntos";
    public const string CuponAnulado = "fidelizacion.cupon_anular";
    public const string ObjetoEntregado = "fidelizacion.objeto_entregado";

    public const string CajaCreada = "caja.crear";
    public const string TurnoAbierto = "caja.abrir_turno";
    public const string TurnoCerrado = "caja.cerrar_turno";
    public const string Cobro = "caja.cobrar";
    public const string PagoAnulado = "caja.anular_pago";
    public const string MovimientoCaja = "caja.movimiento";

    public const string PromocionCreada = "promociones.crear";
    public const string PromocionActualizada = "promociones.actualizar";
    public const string PromocionActivada = "promociones.activar";
    public const string PromocionPausada = "promociones.pausar";
    public const string PromocionAplicada = "promociones.aplicar";
    public const string PromocionQuitada = "promociones.quitar";

    public const string FichaEmpleadoActualizada = "personal.ficha_actualizar";
    public const string FichaEmpleadoSaludVista = "personal.ficha_salud_ver";
    public const string DocumentoEmpleadoSubido = "personal.documento_subir";
    public const string DocumentoEmpleadoDescargado = "personal.documento_descargar";
    public const string DocumentoEmpleadoBorrado = "personal.documento_borrar";

    public const string PuestoGuardado = "personal.puesto";
    public const string DatosLaboralesActualizados = "personal.datos_laborales";
    public const string DisponibilidadActualizada = "personal.disponibilidad";
    public const string CoberturaActualizada = "personal.cobertura";
    public const string TurnoCreado = "personal.turno_crear";
    public const string TurnoModificado = "personal.turno_modificar";
    public const string TurnoCancelado = "personal.turno_cancelar";
    public const string SemanaDuplicada = "personal.semana_duplicar";
    public const string SemanaPublicada = "personal.semana_publicar";
    public const string SemanaConfirmada = "personal.semana_confirmar";
    public const string EntradaRegistrada = "personal.entrada";
    public const string SalidaRegistrada = "personal.salida";
    public const string AsistenciaManual = "personal.asistencia_manual";
    public const string AsistenciaCorregida = "personal.asistencia_corregir";
    public const string HorasExtraResueltas = "personal.extra_resolver";
    public const string IncidenciaRegistrada = "personal.incidencia";
    public const string SolicitudPersonalCreada = "personal.solicitud_crear";
    public const string SolicitudPersonalResuelta = "personal.solicitud_resolver";
    public const string SolicitudPersonalCancelada = "personal.solicitud_cancelar";

    public const string SucursalCreada = "sucursales.crear";
    public const string SucursalActualizada = "sucursales.actualizar";

    public const string PerfilActualizado = "cuenta.actualizar_perfil";
    public const string DatosExportados = "cuenta.exportar_datos";
    public const string CuentaEliminada = "cuenta.eliminar";

    public const string SistemaSuperadminCreado = "sistema.superadmin_inicial";
    public const string AccesoDenegado = "seguridad.acceso_denegado";
}

/// <summary>Claves de la tabla "configuracion".</summary>
public static class ClavesConfiguracion
{
    public const string MaxIntentosLogin = "seguridad.login.max_intentos";
    public const string MinutosBloqueo = "seguridad.login.minutos_bloqueo";
    public const string LongitudMinimaPassword = "seguridad.password.longitud_minima";
    public const string LongitudPasswordTemporal = "seguridad.password_temporal.longitud";
    public const string MinutosTokenAcceso = "seguridad.sesion.minutos_token_acceso";
    public const string DiasTokenRefresco = "seguridad.sesion.dias_token_refresco";

    public const string ToleranciaTarde = "personal.tolerancia_tarde_minutos";
    public const string DescansoEntreTurnos = "personal.descanso_entre_turnos_horas";
    public const string HorasMaximasDia = "personal.horas_maximas_dia";
    public const string HorasMaximasSemana = "personal.horas_maximas_semana";
    public const string DescansoMinimo = "personal.descanso_minimo_minutos";
    public const string EntradaAnticipada = "personal.entrada_anticipada_minutos";
}

/// <summary>Dónde se prepara un producto (define a qué comanda va en la etapa 6).</summary>
public static class Sectores
{
    public const string Barra = "BARRA";
    public const string Cocina = "COCINA";
    public const string Mostrador = "MOSTRADOR";

    public static bool EsValido(string? sector) => sector is Barra or Cocina or Mostrador;
}
