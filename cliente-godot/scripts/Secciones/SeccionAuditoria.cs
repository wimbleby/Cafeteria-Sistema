using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>Consulta del registro de auditoría con filtros y paginación.</summary>
public partial class SeccionAuditoria : VBoxContainer
{
    private const int TamanoPagina = 25;

    /// <summary>Filtros de acción: el servidor busca por prefijo ("usuarios." = todo lo de usuarios).</summary>
    private static readonly (string Texto, string? Accion)[] Acciones =
    [
        ("Todas las acciones", null),
        ("Inicios de sesión", "auth.login"),
        ("Todo lo de sesiones y contraseñas", "auth."),
        ("Todo lo de usuarios", "usuarios."),
        ("Todo lo de roles", "roles."),
        ("Altas de empleados", "usuarios.crear"),
        ("Desactivaciones", "usuarios.desactivar"),
        ("Contraseñas restablecidas", "usuarios.restablecer_password"),
    ];

    private static readonly Dictionary<string, string> NombresAccion = new()
    {
        ["auth.login"] = "Inicio de sesión",
        ["auth.logout"] = "Cierre de sesión",
        ["auth.refresco_reutilizado"] = "Sesión reutilizada (posible robo)",
        ["auth.cambio_password"] = "Cambio de contraseña",
        ["auth.registro_cliente"] = "Registro de cliente",
        ["usuarios.crear"] = "Alta de empleado",
        ["usuarios.asignar_roles"] = "Cambio de roles",
        ["usuarios.activar"] = "Cuenta activada",
        ["usuarios.desactivar"] = "Cuenta desactivada",
        ["usuarios.restablecer_password"] = "Contraseña restablecida",
        ["roles.crear"] = "Rol creado",
        ["roles.actualizar"] = "Rol modificado",
        ["roles.cambiar_permisos"] = "Permisos de rol modificados",
        ["sistema.superadmin_inicial"] = "Superadministrador inicial",
        ["catalogo.crear_categoria"] = "Categoría creada",
        ["catalogo.actualizar_categoria"] = "Categoría modificada",
        ["catalogo.crear_producto"] = "Producto creado",
        ["catalogo.actualizar_producto"] = "Producto modificado",
        ["catalogo.imagen_producto"] = "Foto de producto",
        ["catalogo.crear_grupo"] = "Grupo de opciones creado",
        ["catalogo.actualizar_grupo"] = "Grupo de opciones modificado",
        ["catalogo.precios_sucursal"] = "Precios de sucursal",
        ["catalogo.disponibilidad"] = "Disponibilidad de producto",
        ["mesas.crear"] = "Mesa creada",
        ["mesas.actualizar"] = "Mesa modificada",
        ["pedidos.cancelar"] = "Pedido cancelado",
        ["pedidos.rechazar"] = "Pedido rechazado",
        ["pedidos.anular_item"] = "Producto anulado del pedido",
        ["sucursales.delivery"] = "Delivery configurado",
        ["inventario.crear_insumo"] = "Insumo creado",
        ["inventario.actualizar_insumo"] = "Insumo modificado",
        ["inventario.minimo"] = "Mínimo de stock",
        ["inventario.merma"] = "Merma",
        ["inventario.ajuste"] = "Conteo de stock",
        ["inventario.desecho"] = "Producto desechado",
        ["recetas.actualizar"] = "Receta modificada",
        ["proveedores.crear"] = "Proveedor creado",
        ["proveedores.actualizar"] = "Proveedor modificado",
        ["compras.crear"] = "Orden de compra creada",
        ["compras.actualizar"] = "Orden de compra modificada",
        ["compras.enviar"] = "Orden enviada a aprobación",
        ["compras.aprobar"] = "Orden de compra aprobada",
        ["compras.rechazar"] = "Orden de compra rechazada",
        ["compras.recibir"] = "Mercadería recibida",
        ["compras.cancelar"] = "Orden de compra cancelada",
        ["fidelizacion.programa"] = "Reglas de puntos modificadas",
        ["fidelizacion.recompensa_crear"] = "Recompensa creada",
        ["fidelizacion.recompensa_actualizar"] = "Recompensa modificada",
        ["fidelizacion.premium_otorgar"] = "Premium otorgado",
        ["fidelizacion.premium_quitar"] = "Premium quitado",
        ["fidelizacion.ajuste_puntos"] = "Ajuste de puntos",
        ["fidelizacion.cupon_anular"] = "Cupón anulado",
        ["fidelizacion.objeto_entregado"] = "Objeto canjeado entregado",
        ["caja.crear"] = "Caja creada",
        ["caja.abrir_turno"] = "Caja abierta",
        ["caja.cerrar_turno"] = "Caja cerrada (arqueo)",
        ["caja.cobrar"] = "Cobro",
        ["caja.anular_pago"] = "Pago anulado",
        ["caja.movimiento"] = "Ingreso o egreso de efectivo",
        ["sucursales.crear"] = "Sucursal creada",
        ["sucursales.actualizar"] = "Sucursal modificada",
        ["cuenta.actualizar_perfil"] = "Perfil actualizado",
        ["cuenta.exportar_datos"] = "Datos personales exportados",
        ["cuenta.eliminar"] = "Cuenta eliminada",
    };

    private OptionButton _accion = null!, _resultado = null!;
    private VBoxContainer _filas = null!;
    private Label _resultados = null!, _etiquetaPagina = null!;
    private Button _anterior = null!, _siguiente = null!;
    private int _pagina = 1, _consulta;

    public override void _Ready()
    {
        _accion = GetNode<OptionButton>("%Accion");
        _resultado = GetNode<OptionButton>("%Resultado");
        _filas = GetNode<VBoxContainer>("%Filas");
        _resultados = GetNode<Label>("%Resultados");
        _etiquetaPagina = GetNode<Label>("%EtiquetaPagina");
        _anterior = GetNode<Button>("%Anterior");
        _siguiente = GetNode<Button>("%Siguiente");

        for (var i = 0; i < Acciones.Length; i++) _accion.AddItem(Acciones[i].Texto, i);
        _resultado.AddItem("Cualquier resultado", 0);
        _resultado.AddItem("Exitosas", 1);
        _resultado.AddItem("Fallidas", 2);
        _resultado.AddItem("Denegadas", 3);

        _accion.ItemSelected += _ => Recargar(1);
        _resultado.ItemSelected += _ => Recargar(1);
        GetNode<Button>("%Actualizar").Pressed += () => Recargar(_pagina);
        _anterior.Pressed += () => Recargar(_pagina - 1);
        _siguiente.Pressed += () => Recargar(_pagina + 1);
        Recargar(1);
    }

    private async void Recargar(int pagina) => await CargarAsync(Math.Max(1, pagina));

    private async Task CargarAsync(int pagina)
    {
        var consulta = ++_consulta;
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());

        var accion = Acciones[_accion.GetSelectedId()].Accion;
        var resultado = _resultado.GetSelectedId() switch { 1 => "EXITO", 2 => "FALLO", 3 => "DENEGADO", _ => null };

        var r = await new controlAuditoria().listar(accion, resultado, null, null, null, pagina, TamanoPagina);
        if (consulta != _consulta || !IsInsideTree()) return;
        Ui.Limpiar(_filas);
        if (!r.Exito)
        {
            _filas.AddChild(Ui.Texto(r.Error!.Mensaje, "TextoError", true));
            return;
        }
        var datos = r.Valor!;
        _pagina = datos.Pagina;
        _resultados.Text = datos.Total == 1 ? "1 registro" : $"{datos.Total} registros";
        var total = Math.Max(1, datos.TotalPaginas);
        _etiquetaPagina.Text = $"Página {datos.Pagina} de {total}";
        _anterior.Disabled = datos.Pagina <= 1;
        _siguiente.Disabled = datos.Pagina >= total;
        GetNode<Control>("%Paginacion").Visible = total > 1;

        if (datos.Elementos.Count == 0)
        {
            _filas.AddChild(Ui.Texto("No hay registros con esos filtros.", "Subtitulo"));
            return;
        }
        foreach (var e in datos.Elementos) _filas.AddChild(CrearFila(e));
    }

    private static Control CrearFila(RegistroAuditoriaDto e)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
        var fila = Ui.Fila(16);
        panel.AddChild(fila);

        var fecha = Ui.Texto(Ui.Fecha(e.OcurridoEn), "TextoSecundario");
        fecha.CustomMinimumSize = new Vector2(132, 0);
        fila.AddChild(fecha);

        var datos = Ui.Columna(2);
        datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        datos.AddChild(Ui.Texto(NombresAccion.GetValueOrDefault(e.Accion, e.Accion), "Subtitulo"));
        var quien = e.UsuarioNombre ?? "Sin usuario identificado";
        if (e.Ip is not null) quien += $"   IP {e.Ip}";
        datos.AddChild(Ui.Texto(quien, "TextoSecundario", true));
        if (!string.IsNullOrWhiteSpace(e.Motivo)) datos.AddChild(Ui.Texto(e.Motivo, "", true));
        fila.AddChild(datos);

        var (texto, variacion) = e.Resultado switch
        {
            "EXITO" => ("Exitosa", "Insignia"),
            "FALLO" => ("Fallida", "InsigniaApagada"),
            _ => ("Denegada", "InsigniaError"),
        };
        fila.AddChild(Ui.Insignia(texto, variacion));
        if (!string.IsNullOrWhiteSpace(e.Detalle)) panel.TooltipText = e.Detalle;
        return panel;
    }
}
