using System.Collections.Generic;
using System.Linq;

namespace BonBunCoffee.Nucleo;

/// <summary>
/// Una entrada del menú. Si <see cref="Escena"/> es null, la sección todavía
/// no está construida y se muestra como pendiente (con su etapa del plan).
/// Se ve si el usuario tiene al menos uno de los permisos (o ninguno es requerido) y,
/// cuando corresponde, si su cuenta es del tipo indicado (los espacios de clientes).
/// </summary>
public sealed record ItemMenu(
    string Id,
    string Grupo,
    string Titulo,
    string? Escena,
    string[] Permisos,
    int? Etapa = null,
    string Descripcion = "",
    string? SoloTipoCuenta = null)
{
    public bool Pendiente => Escena is null;

    public bool VisiblePara(Sesion sesion) =>
        !(sesion.EnMuestra && Id == "pedidos") // en la muestra sin conexión no se hacen pedidos
        && (SoloTipoCuenta is null || sesion.Perfil?.TipoCuenta == SoloTipoCuenta)
        && (Permisos.Length == 0 || sesion.TieneAlguno(Permisos));
}

/// <summary>
/// Menú de la aplicación, separado por espacios de trabajo (cliente, salón,
/// barra, cocina, caja, gestión y administración). Agregar un módulo nuevo
/// es agregar una línea acá y su escena.
/// </summary>
public static class MenuPrincipal
{
    public const string SeccionPendiente = "res://escenas/secciones/SeccionPendiente.tscn";

    public static readonly IReadOnlyList<ItemMenu> Items =
    [
        new("inicio", "General", "Inicio", "res://escenas/secciones/SeccionBienvenida.tscn", [], Descripcion: "Tu resumen del día"),
        new("carta", "General", "Carta", "res://escenas/secciones/SeccionCarta.tscn", ["catalogo.ver"], Descripcion: "Productos, precios y fotos de cada sucursal"),
        new("mi-cuenta", "General", "Mi cuenta", "res://escenas/secciones/SeccionMiCuenta.tscn", ["perfil.propio"], Descripcion: "Tus datos, direcciones y preferencias"),

        new("pedidos", "Clientes", "Mis pedidos", "res://escenas/secciones/SeccionMisPedidos.tscn", ["pedidos.propios"], SoloTipoCuenta: "CLIENTE", Descripcion: "Seguí tus pedidos y repetí los de siempre"),
        new("puntos", "Clientes", "Mis puntos", "res://escenas/secciones/SeccionMisPuntos.tscn", ["fidelizacion.propia"], SoloTipoCuenta: "CLIENTE", Descripcion: "Tus puntos, tu nivel y tus beneficios"),

        new("mi-jornada", "Mi trabajo", "Mi jornada", "res://escenas/secciones/SeccionMiJornada.tscn", ["jornada.propia"], SoloTipoCuenta: "EMPLEADO", Descripcion: "Fichá la entrada y la salida, y mirá tus turnos"),

        new("salon", "Salón", "Mesas", "res://escenas/secciones/SeccionSalon.tscn", ["pedidos.crear", "mesas.ver"], Descripcion: "Las mesas del salón y sus pedidos"),
        new("tablero", "Salón", "Pedidos", "res://escenas/secciones/SeccionPedidos.tscn", ["pedidos.ver"], Descripcion: "Todos los pedidos del día y en qué estado están"),
        new("barra", "Barra", "Comandas de barra", "res://escenas/secciones/SeccionComandasBarra.tscn", ["comandas.barra"], Descripcion: "Lo que hay que preparar en la barra"),
        new("cocina", "Cocina", "Comandas de cocina", "res://escenas/secciones/SeccionComandasCocina.tscn", ["comandas.cocina"], Descripcion: "Lo que hay que preparar en la cocina"),
        new("caja", "Caja", "Caja y cobros", "res://escenas/secciones/SeccionCaja.tscn", ["caja.operar", "caja.supervisar"], Descripcion: "Abrí la caja, cobrá y cerrá con el arqueo"),

        new("catalogo", "Gestión", "Catálogo", "res://escenas/secciones/SeccionCatalogo.tscn", ["catalogo.gestionar", "precios.gestionar"], Descripcion: "Productos, tamaños, complementos y precios"),
        new("inventario", "Gestión", "Inventario", "res://escenas/secciones/SeccionInventario.tscn", ["inventario.ver"], Descripcion: "Stock de insumos y recetas"),
        new("compras", "Gestión", "Compras y proveedores", "res://escenas/secciones/SeccionCompras.tscn",
            ["compras.gestionar", "proveedores.gestionar", "compras.aprobar"], Descripcion: "Proveedores, órdenes de compra y recepción"),
        new("fidelizacion", "Gestión", "Fidelización", "res://escenas/secciones/SeccionFidelizacion.tscn",
            ["fidelizacion.gestionar", "fidelizacion.atender", "fidelizacion.premium"], Descripcion: "Puntos, niveles y clientes VIP"),
        new("promociones", "Gestión", "Promociones", "res://escenas/secciones/SeccionPromociones.tscn", ["promociones.gestionar"], Descripcion: "Descuentos, combos y cupones"),
        new("personal", "Gestión", "Personal", "res://escenas/secciones/SeccionPersonal.tscn", ["turnos.gestionar", "asistencia.revisar", "empleados.gestionar"], Descripcion: "Turnos, asistencia y legajos"),
        new("reportes", "Gestión", "Reportes", "res://escenas/secciones/SeccionReportes.tscn", ["reportes.sucursal", "reportes.global"], Descripcion: "Ventas, productos y desempeño"),

        new("usuarios", "Administración", "Usuarios", "res://escenas/secciones/SeccionUsuarios.tscn", ["usuarios.ver"], Descripcion: "Clientes y empleados: altas y accesos"),
        new("sucursales", "Administración", "Sucursales", "res://escenas/secciones/SeccionSucursales.tscn", ["sucursales.ver"], Descripcion: "Locales, horarios y delivery"),
        new("roles", "Administración", "Roles y permisos", "res://escenas/secciones/SeccionRoles.tscn", ["roles.ver"], Descripcion: "Qué puede hacer cada rol"),
        new("auditoria", "Administración", "Auditoría", "res://escenas/secciones/SeccionAuditoria.tscn", ["auditoria.ver"], Descripcion: "Registro de las acciones importantes"),
    ];

    public static IEnumerable<IGrouping<string, ItemMenu>> VisiblesPara(Sesion sesion) =>
        Items.Where(i => i.VisiblePara(sesion)).GroupBy(i => i.Grupo);

    public static ItemMenu? Buscar(string id) => Items.FirstOrDefault(i => i.Id == id);

    /// <summary>Color de cada espacio de trabajo (íconos y títulos del inicio), en modo claro u oscuro.</summary>
    public static Godot.Color ColorDeGrupo(string grupo)
    {
        var (claro, oscuro) = grupo switch
        {
            "Clientes" => ("#B8527A", "#E89AB6"),
            "Mi trabajo" => ("#3E7C8C", "#86C3D1"),
            "Salón" => ("#B0603A", "#E6A07E"),
            "Barra" => ("#7A5537", "#C9A27F"),
            "Cocina" => ("#A0702A", "#E1B66E"),
            "Caja" => ("#2F7A57", "#7FC9A2"),
            "Gestión" => ("#4F5FA0", "#9AA8E0"),
            "Administración" => ("#5E595C", "#B5ACB2"),
            _ => ("#9E4F80", "#D79BC0"),
        };
        return new Godot.Color(Apariencia.Oscuro ? oscuro : claro);
    }
}
