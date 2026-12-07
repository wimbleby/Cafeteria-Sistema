using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Administración de usuarios: búsqueda, filtros, alta de empleados,
/// roles, activación y restablecimiento de contraseñas. Los botones se
/// muestran según los permisos, pero quien decide es siempre el servidor.
/// </summary>
public partial class SeccionUsuarios : VBoxContainer
{
    private const int TamanoPagina = 20;

    private LineEdit _busqueda = null!;
    private OptionButton _tipo = null!, _estado = null!;
    private OptionButton _puesto = null!, _rol = null!, _segmento = null!, _orden = null!;
    private Button _nuevo = null!;
    private VBoxContainer _filas = null!;
    private Label _resultados = null!, _etiquetaPagina = null!;
    private Button _anterior = null!, _siguiente = null!;
    private Timer _espera = null!;
    private int _pagina = 1, _totalPaginas = 1, _consulta;
    private bool _clientes;
    private IReadOnlyList<PuestoDto> _puestos = [];
    private IReadOnlyList<RolDto> _roles = [];

    private static readonly (string Codigo, string Nombre)[] OrdenesEmpleados =
        [("NOMBRE", "Ordenar por nombre"), ("ANTIGUEDAD", "Más antigüedad"), ("RECIENTES", "Ingreso más reciente"),
         ("HORAS", "Más horas (últimos 30 días)"), ("LEGAJO", "Por legajo")];
    private static readonly (string Codigo, string Nombre)[] OrdenesClientes =
        [("COMPRAS", "Más compras"), ("GASTO", "Mayor gasto"), ("PUNTOS", "Más puntos"), ("ULTIMA_COMPRA", "Compra más reciente"),
         ("RECIENTES", "Registro más nuevo"), ("ANTIGUOS", "Clientes más antiguos"), ("NOMBRE", "Ordenar por nombre")];
    private static readonly (string Codigo, string Nombre)[] Segmentos =
        [("TODOS", "Todos los clientes"), ("PREMIUM", "VIP (premium)"), ("RECURRENTES", "Recurrentes (3+ compras en 90 días)"),
         ("NUEVOS", "Nuevos (últimos 30 días)"), ("INACTIVOS", "Sin compras en 90 días"), ("SIN_COMPRAS", "Nunca compraron"),
         ("CUMPLEANOS", "Cumplen años este mes")];

    public override void _Ready()
    {
        _busqueda = GetNode<LineEdit>("%Busqueda");
        _tipo = GetNode<OptionButton>("%Tipo");
        _estado = GetNode<OptionButton>("%Estado");
        _filas = GetNode<VBoxContainer>("%Filas");
        _resultados = GetNode<Label>("%Resultados");
        _etiquetaPagina = GetNode<Label>("%EtiquetaPagina");
        _anterior = GetNode<Button>("%Anterior");
        _siguiente = GetNode<Button>("%Siguiente");

        // Dos secciones: empleados y clientes (cada una con sus filtros).
        _tipo.Visible = false;
        var pestanas = new HBoxContainer();
        pestanas.AddThemeConstantOverride("separation", 8);
        var grupo = new ButtonGroup();
        foreach (var (clientes, texto) in new[] { (false, "Empleados"), (true, "Clientes") })
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = !clientes };
            var c = clientes;
            b.Pressed += () => { if (_clientes == c) return; _clientes = c; ConfigurarFiltros(); Recargar(1); };
            pestanas.AddChild(b);
        }
        var filtros = GetNode<HFlowContainer>("Filtros");
        AddChild(pestanas);
        MoveChild(pestanas, filtros.GetIndex());

        _estado.AddItem("Cualquier estado", 0);
        _estado.AddItem("Activas", 1);
        _estado.AddItem("Desactivadas", 2);
        OptionButton Selector(float ancho)
        {
            var o = new OptionButton { CustomMinimumSize = new Vector2(ancho, 46) };
            filtros.AddChild(o);
            o.ItemSelected += _ => Recargar(1);
            return o;
        }
        _puesto = Selector(200);
        _rol = Selector(200);
        _segmento = Selector(260);
        _orden = Selector(240);

        _nuevo = GetNode<Button>("%Nuevo");
        _nuevo.Pressed += AbrirAltaEmpleado;

        // Espera breve mientras se escribe, para no consultar en cada tecla.
        _espera = new Timer { OneShot = true, WaitTime = 0.35 };
        AddChild(_espera);
        _espera.Timeout += () => Recargar(1);
        _busqueda.TextChanged += _ => _espera.Start();
        _busqueda.TextSubmitted += _ => Recargar(1);
        _estado.ItemSelected += _ => Recargar(1);
        _anterior.Pressed += () => Recargar(_pagina - 1);
        _siguiente.Pressed += () => Recargar(_pagina + 1);

        ConfigurarFiltros();
        _ = CargarOpcionesAsync();
    }

    /// <summary>Puestos y roles para los filtros de empleados (si no hay permiso para verlos, ese filtro no aparece).</summary>
    private async Task CargarOpcionesAsync()
    {
        var puestos = Sesion.Instancia.TieneAlguno("empleados.gestionar", "turnos.gestionar", "asistencia.revisar")
            ? new controlTurnos().puestos() : null;
        var roles = Sesion.Instancia.Tiene("roles.ver") ? new controlRoles().listar() : null;
        _puestos = puestos is null ? [] : (await puestos).Valor ?? [];
        _roles = roles is null ? [] : ((await roles).Valor ?? []).Where(r => r.TipoCuenta == "EMPLEADO").ToList();
        if (!IsInsideTree()) return;
        _puesto.Clear();
        _puesto.AddItem("Todos los puestos", 0);
        for (var i = 0; i < _puestos.Count; i++) _puesto.AddItem(_puestos[i].Nombre + (_puestos[i].Activo ? "" : " (inactivo)"), i + 1);
        _puesto.AddItem("Sin puesto", _puestos.Count + 1);
        _rol.Clear();
        _rol.AddItem("Todos los roles", 0);
        for (var i = 0; i < _roles.Count; i++) _rol.AddItem(_roles[i].Nombre, i + 1);
        ConfigurarFiltros();
        Recargar(1);
    }

    private void ConfigurarFiltros()
    {
        _busqueda.PlaceholderText = _clientes ? "Buscar por nombre, email, teléfono o tarjeta" : "Buscar por nombre, email o legajo";
        _puesto.Visible = !_clientes && _puestos.Count > 0;
        _rol.Visible = !_clientes && _roles.Count > 0;
        _segmento.Visible = _clientes;
        _nuevo.Visible = !_clientes && Sesion.Instancia.Tiene("usuarios.crear");
        _orden.Clear();
        var ordenes = _clientes ? OrdenesClientes : OrdenesEmpleados;
        for (var i = 0; i < ordenes.Length; i++) _orden.AddItem(ordenes[i].Nombre, i);
        if (_segmento.ItemCount == 0)
            for (var i = 0; i < Segmentos.Length; i++) _segmento.AddItem(Segmentos[i].Nombre, i);
    }

    private async void Recargar(int pagina) => await CargarAsync(Math.Max(1, pagina));

    private async Task CargarAsync(int pagina)
    {
        var consulta = ++_consulta;
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        _resultados.Text = "Buscando…";

        string? busqueda = string.IsNullOrWhiteSpace(_busqueda.Text) ? null : _busqueda.Text.Trim();
        bool? activo = _estado.GetSelectedId() switch { 1 => true, 2 => false, _ => null };
        var ordenes = _clientes ? OrdenesClientes : OrdenesEmpleados;
        var orden = ordenes[Math.Clamp(_orden.Selected, 0, ordenes.Length - 1)].Codigo;

        string? error;
        int total, paginaActual, totalPaginas;
        var filas = new List<Control>();
        if (_clientes)
        {
            var segmento = Segmentos[Math.Clamp(_segmento.Selected, 0, Segmentos.Length - 1)].Codigo;
            var r = await new controlUsuarios().clientes(busqueda, activo, segmento, orden, pagina, TamanoPagina);
            if (consulta != _consulta || !IsInsideTree()) return; // llegó una consulta más nueva
            error = r.Error?.Mensaje;
            (total, paginaActual, totalPaginas) = r.Valor is { } v ? (v.Total, v.Pagina, v.TotalPaginas) : (0, 1, 1);
            foreach (var c in r.Valor?.Elementos ?? []) filas.Add(CrearFila(c.Usuario, DatosCliente(c)));
        }
        else
        {
            long? puestoId = _puesto.Visible && _puesto.Selected > 0 ? (_puesto.Selected <= _puestos.Count ? _puestos[_puesto.Selected - 1].Id : 0) : null;
            string? rol = _rol.Visible && _rol.Selected > 0 ? _roles[_rol.Selected - 1].Codigo : null;
            var r = await new controlUsuarios().empleados(busqueda, activo, puestoId, rol, null, orden, pagina, TamanoPagina);
            if (consulta != _consulta || !IsInsideTree()) return;
            error = r.Error?.Mensaje;
            (total, paginaActual, totalPaginas) = r.Valor is { } v ? (v.Total, v.Pagina, v.TotalPaginas) : (0, 1, 1);
            foreach (var e in r.Valor?.Elementos ?? []) filas.Add(CrearFila(e.Usuario, DatosEmpleado(e)));
        }
        Ui.Limpiar(_filas);

        if (error is not null)
        {
            _resultados.Text = "";
            var aviso = new PanelContainer { ThemeTypeVariation = "AvisoError" };
            aviso.AddChild(Ui.Texto(error, "TextoError", true));
            _filas.AddChild(aviso);
            ActualizarPaginacion(1, 1);
            return;
        }

        _pagina = paginaActual;
        var nombre = _clientes ? (total == 1 ? "cliente" : "clientes") : (total == 1 ? "empleado" : "empleados");
        _resultados.Text = $"{total} {nombre}";
        ActualizarPaginacion(paginaActual, Math.Max(1, totalPaginas));

        if (filas.Count == 0)
        {
            var vacio = Ui.Columna(10, Ui.Texto(_clientes ? "No hay clientes que coincidan." : "No hay empleados que coincidan.", "Subtitulo"),
                Ui.Boton("Limpiar filtros", () =>
                {
                    _busqueda.Text = "";
                    _estado.Select(0);
                    if (_puesto.ItemCount > 0) _puesto.Select(0);
                    if (_rol.ItemCount > 0) _rol.Select(0);
                    _segmento.Select(0);
                    _orden.Select(0);
                    Recargar(1);
                }, "BotonSecundario"));
            vacio.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            _filas.AddChild(vacio);
            return;
        }
        foreach (var f in filas) _filas.AddChild(f);
    }

    private static string Antiguedad(int dias)
    {
        if (dias < 31) return dias <= 1 ? "Ingresó hace poco" : $"{dias} días en Bon&Bun";
        var meses = dias / 30;
        if (meses < 12) return $"{meses} {(meses == 1 ? "mes" : "meses")} en Bon&Bun";
        var anios = dias / 365;
        var resto = (dias % 365) / 30;
        return $"{anios} {(anios == 1 ? "año" : "años")}" + (resto > 0 ? $" y {resto} {(resto == 1 ? "mes" : "meses")}" : "") + " en Bon&Bun";
    }

    private static Control DatosEmpleado(EmpleadoListadoDto e)
    {
        var fila = new HFlowContainer();
        fila.AddThemeConstantOverride("h_separation", 10);
        fila.AddThemeConstantOverride("v_separation", 4);
        if (e.Puesto is { } puesto)
        {
            var insignia = Ui.Insignia(puesto, "Insignia");
            if (e.PuestoColor is { } color) insignia.AddThemeColorOverride("font_color", new Color(color).Lerp(Apariencia.Tinta, 0.35f));
            fila.AddChild(insignia);
        }
        else fila.AddChild(Ui.Insignia("Sin puesto", "InsigniaError"));
        if (e.EstadoLaboral != "ACTIVO") fila.AddChild(Ui.Insignia(e.EstadoLaboral == "LICENCIA" ? "De licencia" : "Baja", "InsigniaApagada"));
        var textos = new List<string>();
        if (e.AntiguedadDias is { } dias) textos.Add(Antiguedad(dias) + (e.FechaIngreso is { } fi ? $" (desde {fi:dd/MM/yyyy})" : ""));
        textos.Add(e.Turnos30Dias == 0 ? "Sin jornadas en los últimos 30 días"
            : $"{Personal.Horas(e.MinutosTrabajados30Dias)} en {e.Turnos30Dias} jornada{(e.Turnos30Dias == 1 ? "" : "s")} (30 días)");
        fila.AddChild(Ui.Texto(string.Join(" · ", textos), "TextoSecundario", true));
        return fila;
    }

    private static Control DatosCliente(ClienteListadoDto c)
    {
        var fila = new HFlowContainer();
        fila.AddThemeConstantOverride("h_separation", 10);
        fila.AddThemeConstantOverride("v_separation", 4);
        if (c.Premium) fila.AddChild(Ui.Insignia("VIP", "InsigniaRosa"));
        if (c.Compras90Dias >= 3) fila.AddChild(Ui.Insignia("Recurrente", "Insignia"));
        var textos = new List<string>
        {
            c.Compras == 0 ? "Todavía no compró" : $"{c.Compras} compra{(c.Compras == 1 ? "" : "s")} · {Ui.Precio(c.Gastado)}",
            $"{Ui.Entero(c.Puntos)} puntos",
        };
        if (c.UltimaCompra is { } u) textos.Add("última " + Ui.Fecha(u, false));
        textos.Add("cliente desde el " + Ui.Fecha(c.RegistradoEn, false));
        if (c.Cumpleanos is { } cumple) textos.Add($"cumple el {cumple.Day}/{cumple.Month}");
        if (c.CodigoTarjeta is { } codigo) textos.Add("tarjeta " + codigo);
        fila.AddChild(Ui.Texto(string.Join(" · ", textos), "TextoSecundario", true));
        return fila;
    }

    private void ActualizarPaginacion(int pagina, int total)
    {
        _totalPaginas = total;
        _etiquetaPagina.Text = $"Página {pagina} de {total}";
        _anterior.Disabled = pagina <= 1;
        _siguiente.Disabled = pagina >= total;
        GetNode<Control>("%Paginacion").Visible = total > 1;
    }

    private Control CrearFila(UsuarioResumen u, Control? extra = null)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
        var fila = Ui.Fila(16);
        panel.AddChild(fila);

        var datos = Ui.Columna(4);
        datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        datos.AddChild(Ui.Texto($"{u.Nombre} {u.Apellido}", "Subtitulo"));
        var detalle = u.Email;
        if (u.Legajo is not null) detalle += $"   Legajo {u.Legajo}";
        if (u.SucursalPrincipal is not null) detalle += $"   {u.SucursalPrincipal}";
        datos.AddChild(Ui.Texto(detalle, "TextoSecundario", true));
        if (extra is not null) datos.AddChild(extra);

        var insignias = new HFlowContainer();
        insignias.AddThemeConstantOverride("h_separation", 6);
        insignias.AddThemeConstantOverride("v_separation", 6);
        foreach (var rol in u.Roles) insignias.AddChild(Ui.Insignia(Ui.NombreRol(rol)));
        if (!u.Activo) insignias.AddChild(Ui.Insignia("Desactivada", "InsigniaError"));
        else if (u.Bloqueado) insignias.AddChild(Ui.Insignia("Bloqueada por intentos", "InsigniaError"));
        if (u.DebeCambiarPassword && u.Activo) insignias.AddChild(Ui.Insignia("Contraseña temporal", "InsigniaApagada"));
        datos.AddChild(insignias);
        fila.AddChild(datos);

        var esYo = Sesion.Instancia.Perfil?.Id == u.Id;
        if (esYo)
        {
            fila.AddChild(Ui.Insignia("Vos", "InsigniaRosa"));
            return panel;
        }

        var acciones = new MenuButton { Text = "Acciones", ThemeTypeVariation = "BotonSecundario", SizeFlagsVertical = SizeFlags.ShrinkCenter, Flat = false };
        var menu = acciones.GetPopup();
        var opciones = new Dictionary<int, Action>();
        void Opcion(string texto, Action accion)
        {
            var id = opciones.Count;
            menu.AddItem(texto, id);
            opciones[id] = accion;
        }
        if (u.TipoCuenta == "EMPLEADO" && Sesion.Instancia.TieneAlguno("empleados.gestionar", "usuarios.crear"))
            Opcion("Ficha del empleado", () => _ = VentanaFichaEmpleado.AbrirAsync(u.Id));
        if (Sesion.Instancia.Tiene("usuarios.editar")) Opcion("Cambiar roles", () => AbrirRoles(u));
        if (Sesion.Instancia.Tiene("usuarios.restablecer_password") && u.Activo) Opcion("Restablecer contraseña", () => Restablecer(u));
        if (Sesion.Instancia.Tiene("usuarios.activar"))
        {
            if (!u.Activo) Opcion("Activar cuenta", () => Activar(u, "Activar cuenta"));
            else
            {
                if (u.Bloqueado) Opcion("Desbloquear", () => Activar(u, "Desbloquear"));
                Opcion("Desactivar cuenta", () => Desactivar(u));
            }
        }
        menu.IdPressed += id => { if (opciones.TryGetValue((int)id, out var a)) a(); };
        if (opciones.Count > 0) fila.AddChild(acciones);
        return panel;
    }

    // =================================================================
    // Acciones
    // =================================================================

    private async void AbrirAltaEmpleado()
    {
        var sucursalesTask = new controlSucursales().listar();
        var rolesTask = new controlRoles().listar();
        var sucursales = await sucursalesTask;
        var roles = await rolesTask;
        if (!sucursales.Exito || !roles.Exito)
        {
            Navegacion.Instancia.MostrarAviso((sucursales.Error ?? roles.Error)!.Mensaje, TipoAviso.Error);
            return;
        }

        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre");
        var (cApellido, apellido, eApellido) = Ui.Campo("Apellido");
        var (cEmail, email, eEmail) = Ui.Campo("Email", "nombre@ejemplo.com");
        email.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.EmailAddress;
        var (cTelefono, telefono, eTelefono) = Ui.Campo("Teléfono (opcional)");
        var (cLegajo, legajo, eLegajo) = Ui.Campo("Legajo (opcional)", "Se genera solo si lo dejás vacío");

        var sucursal = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
        foreach (var s in sucursales.Valor!.Where(s => s.Activa)) sucursal.AddItem(s.Nombre, (int)s.Id);
        var eSucursal = Ui.Texto("", "TextoError", true);
        eSucursal.Visible = false;

        var listaRoles = new HFlowContainer();
        listaRoles.AddThemeConstantOverride("h_separation", 16);
        var casillas = new List<(CheckBox Casilla, RolDto Rol)>();
        foreach (var rol in roles.Valor!.Where(r => r.TipoCuenta == "EMPLEADO" && r.Activo))
        {
            var casilla = new CheckBox { Text = rol.Nombre, Disabled = !rol.AsignablePorMi };
            if (!rol.AsignablePorMi) casilla.TooltipText = "Tiene permisos que vos no tenés.";
            listaRoles.AddChild(casilla);
            casillas.Add((casilla, rol));
        }
        var eRoles = Ui.Texto("", "TextoError", true);
        eRoles.Visible = false;

        // Datos reales (DNI, nacimiento, domicilio, emergencia y, con permiso, salud) y documentos.
        var conSalud = Sesion.Instancia.Tiene("personal.datos_sensibles");
        var ficha = new CamposFicha(conSalud, null);
        var elegidos = new List<DocumentoElegido>();
        var listaDocs = Ui.Columna(6);
        var botonesDocs = new HFlowContainer();
        botonesDocs.AddThemeConstantOverride("h_separation", 8);
        botonesDocs.AddThemeConstantOverride("v_separation", 8);

        var contenido = Ui.Columna(12,
            Ui.Texto("Cuenta", "Titulo"),
            Ui.Fila(12, cNombre, cApellido), cEmail, Ui.Fila(12, cTelefono, cLegajo),
            Ui.Columna(6, Ui.Texto("Sucursal principal", "EtiquetaCampo"), sucursal, eSucursal),
            Ui.Columna(6, Ui.Texto("Roles", "EtiquetaCampo"), listaRoles, eRoles),
            ficha.Vista,
            Ui.Texto("Documentos", "Titulo"),
            Ui.Texto("Foto del DNI, currículum" + (conSalud ? ", ficha médica" : "") + ": PDF o imagen, hasta 5 MB. Podés sumarlos después desde «Ficha del empleado».",
                "TextoSecundario", true),
            listaDocs, botonesDocs,
            Ui.Texto("Se genera una contraseña temporal que vas a ver una sola vez.", "TextoSecundario", true));
        var modal = Modal.Abrir("Nuevo empleado", contenido, 760);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("apellido", apellido, eApellido).Agregar("email", email, eEmail)
            .Agregar("telefono", telefono, eTelefono).Agregar("legajo", legajo, eLegajo)
            .Agregar("sucursalId", sucursal, eSucursal).Agregar("roles", listaRoles, eRoles);
        ficha.Registrar(formulario);

        void PintarDocs()
        {
            Ui.Limpiar(listaDocs);
            foreach (var d in elegidos)
            {
                var doc = d;
                var texto = Ui.Texto($"{DocumentosEmpleado.NombreTipo(d.Tipo)}: {d.Nombre} ({DocumentosEmpleado.Tamano(d.Datos.Length)})", "", true);
                texto.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                listaDocs.AddChild(Ui.Fila(8, texto, Ui.Boton("Quitar", () => { elegidos.Remove(doc); PintarDocs(); }, "BotonSecundario")));
            }
        }
        foreach (var tipo in DocumentosEmpleado.Tipos(conSalud))
        {
            var t = tipo;
            botonesDocs.AddChild(Ui.Boton("Adjuntar " + DocumentosEmpleado.NombreTipo(t).ToLowerInvariant(),
                () => DocumentosEmpleado.Elegir(modal, t, d => { elegidos.Add(d); if (GodotObject.IsInstanceValid(listaDocs)) PintarDocs(); }), "BotonSecundario"));
        }

        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        Button? crear = null;
        crear = modal.AgregarBoton("Crear empleado", async () =>
        {
            formulario.Limpiar();
            var rolesElegidos = casillas.Where(c => c.Casilla.ButtonPressed).Select(c => c.Rol.Codigo).ToList();
            if (ficha.Datos(formulario) is not { } datosFicha) return;
            crear!.Disabled = true;
            var r = await new controlUsuarios().crearEmpleado(new PeticionCrearEmpleado(Nombre: nombre.Text.Trim(), Apellido: apellido.Text.Trim(), Email: email.Text.Trim(), Telefono: string.IsNullOrWhiteSpace(telefono.Text) ? null : telefono.Text.Trim(), Legajo: string.IsNullOrWhiteSpace(legajo.Text) ? null : legajo.Text.Trim(), FechaIngreso: null, SucursalId: sucursal.ItemCount > 0 ? (long?)sucursal.GetSelectedId() : null, Roles: rolesElegidos, Ficha: datosFicha));
            if (!GodotObject.IsInstanceValid(modal)) return;
            crear.Disabled = false;
            if (!r.Exito)
            {
                formulario.Mostrar(r.Error!)?.GrabFocus();
                return;
            }
            modal.Cerrar();
            var creado = r.Valor!;
            // Los documentos se suben recién con el empleado creado; si alguno falla, se avisa y se puede reintentar desde la ficha.
            var fallidos = new List<string>();
            foreach (var d in elegidos)
            {
                var subida = await DocumentosEmpleado.SubirAsync(creado.Usuario.Perfil.Id, d);
                if (!subida.Exito) fallidos.Add($"{d.Nombre}: {subida.Error!.Mensaje}");
            }
            MostrarCredencial("Empleado creado", creado.Usuario.Perfil.NombreCompleto, creado.Usuario.Perfil.Email, creado.PasswordTemporal);
            if (fallidos.Count > 0)
                Navegacion.Instancia.MostrarAviso("No se pudieron adjuntar: " + string.Join(" · ", fallidos) + ". Probá de nuevo desde «Ficha del empleado».", TipoAviso.Error);
            Recargar(1);
        });
    }

    private async void AbrirRoles(UsuarioResumen u)
    {
        var roles = await new controlRoles().listar();
        if (!roles.Exito)
        {
            Navegacion.Instancia.MostrarAviso(roles.Error!.Mensaje, TipoAviso.Error);
            return;
        }
        var lista = Ui.Columna(8);
        var casillas = new List<(CheckBox Casilla, RolDto Rol)>();
        foreach (var rol in roles.Valor!.Where(r => r.TipoCuenta == u.TipoCuenta && (r.Activo || u.Roles.Contains(r.Codigo))))
        {
            var casilla = new CheckBox { Text = rol.Nombre, ButtonPressed = u.Roles.Contains(rol.Codigo), Disabled = !rol.AsignablePorMi };
            if (!rol.AsignablePorMi) casilla.TooltipText = "Tiene permisos que vos no tenés: no podés darlo ni quitarlo.";
            lista.AddChild(casilla);
            casillas.Add((casilla, rol));
        }
        var modal = Modal.Abrir($"Roles de {u.Nombre} {u.Apellido}", Ui.Columna(12,
            Ui.Texto("Los cambios se aplican en la próxima acción de la persona, sin que tenga que volver a entrar.", "TextoSecundario", true),
            lista), 480);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar roles", async () =>
        {
            modal.OcultarError();
            var elegidos = casillas.Where(c => c.Casilla.ButtonPressed).Select(c => c.Rol.Codigo).ToList();
            var r = await new controlUsuarios().asignarRoles(u.Id, new PeticionAsignarRoles(Roles: elegidos));
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito) { modal.MostrarError(r.Error!.Mensaje); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Roles actualizados.", TipoAviso.Exito);
            Recargar(_pagina);
        });
    }

    private async void Restablecer(UsuarioResumen u)
    {
        var ok = await Modal.ConfirmarAsync("Restablecer contraseña",
            $"Se genera una contraseña temporal para {u.Nombre} {u.Apellido} y se cierran sus sesiones abiertas. " +
            "Al entrar va a tener que elegir una nueva.", "Restablecer");
        if (!ok) return;
        var r = await new controlUsuarios().restablecerPassword(u.Id);
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        MostrarCredencial("Contraseña restablecida", $"{u.Nombre} {u.Apellido}", u.Email, r.Valor!.PasswordTemporal);
        Recargar(_pagina);
    }

    private async void Activar(UsuarioResumen u, string accion)
    {
        var ok = await Modal.ConfirmarAsync(accion, $"{u.Nombre} {u.Apellido} va a poder volver a iniciar sesión.", accion);
        if (!ok) return;
        var r = await new controlUsuarios().activar(u.Id, new PeticionCambioEstado(Motivo: null));
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        Navegacion.Instancia.MostrarAviso("Cuenta habilitada.", TipoAviso.Exito);
        Recargar(_pagina);
    }

    private void Desactivar(UsuarioResumen u)
    {
        var (cMotivo, motivo, eMotivo) = Ui.Campo("Motivo", "Por ejemplo: fin de contrato");
        var modal = Modal.Abrir("Desactivar cuenta", Ui.Columna(12,
            Ui.Texto($"{u.Nombre} {u.Apellido} no va a poder entrar y se cierran sus sesiones abiertas. Su historial se conserva.", "", true),
            cMotivo), 480);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("motivo", motivo, eMotivo);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Desactivar", async () =>
        {
            formulario.Limpiar();
            if (motivo.Text.Trim().Length < 3) { formulario.MarcarCampo("motivo", "Indicá el motivo."); return; }
            var r = await new controlUsuarios().desactivar(u.Id, new PeticionCambioEstado(Motivo: motivo.Text.Trim()));
            if (!GodotObject.IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Cuenta desactivada.", TipoAviso.Exito);
            Recargar(_pagina);
        }, "BotonPeligro");
    }

    /// <summary>Muestra una contraseña temporal UNA vez, con botón para copiarla.</summary>
    private static void MostrarCredencial(string titulo, string nombre, string email, string password)
    {
        var campo = new LineEdit { Text = password, Editable = false, CustomMinimumSize = new Vector2(0, 52), SelectingEnabled = true };
        campo.AddThemeFontSizeOverride("font_size", 24);
        var copiar = Ui.Boton("Copiar", () =>
        {
            DisplayServer.ClipboardSet(password);
            Navegacion.Instancia.MostrarAviso("Contraseña copiada.", TipoAviso.Exito);
        }, "BotonSecundario");
        campo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var modal = Modal.Abrir(titulo, Ui.Columna(12,
            Ui.Texto($"{nombre} ({email})", "Subtitulo", true),
            Ui.Fila(10, campo, copiar),
            Ui.Texto("Esta contraseña no se vuelve a mostrar. Entregásela a la persona en mano: al entrar va a tener que cambiarla.",
                "TextoSecundario", true)), 480);
        modal.Cerrable = false;
        modal.AgregarBoton("Listo", modal.Cerrar);
    }
}
