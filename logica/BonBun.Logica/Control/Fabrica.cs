namespace BonBun.Control;

/*
 * FABRICA
 * <<Responsabilidades>>
 * Crea (con "new") los objetos que necesita cada clase control: las clases de lógica
 * del negocio (ServicioX) con sus clases modelo. Cada clase control tiene su propia fábrica,
 * así todos sus objetos comparten los datos del usuario que está usando la app.
 */
public sealed class Fabrica
{
    // Atributos de instancia
    public TimeProvider Reloj { get; } = TimeProvider.System;
    public ContextoUsuario Contexto { get; }

    // Constructores
    public Fabrica()
    {
        Contexto = new ContextoUsuario(new ServicioPerfiles(new modeloUsuarios(), new modeloPerfiles()), new GeneradorTokens(Reloj));
    }

    // Consultas (cada objeto se crea la primera vez que se pide)
    private ArmadorItems? _armadorItems;
    public ArmadorItems ArmadorItems => _armadorItems ??= new ArmadorItems(new modeloCatalogo());

    private Auditor? _auditor;
    public Auditor Auditor => _auditor ??= new Auditor(new modeloAuditoria(), Contexto, Reloj);

    private HerramientasPersonal? _herramientasPersonal;
    public HerramientasPersonal HerramientasPersonal => _herramientasPersonal ??= new HerramientasPersonal(new modeloTurnos(), new modeloConfiguracion(), new modeloSucursales(), Contexto, Reloj);

    private ServicioArranque? _servicioArranque;
    public ServicioArranque ServicioArranque => _servicioArranque ??= new ServicioArranque(new UnidadDeTrabajo(), new modeloUsuarios(), new modeloPerfiles(), new modeloRoles(), new modeloSucursales(), new HasherPasswords(), new GeneradorSecretos(), ServicioPoliticas, Auditor, Reloj);

    private ServicioAsistencia? _servicioAsistencia;
    public ServicioAsistencia ServicioAsistencia => _servicioAsistencia ??= new ServicioAsistencia(new UnidadDeTrabajo(), new modeloTurnos(), HerramientasPersonal, Auditor, Contexto);

    private ServicioAuditoria? _servicioAuditoria;
    public ServicioAuditoria ServicioAuditoria => _servicioAuditoria ??= new ServicioAuditoria(new modeloAuditoria(), Contexto);

    private ServicioAutenticacion? _servicioAutenticacion;
    public ServicioAutenticacion ServicioAutenticacion => _servicioAutenticacion ??= new ServicioAutenticacion(new UnidadDeTrabajo(), new modeloUsuarios(), new modeloPerfiles(), new modeloRoles(), new modeloSesiones(), new HasherPasswords(), new GeneradorTokens(Reloj), new GeneradorSecretos(), ServicioPoliticas, ServicioPerfiles, ServicioInvitaciones, Auditor, Contexto, Reloj);

    private ServicioCaja? _servicioCaja;
    public ServicioCaja ServicioCaja => _servicioCaja ??= new ServicioCaja(new UnidadDeTrabajo(), new modeloCaja(), new modeloPedidos(), new modeloSucursales(), new modeloMesas(), ServicioPedidos, new modeloFidelizacion(), new modeloPromociones(), Auditor, Contexto, Reloj);

    private ServicioCarta? _servicioCarta;
    public ServicioCarta ServicioCarta => _servicioCarta ??= new ServicioCarta(new modeloCatalogo(), new modeloSucursales(), new modeloPerfiles(), new modeloCuentas(), Contexto);

    private ServicioCatalogo? _servicioCatalogo;
    public ServicioCatalogo ServicioCatalogo => _servicioCatalogo ??= new ServicioCatalogo(new UnidadDeTrabajo(), new modeloCatalogo(), new modeloSucursales(), Auditor, Contexto, Reloj);

    private ServicioComandas? _servicioComandas;
    public ServicioComandas ServicioComandas => _servicioComandas ??= new ServicioComandas(new UnidadDeTrabajo(), new modeloPedidos(), ServicioInventario, Contexto, Reloj);

    private ServicioCompras? _servicioCompras;
    public ServicioCompras ServicioCompras => _servicioCompras ??= new ServicioCompras(new UnidadDeTrabajo(), new modeloCompras(), new modeloInventario(), new modeloSucursales(), Auditor, Contexto, Reloj);

    private ServicioCuenta? _servicioCuenta;
    public ServicioCuenta ServicioCuenta => _servicioCuenta ??= new ServicioCuenta(new UnidadDeTrabajo(), new modeloUsuarios(), new modeloPerfiles(), new modeloCuentas(), new modeloCatalogo(), new modeloSucursales(), new modeloSesiones(), new modeloDirecciones(), new modeloPedidos(), ServicioPerfiles, new HasherPasswords(), new GeneradorSecretos(), Auditor, Contexto, Reloj);

    private ServicioDirecciones? _servicioDirecciones;
    public ServicioDirecciones ServicioDirecciones => _servicioDirecciones ??= new ServicioDirecciones(new modeloDirecciones(), new modeloPerfiles(), Contexto, Reloj);

    private ServicioFidelizacion? _servicioFidelizacion;
    public ServicioFidelizacion ServicioFidelizacion => _servicioFidelizacion ??= new ServicioFidelizacion(new UnidadDeTrabajo(), new modeloFidelizacion(), Auditor, Contexto, Reloj);

    private ServicioInventario? _servicioInventario;
    public ServicioInventario ServicioInventario => _servicioInventario ??= new ServicioInventario(new UnidadDeTrabajo(), new modeloInventario(), new modeloSucursales(), new modeloPedidos(), Auditor, Contexto, Reloj);

    private ServicioInvitaciones? _servicioInvitaciones;
    public ServicioInvitaciones ServicioInvitaciones => _servicioInvitaciones ??= new ServicioInvitaciones(new UnidadDeTrabajo(), new modeloInvitaciones(), new modeloPerfiles(), ServicioFidelizacion, Auditor, Contexto, Reloj);

    private ServicioJornada? _servicioJornada;
    public ServicioJornada ServicioJornada => _servicioJornada ??= new ServicioJornada(new UnidadDeTrabajo(), new modeloTurnos(), HerramientasPersonal, Auditor, Contexto);

    private ServicioMesas? _servicioMesas;
    public ServicioMesas ServicioMesas => _servicioMesas ??= new ServicioMesas(new UnidadDeTrabajo(), new modeloMesas(), new modeloPedidos(), new modeloSucursales(), Auditor, Contexto, Reloj);

    private ServicioPedidos? _servicioPedidos;
    public ServicioPedidos ServicioPedidos => _servicioPedidos ??= new ServicioPedidos(new UnidadDeTrabajo(), new modeloPedidos(), new modeloMesas(), new modeloSucursales(), new modeloUsuarios(), new modeloPerfiles(), new modeloDirecciones(), new modeloCaja(), ServicioInventario, ServicioFidelizacion, ServicioPromociones, ArmadorItems, Auditor, Contexto, Reloj);

    private ServicioPerfiles? _servicioPerfiles;
    public ServicioPerfiles ServicioPerfiles => _servicioPerfiles ??= new ServicioPerfiles(new modeloUsuarios(), new modeloPerfiles());

    private ServicioPersonal? _servicioPersonal;
    public ServicioPersonal ServicioPersonal => _servicioPersonal ??= new ServicioPersonal(new UnidadDeTrabajo(), new modeloPersonal(), new modeloPerfiles(), new modeloUsuarios(), new modeloRoles(), Auditor, Contexto, Reloj);

    private ServicioPoliticas? _servicioPoliticas;
    public ServicioPoliticas ServicioPoliticas => _servicioPoliticas ??= new ServicioPoliticas(new modeloConfiguracion());

    private ServicioPromociones? _servicioPromociones;
    public ServicioPromociones ServicioPromociones => _servicioPromociones ??= new ServicioPromociones(new UnidadDeTrabajo(), new modeloPromociones(), new modeloSucursales(), new modeloCatalogo(), ServicioFidelizacion, Auditor, Contexto, Reloj);

    private ServicioReportes? _servicioReportes;
    public ServicioReportes ServicioReportes => _servicioReportes ??= new ServicioReportes(new modeloReportes(), new modeloSucursales(), new modeloInventario(), new modeloCatalogo(), Contexto, Reloj);

    private ServicioRoles? _servicioRoles;
    public ServicioRoles ServicioRoles => _servicioRoles ??= new ServicioRoles(new UnidadDeTrabajo(), new modeloRoles(), Auditor, Contexto, Reloj);

    private ServicioSucursales? _servicioSucursales;
    public ServicioSucursales ServicioSucursales => _servicioSucursales ??= new ServicioSucursales(new UnidadDeTrabajo(), new modeloSucursales(), new modeloCaja(), Auditor, Contexto, Reloj);

    private ServicioTurnos? _servicioTurnos;
    public ServicioTurnos ServicioTurnos => _servicioTurnos ??= new ServicioTurnos(new UnidadDeTrabajo(), new modeloTurnos(), HerramientasPersonal, Auditor, Contexto);

    private ServicioUsuarios? _servicioUsuarios;
    public ServicioUsuarios ServicioUsuarios => _servicioUsuarios ??= new ServicioUsuarios(new UnidadDeTrabajo(), new modeloUsuarios(), new modeloPerfiles(), new modeloRoles(), new modeloSucursales(), new modeloSesiones(), new HasherPasswords(), new GeneradorSecretos(), ServicioPoliticas, ServicioPerfiles, ServicioPersonal, new modeloTurnos(), new modeloListadosUsuarios(), Auditor, Contexto, Reloj);
}
