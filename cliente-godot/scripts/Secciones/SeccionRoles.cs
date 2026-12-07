using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Roles y permisos: lista de roles a la izquierda y detalle editable a la
/// derecha (o uno debajo del otro en pantallas angostas).
/// </summary>
public partial class SeccionRoles : VBoxContainer
{
    private static readonly Dictionary<string, string> NombresModulo = new()
    {
        ["perfil"] = "Perfil", ["usuarios"] = "Usuarios", ["roles"] = "Roles", ["auditoria"] = "Auditoría",
        ["sucursales"] = "Sucursales", ["configuracion"] = "Configuración", ["catalogo"] = "Catálogo",
        ["pedidos"] = "Pedidos", ["mesas"] = "Mesas", ["preparacion"] = "Barra y cocina", ["caja"] = "Caja",
        ["inventario"] = "Inventario", ["recetas"] = "Recetas", ["compras"] = "Compras y proveedores",
        ["fidelizacion"] = "Fidelización", ["promociones"] = "Promociones", ["empleados"] = "Empleados",
        ["reportes"] = "Reportes",
    };

    private BoxContainer _division = null!;
    private PanelContainer _panelLista = null!;
    private VBoxContainer _lista = null!, _detalle = null!;
    private IReadOnlyList<RolDto> _roles = [];
    private IReadOnlyList<PermisoDto> _permisos = [];
    private long? _seleccionado;
    private readonly Dictionary<long, Button> _botonesRol = new();

    public override void _Ready()
    {
        _division = GetNode<BoxContainer>("%Division");
        _panelLista = GetNode<PanelContainer>("%PanelLista");
        _lista = GetNode<VBoxContainer>("%ListaRoles");
        _detalle = GetNode<VBoxContainer>("%Detalle");
        var nuevo = GetNode<Button>("%NuevoRol");
        nuevo.Visible = Sesion.Instancia.Tiene("roles.gestionar");
        nuevo.Pressed += AbrirNuevoRol;
        Resized += AjustarDisposicion;
        AjustarDisposicion();
        _ = CargarAsync();
    }

    private void AjustarDisposicion()
    {
        var angosto = Size.X < 820;
        _division.Vertical = angosto;
        _panelLista.CustomMinimumSize = angosto ? new Vector2(0, 220) : new Vector2(280, 0);
    }

    private async Task CargarAsync()
    {
        Ui.Limpiar(_lista);
        _lista.AddChild(new Cargando());
        var roles = await new controlRoles().listar();
        var permisos = await new controlRoles().listarPermisos();
        if (!IsInsideTree()) return;
        Ui.Limpiar(_lista);
        if (!roles.Exito || !permisos.Exito)
        {
            _lista.AddChild(Ui.Texto((roles.Error ?? permisos.Error)!.Mensaje, "TextoError", true));
            return;
        }
        _roles = roles.Valor!;
        _permisos = permisos.Valor!;

        _botonesRol.Clear();
        var grupo = new ButtonGroup();
        foreach (var tipo in new[] { "EMPLEADO", "CLIENTE" })
        {
            _lista.AddChild(Ui.Texto(tipo == "EMPLEADO" ? "Equipo" : "Clientes", "EtiquetaCampo"));
            foreach (var rol in _roles.Where(r => r.TipoCuenta == tipo))
            {
                var id = rol.Id;
                var boton = new Button
                {
                    Text = rol.Activo ? rol.Nombre : rol.Nombre + " (inactivo)",
                    ThemeTypeVariation = "OpcionLista",
                    ToggleMode = true,
                    ButtonGroup = grupo,
                    Alignment = HorizontalAlignment.Left,
                    TooltipText = rol.CantidadUsuarios == 1 ? "1 cuenta activa" : $"{rol.CantidadUsuarios} cuentas activas",
                    ButtonPressed = id == _seleccionado,
                };
                boton.Pressed += () => Seleccionar(id);
                _botonesRol[id] = boton;
                _lista.AddChild(boton);
            }
        }
        if (_seleccionado is null || _roles.All(r => r.Id != _seleccionado))
            _seleccionado = (_roles.FirstOrDefault(r => r.TipoCuenta == "EMPLEADO") ?? _roles.FirstOrDefault())?.Id;
        if (_seleccionado is { } elegido) Seleccionar(elegido);
    }

    private void Seleccionar(long id)
    {
        _seleccionado = id;
        foreach (var (idRol, boton) in _botonesRol) boton.SetPressedNoSignal(idRol == id);
        MostrarDetalle(_roles.First(r => r.Id == id));
    }

    private void MostrarDetalle(RolDto rol)
    {
        Ui.Limpiar(_detalle);
        var editable = rol.EditablePorMi;

        var insignias = Ui.Fila(6, Ui.Insignia(rol.TipoCuenta == "EMPLEADO" ? "Equipo" : "Clientes"));
        if (rol.EsSistema) insignias.AddChild(Ui.Insignia("Del sistema", "InsigniaApagada"));
        if (!rol.Activo) insignias.AddChild(Ui.Insignia("Inactivo", "InsigniaError"));
        insignias.AddChild(Ui.Texto(rol.CantidadUsuarios == 1 ? "1 cuenta activa" : $"{rol.CantidadUsuarios} cuentas activas", "TextoSecundario"));
        _detalle.AddChild(Ui.Columna(6, Ui.Texto(rol.Nombre, "Titulo"), Ui.Texto("Código: " + rol.Codigo, "TextoSecundario"), insignias));

        if (!editable)
            _detalle.AddChild(Ui.Texto(rol.Codigo == "SUPERADMIN"
                ? "El superadministrador tiene siempre todos sus permisos y no se puede modificar."
                : "Solo lectura: este rol tiene permisos que vos no tenés, o no tenés permiso para gestionar roles.", "TextoSecundario", true));

        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre visible");
        nombre.Text = rol.Nombre;
        nombre.Editable = editable;
        var (cDesc, descripcion, eDesc) = Ui.Campo("Descripción");
        descripcion.Text = rol.Descripcion ?? "";
        descripcion.Editable = editable;
        _detalle.AddChild(cNombre);
        _detalle.AddChild(cDesc);
        var activo = new CheckBox { Text = "Rol activo", ButtonPressed = rol.Activo, Disabled = !editable || rol.EsSistema };
        if (rol.EsSistema) activo.TooltipText = "Los roles del sistema no se pueden desactivar.";
        _detalle.AddChild(activo);

        _detalle.AddChild(Ui.Texto("Permisos", "Subtitulo"));
        var casillas = new List<(CheckBox Casilla, string Codigo)>();
        foreach (var modulo in _permisos.GroupBy(p => p.Modulo))
        {
            var grupo = new HFlowContainer();
            grupo.AddThemeConstantOverride("h_separation", 18);
            foreach (var p in modulo)
            {
                var propio = Sesion.Instancia.Tiene(p.Codigo);
                var casilla = new CheckBox
                {
                    Text = p.Nombre,
                    ButtonPressed = rol.Permisos.Contains(p.Codigo),
                    Disabled = !editable || !propio,
                    TooltipText = (p.Descripcion ?? "") + (editable && !propio ? "\nNo podés dar ni quitar un permiso que vos no tenés." : ""),
                };
                grupo.AddChild(casilla);
                casillas.Add((casilla, p.Codigo));
            }
            _detalle.AddChild(Ui.Columna(4, Ui.Texto(NombresModulo.GetValueOrDefault(modulo.Key, modulo.Key), "EtiquetaCampo"), grupo));
        }

        if (!editable) return;
        var aviso = new PanelContainer { ThemeTypeVariation = "AvisoError", Visible = false };
        var textoAviso = Ui.Texto("", "TextoError", true);
        aviso.AddChild(textoAviso);
        _detalle.AddChild(aviso);
        var formulario = new Formulario(textoAviso, aviso).Agregar("nombre", nombre, eNombre).Agregar("descripcion", descripcion, eDesc);

        Button? guardar = null;
        guardar = Ui.Boton("Guardar cambios", async () =>
        {
            formulario.Limpiar();
            guardar!.Disabled = true;
            var elegidos = casillas.Where(c => c.Casilla.ButtonPressed).Select(c => c.Codigo).OrderBy(c => c).ToList();
            var huboCambios = false;
            if (nombre.Text.Trim() != rol.Nombre || descripcion.Text.Trim() != (rol.Descripcion ?? "") || activo.ButtonPressed != rol.Activo)
            {
                var r = await new controlRoles().actualizar(rol.Id, new PeticionActualizarRol(Nombre: nombre.Text.Trim(), Descripcion: descripcion.Text.Trim(), Activo: activo.ButtonPressed));
                if (!r.Exito) { formulario.Mostrar(r.Error!); guardar.Disabled = false; return; }
                huboCambios = true;
            }
            if (!elegidos.SequenceEqual(rol.Permisos.OrderBy(c => c)))
            {
                var r = await new controlRoles().cambiarPermisos(rol.Id, new PeticionPermisosRol(Permisos: elegidos));
                if (!r.Exito) { formulario.Mostrar(r.Error!); guardar.Disabled = false; return; }
                huboCambios = true;
            }
            if (!IsInsideTree()) return;
            Navegacion.Instancia.MostrarAviso(huboCambios ? "Rol actualizado." : "No había cambios para guardar.",
                huboCambios ? TipoAviso.Exito : TipoAviso.Informacion);
            await CargarAsync();
            // Si cambiaron mis propios permisos, el menú se actualiza.
            await Sesion.Instancia.RecargarPerfilAsync();
        });
        guardar.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _detalle.AddChild(guardar);
    }

    private void AbrirNuevoRol()
    {
        var (cCodigo, codigo, eCodigo) = Ui.Campo("Código", "BARISTA_SENIOR");
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre visible", "Barista sénior");
        var (cDesc, descripcion, eDesc) = Ui.Campo("Descripción (opcional)");
        var tipo = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        tipo.AddItem("Para el equipo (empleados)", 0);
        tipo.AddItem("Para clientes", 1);
        var eTipo = Ui.Texto("", "TextoError", true);
        eTipo.Visible = false;
        codigo.TextChanged += t =>
        {
            var limpio = new string(t.ToUpperInvariant().Select(c => c == ' ' ? '_' : c).ToArray());
            if (limpio != t) { var pos = codigo.CaretColumn; codigo.Text = limpio; codigo.CaretColumn = pos; }
        };

        var modal = Modal.Abrir("Nuevo rol", Ui.Columna(12, cCodigo,
            Ui.Texto("Mayúsculas, números y guion bajo. No se puede cambiar después.", "TextoSecundario", true),
            cNombre, cDesc, Ui.Columna(6, Ui.Texto("Tipo de cuenta", "EtiquetaCampo"), tipo, eTipo),
            Ui.Texto("El rol se crea sin permisos; después los elegís en el detalle.", "TextoSecundario", true)), 500);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("codigo", codigo, eCodigo).Agregar("nombre", nombre, eNombre)
            .Agregar("descripcion", descripcion, eDesc).Agregar("tipoCuenta", tipo, eTipo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Crear rol", async () =>
        {
            formulario.Limpiar();
            var r = await new controlRoles().crear(new PeticionCrearRol(Codigo: codigo.Text.Trim(), Nombre: nombre.Text.Trim(), Descripcion: string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim(), TipoCuenta: tipo.GetSelectedId() == 0 ? "EMPLEADO" : "CLIENTE", Permisos: new string[0]));
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso($"Rol \"{r.Valor!.Nombre}\" creado. Ahora elegí sus permisos.", TipoAviso.Exito);
            _seleccionado = r.Valor.Id;
            await CargarAsync();
        });
    }
}
