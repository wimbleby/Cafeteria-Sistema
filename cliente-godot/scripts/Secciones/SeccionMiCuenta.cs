using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// Datos de la cuenta propia (editables), preferencias y favoritos del
/// cliente, seguridad, derechos sobre los datos personales y preferencias
/// del dispositivo.
/// </summary>
public partial class SeccionMiCuenta : ScrollContainer
{
    private IReadOnlyList<SucursalCartaDto> _sucursales = [];

    private static bool EsCliente => Sesion.Instancia.Perfil?.TipoCuenta == "CLIENTE";

    public override async void _Ready()
    {
        var reducir = GetNode<CheckBox>("%ReducirAnimaciones");
        reducir.ButtonPressed = Configuracion.Instancia.ReducirAnimaciones;
        reducir.Toggled += valor => Configuracion.Instancia.GuardarReducirAnimaciones(valor);
        GetNode<Button>("%CambiarPassword").Pressed += () => Navegacion.Instancia.IrA(Rutas.CambioPassword);
        GetNode<Button>("%EditarDatos").Pressed += EditarDatos;
        GetNode<Button>("%DescargarDatos").Pressed += DescargarDatos;
        GetNode<Button>("%EliminarCuenta").Pressed += EliminarCuenta;

        var escala = GetNode<OptionButton>("%TamanoInterfaz");
        float[] opciones = [0.9f, 1f, 1.15f, 1.3f, 1.5f];
        string[] nombres = ["Chico (90 %)", "Normal", "Grande (115 %)", "Más grande (130 %)", "Muy grande (150 %)"];
        for (var i = 0; i < opciones.Length; i++)
        {
            escala.AddItem(nombres[i], i);
            if (Mathf.IsEqualApprox(opciones[i], Configuracion.Instancia.EscalaInterfaz)) escala.Select(i);
        }
        escala.ItemSelected += indice => Configuracion.Instancia.GuardarEscalaInterfaz(opciones[(int)indice]);

        var completa = GetNode<CheckBox>("%PantallaCompleta");
        GetNode<Control>("%CampoPantalla").Visible = Configuracion.EsEscritorio;
        completa.ButtonPressed = Configuracion.Instancia.PantallaCompleta;
        completa.Toggled += valor => Configuracion.Instancia.GuardarPantallaCompleta(valor);

        GetNode<Control>("%TarjetaGustos").Visible = EsCliente;
        GetNode<Control>("%TarjetaDirecciones").Visible = EsCliente;
        GetNode<Button>("%NuevaDireccion").Pressed += () => EditorDireccion.Abrir(null, guardada => _ = CargarDireccionesAsync());
        // Descargar los datos es para todos; eliminar la cuenta, solo para clientes.
        GetNode<Control>("%TarjetaPrivacidad").Visible = true;
        GetNode<Control>("%EliminarCuenta").Visible = EsCliente;

        Mostrar();
        if (EsCliente)
        {
            var sucursales = await Muestra.O("/api/v1/carta/sucursales", () => new controlCarta().sucursales());
            _sucursales = sucursales.Valor ?? [];
            _ = CargarGustosAsync();
            _ = CargarDireccionesAsync();
        }
        // Datos frescos del servidor (por si un administrador cambió algo).
        if (await Sesion.Instancia.RecargarPerfilAsync() && IsInsideTree())
            Mostrar();
    }

    private void Mostrar()
    {
        var perfil = Sesion.Instancia.Perfil;
        if (perfil is null || !IsInsideTree()) return;
        var datos = GetNode<GridContainer>("%Datos");
        Ui.Limpiar(datos);

        void Dato(string etiqueta, string? valor)
        {
            datos.AddChild(Ui.Texto(etiqueta, "EtiquetaCampo"));
            datos.AddChild(Ui.Texto(string.IsNullOrWhiteSpace(valor) ? "—" : valor, "", true));
        }

        // Persona del curso: un PersonaEmpleado o un PersonaCliente (herencia), según la cuenta.
        var persona = BonBun.Entidades.Persona.desde(perfil);
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        Dato("Nombre", persona.nombreCompleto());
        if (perfil.Cliente is { } conApodo) Dato("Apodo", conApodo.Apodo ?? "Sin apodo");
        Dato("Email", perfil.Email);
        Dato("Teléfono", perfil.Telefono);
        Dato("Tipo de cuenta", persona.tipo());
        Dato("Roles", string.Join(", ", perfil.Roles.Select(r => r.Nombre)));
        if (perfil.Empleado is { } emp)
        {
            Dato("Legajo", emp.Legajo);
            if (persona is BonBun.Entidades.PersonaEmpleado empleado && empleado.FechaIngreso is not null)
            {
                var anios = empleado.antiguedad(hoy);
                Dato("Antigüedad", anios == 1 ? "1 año" : $"{anios} años");
                Dato("Días de vacaciones por año", $"{empleado.diasVacaciones(hoy)} días corridos");
            }
            Dato("Sucursales", string.Join(", ", perfil.Sucursales.Select(s => s.EsPrincipal ? s.Nombre + " (principal)" : s.Nombre)));
        }
        if (perfil.Cliente is { } cli)
        {
            Dato("Fecha de nacimiento", cli.FechaNacimiento?.ToString("dd/MM/yyyy"));
            if (persona is BonBun.Entidades.PersonaCliente cliente && cliente.diasParaCumpleanos(hoy) is { } dias)
                Dato("Próximo cumpleaños", dias == 0 ? "¡Hoy! Feliz cumpleaños" : dias == 1 ? "Mañana" : $"En {dias} días");
            Dato("Recibir novedades", cli.AceptaComunicaciones ? "Sí" : "No");
            Dato("Sucursal preferida", _sucursales.FirstOrDefault(s => s.Id == cli.SucursalPreferidaId)?.Nombre ?? (cli.SucursalPreferidaId is null ? "Ninguna" : "—"));
        }
        GetNode<Label>("%UltimoAcceso").Text = "Último inicio de sesión: " + Ui.Fecha(perfil.UltimoAccesoEn);
    }

    // =================================================================
    // Editar datos
    // =================================================================

    private void EditarDatos()
    {
        var perfil = Sesion.Instancia.Perfil!;
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre");
        nombre.Text = perfil.Nombre;
        var (cApellido, apellido, eApellido) = Ui.Campo("Apellido");
        apellido.Text = perfil.Apellido;
        var (cTel, telefono, eTel) = Ui.Campo("Teléfono (opcional)", "+54 291 555-1234");
        telefono.Text = perfil.Telefono ?? "";
        var contenido = Ui.Columna(12, cNombre, cApellido, cTel);

        LineEdit? nacimiento = null;
        Label? eNacimiento = null;
        LineEdit? apodo = null;
        Label? eApodo = null;
        OptionButton? sucursal = null;
        Label? eSucursal = null;
        CheckBox? novedades = null;
        if (perfil.Cliente is { } cli)
        {
            var (cApodo, a, ea) = Ui.Campo("Apodo (opcional)", "Cómo te gusta que te digan");
            a.Text = cli.Apodo ?? "";
            a.MaxLength = 30;
            apodo = a;
            eApodo = ea;
            contenido.AddChild(cApodo);
            var (cNac, n, en) = Ui.Campo("Fecha de nacimiento (opcional)", "dd/mm/aaaa");
            n.Text = cli.FechaNacimiento?.ToString("dd/MM/yyyy") ?? "";
            nacimiento = n;
            eNacimiento = en;
            contenido.AddChild(cNac);
            sucursal = new OptionButton { CustomMinimumSize = new Vector2(0, 46) };
            sucursal.AddItem("Sin preferencia", 0);
            foreach (var s in _sucursales) sucursal.AddItem(s.Ciudad is null ? s.Nombre : $"{s.Nombre} ({s.Ciudad})", (int)s.Id);
            sucursal.Select(Math.Max(0, sucursal.GetItemIndex((int)(cli.SucursalPreferidaId ?? 0))));
            eSucursal = Ui.Texto("", "TextoError", true);
            eSucursal.Visible = false;
            contenido.AddChild(Ui.Columna(6, Ui.Texto("Sucursal preferida (la carta abre en esa)", "EtiquetaCampo"), sucursal, eSucursal));
            novedades = new CheckBox { Text = "Quiero recibir novedades y promociones", ButtonPressed = cli.AceptaComunicaciones };
            contenido.AddChild(novedades);
        }
        contenido.AddChild(Ui.Texto("Para cambiar el email, pedíselo a un administrador.", "TextoSecundario", true));

        var modal = Modal.Abrir("Editar mis datos", contenido, 500);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("nombre", nombre, eNombre).Agregar("apellido", apellido, eApellido).Agregar("telefono", telefono, eTel);
        if (nacimiento is not null) formulario.Agregar("fechaNacimiento", nacimiento, eNacimiento!);
        if (apodo is not null) formulario.Agregar("apodo", apodo, eApodo!);
        if (sucursal is not null) formulario.Agregar("sucursalPreferidaId", sucursal, eSucursal!);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar", async () =>
        {
            formulario.Limpiar();
            DateOnly? fecha = null;
            if (nacimiento is not null && !string.IsNullOrWhiteSpace(nacimiento.Text))
            {
                if (!DateOnly.TryParseExact(nacimiento.Text.Trim(), ["d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
                {
                    formulario.MarcarCampo("fechaNacimiento", "Escribila como día/mes/año, por ejemplo 14/03/1999.");
                    return;
                }
                fecha = f;
            }
            var r = await new controlMiCuenta().actualizarPerfil(new PeticionActualizarPerfil(Nombre: nombre.Text.Trim(), Apellido: apellido.Text.Trim(), Telefono: string.IsNullOrWhiteSpace(telefono.Text) ? null : telefono.Text.Trim(), FechaNacimiento: fecha, AceptaComunicaciones: novedades?.ButtonPressed, SucursalPreferidaId: sucursal is null || sucursal.GetSelectedId() == 0 ? (long?)null : sucursal.GetSelectedId(), Apodo: apodo is null || string.IsNullOrWhiteSpace(apodo.Text) ? null : apodo.Text.Trim()));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Tus datos se guardaron.", TipoAviso.Exito);
            await Sesion.Instancia.RecargarPerfilAsync();
            Mostrar();
        });
    }

    // =================================================================
    // Preferencias y favoritos (clientes)
    // =================================================================

    private async Task CargarDireccionesAsync()
    {
        var lista = GetNode<VBoxContainer>("%Direcciones");
        Ui.Limpiar(lista);
        lista.AddChild(new Cargando());
        var r = await Muestra.O("/api/v1/mi-cuenta/direcciones", () => new controlDirecciones().listar());
        if (!IsInsideTree()) return;
        Ui.Limpiar(lista);
        if (!r.Exito) { lista.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        if (r.Valor!.Count == 0)
            lista.AddChild(Ui.Texto("Todavía no guardaste ninguna dirección.", "TextoSecundario", true));
        foreach (var d in r.Valor)
        {
            var datos = Ui.Columna(2,
                Ui.Fila(8, Ui.Texto(d.Alias, "Subtitulo"), d.Ubicada ? new Control() : Ui.Insignia("No la encontramos en el mapa", "InsigniaError")),
                Ui.Texto($"{d.CalleNumero}" + (d.PisoDepto is { } pd ? $" {pd}" : "") + $", {d.Ciudad}", "", true));
            if (d.Referencias is { } refe) datos.AddChild(Ui.Texto(refe, "TextoSecundario", true));
            if (!d.Ubicada)
                datos.AddChild(Ui.Texto("Revisá la calle, el número y la ciudad: sin ubicarla no podemos calcular el delivery.", "TextoSecundario", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var direccion = d;
            var fila = Ui.Fila(10, datos,
                Ui.Boton("Editar", () => EditorDireccion.Abrir(direccion, guardada => _ = CargarDireccionesAsync()), "BotonSecundario"),
                Ui.Boton("Eliminar", async () =>
                {
                    if (!await Modal.ConfirmarAsync("Eliminar dirección", $"¿Eliminás \"{direccion.Alias}\"? Los pedidos que ya hiciste no cambian.", "Eliminar", peligrosa: true))
                        return;
                    var rb = await new controlDirecciones().eliminar(direccion.Id);
                    if (!IsInsideTree()) return;
                    if (!rb.Exito) { Navegacion.Instancia.MostrarAviso(rb.Error!.Mensaje, TipoAviso.Error); return; }
                    Navegacion.Instancia.MostrarAviso("Dirección eliminada.", TipoAviso.Exito);
                    await CargarDireccionesAsync();
                }, "BotonEnlace"));
            foreach (var hijo in fila.GetChildren().OfType<Button>()) hijo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
            panel.AddChild(fila);
            lista.AddChild(panel);
        }
    }

    private async Task CargarGustosAsync()
    {
        var contenedor = GetNode<VBoxContainer>("%Preferencias");
        var favoritos = GetNode<VBoxContainer>("%Favoritos");
        Ui.Limpiar(contenedor);
        Ui.Limpiar(favoritos);
        contenedor.AddChild(new Cargando());
        var prefs = Muestra.O("/api/v1/mi-cuenta/preferencias", () => new controlMiCuenta().preferencias());
        var favs = Muestra.O("/api/v1/mi-cuenta/favoritos", () => new controlMiCuenta().favoritos());
        await Task.WhenAll(prefs, favs);
        if (!IsInsideTree()) return;
        Ui.Limpiar(contenedor);

        if (!prefs.Result.Exito) contenedor.AddChild(Ui.AvisoError(prefs.Result.Error!.Mensaje));
        else
        {
            var p = prefs.Result.Valor!;
            var selectores = new List<(OptionButton Selector, long GrupoId)>();
            var flujo = new HFlowContainer();
            flujo.AddThemeConstantOverride("h_separation", 16);
            flujo.AddThemeConstantOverride("v_separation", 10);
            foreach (var g in p.Grupos)
            {
                var selector = new OptionButton { CustomMinimumSize = new Vector2(200, 46) };
                selector.AddItem("Sin preferencia", 0);
                foreach (var o in g.Opciones) selector.AddItem(o.Nombre, (int)o.Id);
                selector.Select(Math.Max(0, selector.GetItemIndex((int)(g.ComplementoId ?? 0))));
                selectores.Add((selector, g.GrupoId));
                flujo.AddChild(Ui.Columna(6, Ui.Texto(g.Grupo, "EtiquetaCampo"), selector));
            }
            contenedor.AddChild(flujo);
            var notas = new LineEdit { Text = p.Notas ?? "", PlaceholderText = "Algo más (por ejemplo: bien caliente, sin canela)", MaxLength = 300, CustomMinimumSize = new Vector2(0, 46) };
            contenedor.AddChild(Ui.Columna(6, Ui.Texto("Notas", "EtiquetaCampo"), notas));
            Button? guardar = null;
            guardar = Ui.Boton("Guardar preferencias", async () =>
            {
                guardar!.Disabled = true;
                var r = await new controlMiCuenta().guardarPreferencias(new PeticionPreferencias(Notas: string.IsNullOrWhiteSpace(notas.Text) ? null : notas.Text.Trim(), Elecciones: selectores.Select(s => new EleccionPreferencia(GrupoId: s.GrupoId, ComplementoId: s.Selector.GetSelectedId() == 0 ? (long?)null : s.Selector.GetSelectedId())).ToArray()));
                if (!IsInstanceValid(guardar)) return;
                guardar.Disabled = false;
                Navegacion.Instancia.MostrarAviso(r.Exito ? "Preferencias guardadas." : r.Error!.Mensaje, r.Exito ? TipoAviso.Exito : TipoAviso.Error);
            }, "BotonSecundario");
            guardar.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            contenedor.AddChild(guardar);
        }

        if (!favs.Result.Exito) { favoritos.AddChild(Ui.AvisoError(favs.Result.Error!.Mensaje)); return; }
        if (favs.Result.Valor!.Count == 0)
        {
            favoritos.AddChild(Ui.Texto("Todavía no marcaste favoritos. En la carta, abrí un producto y tocá \"Agregar a favoritos\".", "TextoSecundario", true));
            return;
        }
        foreach (var f in favs.Result.Valor!)
        {
            var datos = Ui.Columna(2, Ui.Texto(f.Nombre, "Subtitulo", true), Ui.Texto(f.Categoria, "TextoSecundario"));
            if (!f.Activo) datos.AddChild(Ui.Insignia("Ya no está en la carta", "InsigniaApagada"));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var productoId = f.ProductoId;
            var fila = Ui.Fila(12, new FotoProducto(f.Nombre, f.ImagenCodigo, new Vector2(48, 48)), datos,
                Ui.Boton("Quitar", async () =>
                {
                    var r = await new controlMiCuenta().quitarFavorito(productoId);
                    if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
                    if (IsInsideTree()) await CargarGustosAsync();
                }, "BotonEnlace"));
            favoritos.AddChild(fila);
        }
    }

    // =================================================================
    // Derechos sobre los datos personales
    // =================================================================

    private async void DescargarDatos()
    {
        var boton = GetNode<Button>("%DescargarDatos");
        boton.Disabled = true;
        var r = await new controlMiCuenta().datos();
        if (!IsInsideTree()) return;
        boton.Disabled = false;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }

        var json = JsonSerializer.Serialize(r.Valor, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var nombre = $"bonbun-mis-datos-{DateTime.Now:yyyyMMdd-HHmm}.json";
        string? ruta = null;
        foreach (var carpeta in new[] { OS.GetSystemDir(OS.SystemDir.Documents), OS.GetSystemDir(OS.SystemDir.Downloads), OS.GetUserDataDir() })
        {
            if (string.IsNullOrEmpty(carpeta) || !DirAccess.DirExistsAbsolute(carpeta)) continue;
            var destino = carpeta.PathJoin(nombre);
            using var archivo = Godot.FileAccess.Open(destino, Godot.FileAccess.ModeFlags.Write);
            if (archivo is null) continue;
            archivo.StoreString(json);
            ruta = destino;
            break;
        }
        if (ruta is null) { Navegacion.Instancia.MostrarAviso("No se pudo guardar el archivo en este dispositivo.", TipoAviso.Error); return; }

        var modal = Modal.Abrir("Tus datos están listos", Ui.Columna(10,
            Ui.Texto("Guardamos un archivo con todo lo que Bon&Bun tiene sobre vos (formato JSON, se abre con cualquier editor de texto):", "", true),
            Ui.Texto(ruta, "TextoSecundario", true)), 520);
        if (Configuracion.EsEscritorio)
            modal.AgregarBoton("Abrir carpeta", () => OS.ShellShowInFileManager(ruta), "BotonSecundario");
        modal.AgregarBoton("Listo", modal.Cerrar);
    }

    private void EliminarCuenta()
    {
        var (cPass, password, ePass) = Ui.Campo("Tu contraseña", "", secreto: true);
        var (cConf, confirmacion, eConf) = Ui.Campo("Escribí ELIMINAR para confirmar", "ELIMINAR");
        var modal = Modal.Abrir("Eliminar mi cuenta", Ui.Columna(12,
            Ui.Texto("Se borran tu nombre, email, teléfono, fecha de nacimiento, favoritos y preferencias, y se cierran todas tus sesiones. " +
                     "Si tenés puntos, se pierden. No se puede deshacer.", "", true),
            Ui.Texto("Por seguridad se conserva un registro de actividad sin tus datos de contacto.", "TextoSecundario", true),
            cPass, cConf), 500);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError).Agregar("password", password, ePass).Agregar("confirmacion", confirmacion, eConf);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        Button? eliminar = null;
        eliminar = modal.AgregarBoton("Eliminar definitivamente", async () =>
        {
            formulario.Limpiar();
            eliminar!.Disabled = true;
            var r = await new controlMiCuenta().eliminar(new PeticionEliminarCuenta(Password: password.Text, Confirmacion: confirmacion.Text));
            if (!IsInstanceValid(modal)) return;
            eliminar.Disabled = false;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            await Sesion.Instancia.CerrarAsync();
            Navegacion.Instancia.MostrarAviso("Tu cuenta fue eliminada. ¡Gracias por haber pasado por Bon&Bun!", TipoAviso.Informacion);
        }, "BotonPeligro");
    }
}
