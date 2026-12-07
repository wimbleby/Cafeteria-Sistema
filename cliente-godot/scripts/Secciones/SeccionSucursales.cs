using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>Sucursales: datos de contacto, ciudad y estado. Crearlas o cerrarlas es del superadministrador.</summary>
public partial class SeccionSucursales : VBoxContainer
{
    private VBoxContainer _filas = null!;

    private static bool Gestiona => Sesion.Instancia.Tiene("sucursales.gestionar");

    public override void _Ready()
    {
        _filas = GetNode<VBoxContainer>("%Filas");
        var nueva = GetNode<Button>("%Nueva");
        nueva.Visible = Gestiona;
        nueva.Pressed += () => Editar(null);
        _ = CargarAsync();
    }

    private async Task CargarAsync()
    {
        Ui.Limpiar(_filas);
        _filas.AddChild(new Cargando());
        var r = await new controlSucursales().listar();
        if (!IsInsideTree()) return;
        Ui.Limpiar(_filas);
        if (!r.Exito) { _filas.AddChild(Ui.AvisoError(r.Error!.Mensaje)); return; }
        foreach (var s in r.Valor!)
        {
            var datos = Ui.Columna(4, Ui.Fila(8, Ui.Texto(s.Nombre, "Subtitulo"), Ui.Insignia(s.Codigo, "InsigniaApagada")));
            var lugar = string.Join(", ", new[] { s.Direccion, s.Ciudad }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (lugar.Length > 0) datos.AddChild(Ui.Texto(lugar, "", true));
            var contacto = string.Join("   ", new[] { s.Telefono, s.Email }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (contacto.Length > 0) datos.AddChild(Ui.Texto(contacto, "TextoSecundario", true));
            var info = Ui.Fila(8, Ui.Texto($"{s.CantidadEmpleados} en el equipo · {(s.CantidadPreciosPropios == 0 ? "usa los precios de lista" : $"{s.CantidadPreciosPropios} precios propios")}", "TextoSecundario", true));
            if (!s.Activa) info.AddChild(Ui.Insignia("Cerrada", "InsigniaError"));
            datos.AddChild(info);
            var pedidos = new List<string>();
            if (s.CantidadMesas > 0) pedidos.Add($"{s.CantidadMesas} mesas");
            pedidos.Add(s.RetiroActivo ? "retiro por la app" : "sin retiro por la app");
            pedidos.Add(s.DeliveryActivo
                ? $"delivery hasta {Ui.Km(s.DeliveryRadioKm)}, envío {Ui.Precio(s.DeliveryCosto)}" + (s.DeliveryGratisDesde is { } g ? $" (gratis desde {Ui.Precio(g)})" : "")
                : "sin delivery");
            datos.AddChild(Ui.Texto(string.Join(" · ", pedidos), "TextoSecundario", true));
            if (s.DeliveryActivo && s.Latitud is null)
                datos.AddChild(Ui.Texto("No pudimos ubicar la sucursal en el mapa: revisá su dirección en «Retiro y delivery».", "TextoError", true));
            datos.SizeFlagsHorizontal = SizeFlags.ExpandFill;

            var panel = new PanelContainer { ThemeTypeVariation = "FilaLista" };
            var fila = Ui.Fila(14, datos);
            if (Sesion.Instancia.Tiene("precios.gestionar")) fila.AddChild(Ui.Boton("Retiro y delivery", () => EditarDelivery(s), "BotonSecundario"));
            if (Gestiona) fila.AddChild(Ui.Boton("Editar", () => Editar(s), "BotonSecundario"));
            foreach (var hijo in fila.GetChildren().OfType<Button>()) hijo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            panel.AddChild(fila);
            _filas.AddChild(panel);
        }
    }

    private void EditarDelivery(SucursalDetalleDto s)
    {
        var retiro = new CheckBox { Text = "Toma pedidos para retirar desde la app", ButtonPressed = s.RetiroActivo };
        var delivery = new CheckBox { Text = "Hace delivery", ButtonPressed = s.DeliveryActivo };
        var (cRadio, radio, eRadio) = Ui.Campo("Hasta cuántos km entrega", "4");
        radio.Text = s.DeliveryRadioKm.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        var (cCosto, costo, eCosto) = Ui.Campo("Costo del envío", "1500");
        costo.Text = Ui.PrecioEditable(s.DeliveryCosto);
        var (cGratis, gratis, eGratis) = Ui.Campo("Envío gratis desde (opcional)", "Vacío: siempre se cobra");
        gratis.Text = s.DeliveryGratisDesde is { } g ? Ui.PrecioEditable(g) : "";
        var (cLat, latitud, eLat) = Ui.Campo("Latitud (opcional)", "-38.7183");
        var (cLon, longitud, eLon) = Ui.Campo("Longitud (opcional)", "-62.2663");
        var ic = System.Globalization.CultureInfo.InvariantCulture;
        latitud.Text = s.Latitud?.ToString(ic) ?? "";
        longitud.Text = s.Longitud?.ToString(ic) ?? "";
        var ubicacion = s.Latitud is null
            ? "Todavía no está ubicada en el mapa. Si dejás la latitud y la longitud vacías, la buscamos por su dirección y ciudad."
            : "Ya está ubicada en el mapa. Si se muda, cargá las coordenadas nuevas (en Google Maps: clic derecho sobre el local y copiás los dos números).";
        var contenido = Ui.Columna(12, retiro, delivery,
            Ui.Fila(12, cRadio, cCosto), cGratis,
            Ui.Texto("Ubicación de la sucursal (para medir la distancia al cliente)", "Subtitulo"),
            Ui.Texto(ubicacion, "TextoSecundario", true),
            Ui.Fila(12, cLat, cLon));
        var modal = Modal.Abrir($"Retiro y delivery · {s.Nombre}", contenido, 560);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("radioKm", radio, eRadio).Agregar("costoEnvio", costo, eCosto).Agregar("gratisDesde", gratis, eGratis)
            .Agregar("latitud", latitud, eLat).Agregar("longitud", longitud, eLon);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton("Guardar", async () =>
        {
            formulario.Limpiar();
            decimal? Numero(LineEdit campo, string clave, bool coordenada = false)
            {
                if (string.IsNullOrWhiteSpace(campo.Text)) return null;
                var texto = campo.Text.Trim();
                // Las coordenadas se escriben con punto decimal (como en los mapas).
                var ok = coordenada
                    ? decimal.TryParse(texto.Replace(',', '.'), System.Globalization.NumberStyles.Number, ic, out var v)
                    : Ui.LeerPrecio(texto, out v);
                if (!ok) { formulario.MarcarCampo(clave, "Escribí un número."); throw new FormatException(); }
                return v;
            }
            decimal? radioKm, costoEnvio, gratisDesde, lat, lon;
            try
            {
                radioKm = Numero(radio, "radioKm");
                costoEnvio = Numero(costo, "costoEnvio");
                gratisDesde = Numero(gratis, "gratisDesde");
                lat = Numero(latitud, "latitud", true);
                lon = Numero(longitud, "longitud", true);
            }
            catch (FormatException) { return; }
            var r = await new controlSucursales().delivery(s.Id, new PeticionDeliverySucursal(RetiroActivo: retiro.ButtonPressed, DeliveryActivo: delivery.ButtonPressed, RadioKm: radioKm, CostoEnvio: costoEnvio, GratisDesde: gratisDesde, Latitud: lat, Longitud: lon));
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso("Retiro y delivery guardados.", TipoAviso.Exito);
            await CargarAsync();
        });
    }

    private void Editar(SucursalDetalleDto? s)
    {
        var (cCodigo, codigo, eCodigo) = Ui.Campo("Código", "NORTE");
        codigo.Text = s?.Codigo ?? "";
        codigo.Editable = s is null;
        var (cNombre, nombre, eNombre) = Ui.Campo("Nombre", "Bon&Bun Norte");
        nombre.Text = s?.Nombre ?? "";
        var (cDir, direccion, eDir) = Ui.Campo("Dirección (opcional)");
        direccion.Text = s?.Direccion ?? "";
        var (cCiudad, ciudad, eCiudad) = Ui.Campo("Ciudad (opcional)", "Bahía Blanca");
        ciudad.Text = s?.Ciudad ?? "";
        var (cTel, telefono, eTel) = Ui.Campo("Teléfono (opcional)");
        telefono.Text = s?.Telefono ?? "";
        var (cMail, email, eMail) = Ui.Campo("Email (opcional)");
        email.Text = s?.Email ?? "";
        var (cZona, zona, eZona) = Ui.Campo("Zona horaria", "America/Argentina/Buenos_Aires");
        zona.Text = s?.ZonaHoraria ?? "America/Argentina/Buenos_Aires";
        var activa = new CheckBox { Text = "Abierta (activa)", ButtonPressed = s?.Activa ?? true };

        var contenido = Ui.Columna(12, cCodigo,
            Ui.Texto(s is null ? "Mayúsculas, números o guion. No se puede cambiar después." : "El código no se puede cambiar.", "TextoSecundario", true),
            cNombre, cDir, cCiudad, cTel, cMail, cZona, activa);
        if (s is null)
            contenido.AddChild(Ui.Texto("Una sucursal nueva arranca con los precios de lista; después le cargás los propios desde Gestión > Catálogo.", "TextoSecundario", true));
        var modal = Modal.Abrir(s is null ? "Nueva sucursal" : "Editar sucursal", contenido, 520);
        var formulario = new Formulario(modal.ErrorGeneral, modal.ContenedorError)
            .Agregar("codigo", codigo, eCodigo).Agregar("nombre", nombre, eNombre).Agregar("direccion", direccion, eDir)
            .Agregar("ciudad", ciudad, eCiudad).Agregar("telefono", telefono, eTel).Agregar("email", email, eMail).Agregar("zonaHoraria", zona, eZona);
        modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
        modal.AgregarBoton(s is null ? "Crear sucursal" : "Guardar", async () =>
        {
            formulario.Limpiar();
            if (s is { Activa: true } && !activa.ButtonPressed
                && !await Modal.ConfirmarAsync("Cerrar sucursal", $"\"{s.Nombre}\" deja de aparecer en la carta y para elegir. Su historia se conserva.", "Cerrar sucursal", peligrosa: true))
                return;
            static string? Opcional(LineEdit c) => string.IsNullOrWhiteSpace(c.Text) ? null : c.Text.Trim();
            var cuerpo = new PeticionSucursal(Codigo: codigo.Text.Trim().ToUpperInvariant(), Nombre: nombre.Text.Trim(), Direccion: Opcional(direccion), Ciudad: Opcional(ciudad), Telefono: Opcional(telefono), Email: Opcional(email), ZonaHoraria: Opcional(zona), Activa: activa.ButtonPressed);
            var r = s is null
                ? await new controlSucursales().crear(cuerpo)
                : await new controlSucursales().actualizar(s.Id, cuerpo);
            if (!IsInstanceValid(modal)) return;
            if (!r.Exito) { formulario.Mostrar(r.Error!)?.GrabFocus(); return; }
            modal.Cerrar();
            Navegacion.Instancia.MostrarAviso(s is null ? $"Sucursal \"{r.Valor!.Nombre}\" creada." : "Sucursal guardada.", TipoAviso.Exito);
            await CargarAsync();
        });
    }
}
