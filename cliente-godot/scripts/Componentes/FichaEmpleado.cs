using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Campos de la ficha del empleado (datos reales y, con permiso, de salud).
/// Se usan en el alta de empleados y en la ventana "Ficha del empleado".
/// </summary>
public sealed class CamposFicha
{
    private readonly List<(string Clave, Control Campo, Label Error)> _campos = [];
    private readonly LineEdit _dni, _cuil, _nacimiento, _nacionalidad, _domicilio, _localidad, _emNombre, _emVinculo, _emTelefono;
    private readonly LineEdit? _obraSocial, _obraNumero, _observaciones, _aptoVence;
    private readonly OptionButton? _grupo;

    public static readonly string[] Grupos = ["0+", "0-", "A+", "A-", "B+", "B-", "AB+", "AB-"];

    public VBoxContainer Vista { get; } = Ui.Columna(12);
    public bool ConSalud { get; }

    public CamposFicha(bool conSalud, FichaEmpleadoDto? actual, bool editable = true)
    {
        ConSalud = conSalud;
        LineEdit Campo(string clave, string etiqueta, string ayuda, string? valor, out VBoxContainer contenedor)
        {
            var (c, l, e) = Ui.Campo(etiqueta, ayuda);
            l.Text = valor ?? "";
            l.Editable = editable;
            _campos.Add((clave, l, e));
            contenedor = c;
            return l;
        }

        Vista.AddChild(Ui.Texto("Datos personales", "Titulo"));
        _dni = Campo("dni", "DNI", "30.123.456", actual?.Dni, out var cDni);
        _dni.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number;
        _cuil = Campo("cuil", "CUIL (opcional)", "20-30123456-3", actual?.Cuil, out var cCuil);
        _nacimiento = Campo("fechaNacimiento", "Fecha de nacimiento", "dd/mm/aaaa", actual?.FechaNacimiento?.ToString("dd/MM/yyyy"), out var cNac);
        _nacionalidad = Campo("nacionalidad", "Nacionalidad (opcional)", "Argentina", actual?.Nacionalidad, out var cNacio);
        _domicilio = Campo("domicilio", "Domicilio", "Calle y número, piso/depto", actual?.Domicilio, out var cDom);
        _localidad = Campo("localidad", "Localidad", "Ciudad", actual?.Localidad, out var cLoc);
        Vista.AddChild(Fila(cDni, cCuil));
        Vista.AddChild(Fila(cNac, cNacio));
        Vista.AddChild(Fila(cDom, cLoc));

        Vista.AddChild(Ui.Texto("Contacto de emergencia", "Titulo"));
        _emNombre = Campo("emergenciaNombre", "Nombre", "A quién llamar", actual?.EmergenciaNombre, out var cEmN);
        _emVinculo = Campo("emergenciaVinculo", "Vínculo (opcional)", "Madre, pareja…", actual?.EmergenciaVinculo, out var cEmV);
        _emTelefono = Campo("emergenciaTelefono", "Teléfono", "+54 351 555-1234", actual?.EmergenciaTelefono, out var cEmT);
        _emTelefono.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Phone;
        Vista.AddChild(Fila(cEmN, cEmV));
        Vista.AddChild(cEmT);

        if (!conSalud) return;
        var titulo = Ui.Fila(8, Ui.Texto("Salud", "Titulo"), Ui.Insignia("Confidencial", "InsigniaRosa"));
        Vista.AddChild(titulo);
        Vista.AddChild(Ui.Texto("Solo lo ve quien tiene el permiso de datos sensibles, y cada consulta queda registrada en Auditoría.", "TextoSecundario", true));
        _grupo = new OptionButton { CustomMinimumSize = new Vector2(0, 46), Disabled = !editable };
        _grupo.AddItem("Sin cargar", 0);
        for (var i = 0; i < Grupos.Length; i++)
        {
            _grupo.AddItem(Grupos[i], i + 1);
            if (actual?.GrupoSanguineo == Grupos[i]) _grupo.Select(i + 1);
        }
        var eGrupo = Ui.Texto("", "TextoError", true);
        eGrupo.Visible = false;
        _campos.Add(("grupoSanguineo", _grupo, eGrupo));
        _aptoVence = Campo("aptoMedicoVence", "Apto médico vence (opcional)", "dd/mm/aaaa", actual?.AptoMedicoVence?.ToString("dd/MM/yyyy"), out var cApto);
        _obraSocial = Campo("obraSocial", "Obra social / prepaga", "OSDE, PAMI…", actual?.ObraSocial, out var cOS);
        _obraNumero = Campo("obraSocialNumero", "N.º de afiliado", "", actual?.ObraSocialNumero, out var cON);
        _observaciones = Campo("saludObservaciones", "Alergias o condiciones a tener en cuenta (opcional)", "Solo lo necesario para una emergencia",
            actual?.SaludObservaciones, out var cObs);
        Vista.AddChild(Fila(Ui.Columna(6, Ui.Texto("Grupo sanguíneo y factor", "EtiquetaCampo"), _grupo, eGrupo), cApto));
        Vista.AddChild(Fila(cOS, cON));
        Vista.AddChild(cObs);
    }

    private static HFlowContainer Fila(params Control[] hijos)
    {
        var f = new HFlowContainer();
        f.AddThemeConstantOverride("h_separation", 12);
        f.AddThemeConstantOverride("v_separation", 12);
        foreach (var h in hijos)
        {
            h.CustomMinimumSize = new Vector2(250, h.CustomMinimumSize.Y);
            h.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            f.AddChild(h);
        }
        return f;
    }

    public void Registrar(Formulario formulario)
    {
        foreach (var (clave, campo, error) in _campos) formulario.Agregar(clave, campo, error);
    }

    private static string? Texto(LineEdit? l) => l is null || string.IsNullOrWhiteSpace(l.Text) ? null : l.Text.Trim();

    /// <summary>Los datos para enviar, o null si alguna fecha está mal escrita (la marca en el formulario).</summary>
    public PeticionFichaEmpleado? Datos(Formulario formulario)
    {
        var ok = true;
        DateOnly? Fecha(LineEdit? l, string clave)
        {
            if (l is null) return null;
            if (Ui.LeerFecha(l.Text, out var f)) return f;
            formulario.MarcarCampo(clave, "Escribí la fecha como dd/mm/aaaa.");
            ok = false;
            return null;
        }
        var nacimiento = Fecha(_nacimiento, "fechaNacimiento");
        var apto = Fecha(_aptoVence, "aptoMedicoVence");
        if (!ok) return null;
        return new PeticionFichaEmpleado(
            Dni: Texto(_dni), Cuil: Texto(_cuil), FechaNacimiento: nacimiento,
            Nacionalidad: Texto(_nacionalidad), Domicilio: Texto(_domicilio), Localidad: Texto(_localidad),
            EmergenciaNombre: Texto(_emNombre), EmergenciaVinculo: Texto(_emVinculo), EmergenciaTelefono: Texto(_emTelefono),
            GrupoSanguineo: _grupo is { Selected: > 0 } g ? Grupos[g.Selected - 1] : null,
            ObraSocial: Texto(_obraSocial), ObraSocialNumero: Texto(_obraNumero), SaludObservaciones: Texto(_observaciones),
            AptoMedicoVence: apto);
    }
}

/// <summary>Un documento elegido para adjuntar (todavía no subido).</summary>
public sealed record DocumentoElegido(string Tipo, byte[] Datos, string Nombre, string Mime);

/// <summary>Documentos de la ficha: elegir archivos, subirlos, descargarlos y borrarlos.</summary>
public static class DocumentosEmpleado
{
    public const int TamanoMaximo = 5 * 1024 * 1024;

    public static string NombreTipo(string tipo) => tipo switch
    {
        "DNI" => "Foto del DNI",
        "FICHA_MEDICA" => "Ficha médica / apto",
        "CURRICULUM" => "Currículum",
        _ => "Otro documento",
    };

    /// <summary>Tipos que puede adjuntar quien está usando la app.</summary>
    public static IEnumerable<string> Tipos(bool conSalud) =>
        conSalud ? ["DNI", "CURRICULUM", "FICHA_MEDICA", "OTRO"] : ["DNI", "CURRICULUM", "OTRO"];

    public static string Tamano(int bytes) => bytes >= 1024 * 1024 ? $"{bytes / 1048576.0:0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    /// <summary>Selector de archivos para PDF o imagen (hasta 5 MB).</summary>
    public static void Elegir(Node padre, string tipo, Action<DocumentoElegido> alElegir)
    {
        var dialogo = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Title = "Elegí el archivo: " + NombreTipo(tipo),
            Filters = ["*.pdf, *.png, *.jpg, *.jpeg, *.webp ; PDF o imagen"],
        };
        dialogo.FileSelected += ruta =>
        {
            dialogo.QueueFree();
            var datos = Godot.FileAccess.GetFileAsBytes(ruta);
            if (datos.Length == 0) { Navegacion.Instancia.MostrarAviso("No se pudo leer el archivo.", TipoAviso.Error); return; }
            if (datos.Length > TamanoMaximo) { Navegacion.Instancia.MostrarAviso("El archivo pesa más de 5 MB. Escanealo con menos resolución.", TipoAviso.Error); return; }
            var mime = ruta.GetExtension().ToLowerInvariant() switch
            {
                "pdf" => "application/pdf",
                "png" => "image/png",
                "webp" => "image/webp",
                _ => "image/jpeg",
            };
            alElegir(new DocumentoElegido(tipo, datos, ruta.GetFile(), mime));
        };
        dialogo.Canceled += () => dialogo.QueueFree();
        padre.AddChild(dialogo);
        dialogo.PopupCentered(new Vector2I(820, 560));
    }

    public static Task<Resultado<DocumentoEmpleadoDto>> SubirAsync(long usuarioId, DocumentoElegido d) =>
        new controlPersonal().subirDocumento(usuarioId, d.Tipo, null, d.Nombre, d.Datos);

    /// <summary>Descarga el documento y pregunta dónde guardarlo (no deja copias en otro lado).</summary>
    public static async Task DescargarAsync(Node padre, DocumentoEmpleadoDto d)
    {
        var archivo = await new controlPersonal().descargar(d.Id);
        var datos = archivo.Exito ? archivo.Valor!.Contenido : null;
        if (datos is null) { Navegacion.Instancia.MostrarAviso("No se pudo descargar el documento.", TipoAviso.Error); return; }
        if (!GodotObject.IsInstanceValid(padre)) return;
        var dialogo = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.SaveFile,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Title = "Guardar " + NombreTipo(d.Tipo),
            CurrentFile = d.NombreArchivo,
        };
        dialogo.FileSelected += ruta =>
        {
            dialogo.QueueFree();
            using (var archivo = Godot.FileAccess.Open(ruta, Godot.FileAccess.ModeFlags.Write))
            {
                if (archivo is null) { Navegacion.Instancia.MostrarAviso("No se pudo guardar ahí. Probá en otra carpeta.", TipoAviso.Error); return; }
                archivo.StoreBuffer(datos);
            }
            Navegacion.Instancia.MostrarAviso("Documento guardado.", TipoAviso.Exito);
            OS.ShellOpen(ruta);
        };
        dialogo.Canceled += () => dialogo.QueueFree();
        padre.AddChild(dialogo);
        dialogo.PopupCentered(new Vector2I(820, 560));
    }
}

/// <summary>Ventana "Ficha del empleado": datos reales, salud y documentos.</summary>
public static class VentanaFichaEmpleado
{
    public static async Task AbrirAsync(long usuarioId, Action? alCambiar = null)
    {
        var r = await new controlPersonal().ficha(usuarioId);
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        var f = r.Valor!;
        var contenido = Ui.Columna(14);
        var modal = Modal.Abrir("Ficha de " + f.NombreCompleto, contenido, 760);

        var resumen = new HFlowContainer();
        resumen.AddThemeConstantOverride("h_separation", 8);
        resumen.AddThemeConstantOverride("v_separation", 8);
        resumen.AddChild(Ui.Insignia("Legajo " + f.Legajo, "InsigniaApagada"));
        if (f.FechaIngreso is { } ingreso) resumen.AddChild(Ui.Insignia($"Ingresó el {ingreso:dd/MM/yyyy}", "InsigniaApagada"));
        if (f.Edad is { } edad) resumen.AddChild(Ui.Insignia($"{edad} años", "InsigniaApagada"));
        if (f.AptoVencido) resumen.AddChild(Ui.Insignia("Apto médico vencido", "InsigniaError"));
        resumen.AddChild(f.Faltantes.Count == 0
            ? Ui.Insignia("Ficha completa", "InsigniaRosa")
            : Ui.Insignia($"Falta: {string.Join(", ", f.Faltantes)}", "InsigniaError"));
        contenido.AddChild(Ui.Columna(6, Ui.Texto($"{f.Email}{(f.Telefono is null ? "" : " · " + f.Telefono)}", "TextoSecundario", true), resumen));

        var campos = new CamposFicha(f.VeSalud, f, f.PuedeEditar);
        contenido.AddChild(campos.Vista);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError);
        campos.Registrar(formulario);

        contenido.AddChild(Ui.Texto("Documentos", "Titulo"));
        contenido.AddChild(Ui.Texto("PDF o imagen (PNG, JPG), hasta 5 MB. Se guardan en el servidor; al descargarlos elegís dónde.", "TextoSecundario", true));
        var lista = Ui.Columna(8);
        contenido.AddChild(lista);
        var documentos = f.Documentos.ToList();
        var cambio = false;

        void Pintar()
        {
            Ui.Limpiar(lista);
            if (documentos.Count == 0) lista.AddChild(Ui.Texto("Todavía no hay documentos.", "TextoSecundario"));
            foreach (var d in documentos)
            {
                var doc = d;
                var datos = Ui.Columna(2, Ui.Texto(DocumentosEmpleado.NombreTipo(d.Tipo), "Subtitulo"),
                    Ui.Texto($"{d.NombreArchivo} · {DocumentosEmpleado.Tamano(d.TamanoBytes)} · {Ui.Fecha(d.SubidoEn, false)}"
                             + (d.SubidoPor is null ? "" : $" · {d.SubidoPor}"), "TextoSecundario", true));
                datos.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var fila = Ui.Fila(8, datos, Ui.Boton("Descargar", () => _ = DocumentosEmpleado.DescargarAsync(modal, doc), "BotonSecundario"));
                if (f.PuedeEditar)
                    fila.AddChild(Ui.Boton("Borrar", async () =>
                    {
                        if (!await Modal.ConfirmarAsync("Borrar documento", $"Se borra «{doc.NombreArchivo}» del servidor. No se puede deshacer.", "Borrar", true)) return;
                        var b = await new controlPersonal().borrarDocumento(doc.Id);
                        if (!b.Exito) { Navegacion.Instancia.MostrarAviso(b.Error!.Mensaje, TipoAviso.Error); return; }
                        documentos.Remove(doc);
                        cambio = true;
                        if (GodotObject.IsInstanceValid(lista)) Pintar();
                    }, "BotonPeligro"));
                var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
                panel.AddChild(fila);
                lista.AddChild(panel);
            }
        }
        Pintar();

        if (f.PuedeEditar)
        {
            var adjuntar = new HFlowContainer();
            adjuntar.AddThemeConstantOverride("h_separation", 8);
            adjuntar.AddThemeConstantOverride("v_separation", 8);
            foreach (var tipo in DocumentosEmpleado.Tipos(f.VeSalud))
            {
                var t = tipo;
                adjuntar.AddChild(Ui.Boton("Adjuntar " + DocumentosEmpleado.NombreTipo(t).ToLowerInvariant(), () =>
                    DocumentosEmpleado.Elegir(modal, t, async elegido =>
                    {
                        var s = await DocumentosEmpleado.SubirAsync(usuarioId, elegido);
                        if (!s.Exito) { Navegacion.Instancia.MostrarAviso(s.Error!.Mensaje, TipoAviso.Error); return; }
                        documentos.Insert(0, s.Valor!);
                        cambio = true;
                        Navegacion.Instancia.MostrarAviso("Documento adjuntado.", TipoAviso.Exito);
                        if (GodotObject.IsInstanceValid(lista)) Pintar();
                    }), "BotonSecundario"));
            }
            contenido.AddChild(adjuntar);
        }

        modal.AlCerrar += () => { if (cambio) alCambiar?.Invoke(); };
        modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
        if (!f.PuedeEditar) return;
        Button? guardar = null;
        guardar = modal.AgregarBoton("Guardar ficha", async () =>
        {
            formulario.Limpiar();
            if (campos.Datos(formulario) is not { } datos) return;
            guardar!.Disabled = true;
            var g = await new controlPersonal().guardarFicha(usuarioId, datos);
            if (!GodotObject.IsInstanceValid(modal)) return;
            guardar.Disabled = false;
            if (!g.Exito) { formulario.Mostrar(g.Error!)?.GrabFocus(); return; }
            cambio = true;
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Ficha guardada.", TipoAviso.Exito);
        });
    }
}
