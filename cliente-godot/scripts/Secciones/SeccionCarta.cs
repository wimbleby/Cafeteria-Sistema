using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BonBunCoffee.Componentes;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;
using Godot;

namespace BonBunCoffee.Secciones;

/// <summary>
/// La carta de una sucursal: categorías, fotos y precios de esa sucursal.
/// El cliente marca favoritos y arma su café para ver el precio (que
/// calcula el servidor). El equipo con permiso marca productos agotados.
/// </summary>
public partial class SeccionCarta : VBoxContainer
{
    private OptionButton _sucursal = null!;
    private Button _verPedido = null!;
    private LineEdit _busqueda = null!;
    private HFlowContainer _categorias = null!;
    private VBoxContainer _contenido = null!;
    private ScrollContainer _lista = null!;
    private CartaDto? _carta;
    private IReadOnlyList<SucursalCartaDto> _sucursales = [];
    private long? _categoriaElegida;
    private int _consulta;

    private static bool EsCliente => Sesion.Instancia.Perfil?.TipoCuenta == "CLIENTE";

    public override void _Ready()
    {
        _sucursal = GetNode<OptionButton>("%Sucursal");
        _busqueda = GetNode<LineEdit>("%Busqueda");
        _categorias = GetNode<HFlowContainer>("%Categorias");
        _contenido = GetNode<VBoxContainer>("%Contenido");
        _lista = GetNode<ScrollContainer>("%Lista");
        _busqueda.TextChanged += _ => Dibujar();
        var anchoPrevio = 0f;
        _lista.Resized += () =>
        {
            if (Mathf.Abs(_lista.Size.X - anchoPrevio) < 40) return;
            anchoPrevio = _lista.Size.X;
            Dibujar();
        };
        _sucursal.ItemSelected += indice => _ = CargarAsync(_sucursales[(int)indice].Id);
        _verPedido = GetNode<Button>("%VerPedido");
        _verPedido.Pressed += VentanaCarrito.Abrir;
        Carrito.Cambio += ActualizarBotonPedido;
        ActualizarBotonPedido();
        _ = IniciarAsync();
    }

    public override void _ExitTree() => Carrito.Cambio -= ActualizarBotonPedido;

    private void ActualizarBotonPedido()
    {
        if (!IsInstanceValid(_verPedido)) return;
        _verPedido.Visible = EsCliente && Carrito.Cantidad > 0;
        _verPedido.Text = $"Mi pedido ({Carrito.Cantidad})  ·  {Ui.Precio(Carrito.TotalEstimado)}";
    }

    private async Task IniciarAsync()
    {
        var sucursales = await Muestra.O("/api/v1/carta/sucursales", () => new controlCarta().sucursales());
        if (!IsInsideTree()) return;
        _sucursales = sucursales.Valor ?? [];
        await CargarAsync(null);
    }

    /// <summary>Sin sucursal: el servidor elige (la preferida del cliente o la del empleado).</summary>
    private async Task CargarAsync(long? sucursalId)
    {
        var consulta = ++_consulta;
        Ui.Limpiar(_contenido);
        _contenido.AddChild(new Cargando());
        var r = await Muestra.O("/api/v1/carta" + (sucursalId is { } id ? $"?sucursalId={id}" : ""), () => new controlCarta().obtener(sucursalId));
        if (consulta != _consulta || !IsInsideTree()) return;
        Ui.Limpiar(_contenido);
        if (!r.Exito)
        {
            _contenido.AddChild(Ui.AvisoError(r.Error!.Mensaje));
            return;
        }
        _carta = r.Valor!;
        _sucursal.Clear();
        for (var i = 0; i < _sucursales.Count; i++)
        {
            var s = _sucursales[i];
            _sucursal.AddItem(s.Ciudad is null ? s.Nombre : $"{s.Nombre} ({s.Ciudad})", i);
            if (s.Id == _carta.Sucursal.Id) _sucursal.Select(i);
        }
        _sucursal.Visible = _sucursales.Count > 1;
        ArmarCategorias();
        Dibujar();
    }

    private void ArmarCategorias()
    {
        Ui.Limpiar(_categorias);
        var grupo = new ButtonGroup();
        void Chip(string texto, long? id)
        {
            var b = new Button { Text = texto, ToggleMode = true, ButtonGroup = grupo, ThemeTypeVariation = "BotonSecundario", ButtonPressed = id == _categoriaElegida };
            b.Pressed += () => { _categoriaElegida = id; Dibujar(); };
            _categorias.AddChild(b);
        }
        Chip("Todo", null);
        if (EsCliente && _carta!.Categorias.Any(c => c.Productos.Any(p => p.EsFavorito)))
            Chip("Mis favoritos", -1);
        foreach (var c in _carta!.Categorias) Chip(c.Nombre, c.Id);
    }

    private void Dibujar()
    {
        if (_carta is null) return;
        Ui.Limpiar(_contenido);
        var filtro = Normalizar(_busqueda.Text);
        var hay = false;
        foreach (var categoria in _carta.Categorias)
        {
            if (_categoriaElegida is > 0 && categoria.Id != _categoriaElegida) continue;
            var productos = categoria.Productos
                .Where(p => _categoriaElegida != -1 || p.EsFavorito)
                .Where(p => filtro.Length == 0 || Normalizar(p.Nombre + " " + p.Descripcion).Contains(filtro))
                .ToList();
            if (productos.Count == 0) continue;
            hay = true;
            var titulo = Ui.Columna(2, Ui.Texto(categoria.Nombre, "Titulo"));
            if (categoria.Descripcion is { } d) titulo.AddChild(Ui.Texto(d, "TextoSecundario", true));
            _contenido.AddChild(titulo);
            var tarjetas = new HFlowContainer();
            tarjetas.AddThemeConstantOverride("h_separation", 16);
            tarjetas.AddThemeConstantOverride("v_separation", 16);
            foreach (var p in productos) tarjetas.AddChild(CrearTarjeta(p));
            _contenido.AddChild(tarjetas);
        }
        if (!hay)
            _contenido.AddChild(Ui.Texto(_carta.Categorias.Count == 0
                ? "Esta sucursal todavía no tiene productos en la carta."
                : "No hay productos que coincidan con la búsqueda.", "Subtitulo", true));
    }

    private Control CrearTarjeta(ProductoCartaDto p)
    {
        // Tantas columnas como entren (mínimo 190 px) y que la fila quede llena.
        var disponible = Mathf.Max(_lista.Size.X - 20, 160);
        var columnas = Mathf.Max(1, Mathf.FloorToInt((disponible + 16) / (190 + 16)));
        var ancho = Mathf.Min((disponible - 16 * (columnas - 1)) / columnas, 300);
        var panel = new PanelContainer
        {
            ThemeTypeVariation = "Tarjeta",
            CustomMinimumSize = new Vector2(ancho, 0),
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = p.Descripcion ?? "",
        };
        panel.AddThemeStyleboxOverride("panel", EstiloTarjeta());
        var columna = Ui.Columna(8);
        panel.AddChild(columna);
        var foto = new FotoProducto(p.Nombre, p.ImagenCodigo, new Vector2(ancho - 28, ancho - 28));
        if (!p.Disponible) foto.Modulate = new Color(1, 1, 1, 0.45f);
        columna.AddChild(foto);
        columna.AddChild(Ui.Texto(p.Nombre, "Subtitulo", true));
        columna.AddChild(Ui.Texto((p.Variantes.Count > 1 ? "desde " : "") + Ui.Precio(p.PrecioDesde), "", false));

        var insignias = new HFlowContainer();
        insignias.AddThemeConstantOverride("h_separation", 6);
        if (!p.Disponible) insignias.AddChild(Ui.Insignia("Agotado", "InsigniaError"));
        if (p.EsFavorito) insignias.AddChild(Ui.Insignia("Favorito", "InsigniaRosa"));
        if (insignias.GetChildCount() > 0) columna.AddChild(insignias);

        if (PuedeMarcarAgotado())
        {
            var b = Ui.Boton(p.Disponible ? "Marcar agotado" : "Volver a ofrecer", () => CambiarDisponibilidad(p), "BotonEnlace");
            b.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            columna.AddChild(b);
        }

        panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } or InputEventScreenTouch { Pressed: true })
                AbrirDetalle(p);
        };
        return panel;
    }

    private StyleBox? _estiloTarjeta;

    /// <summary>La tarjeta del tema con menos relleno (las de la carta son chicas).</summary>
    private StyleBox EstiloTarjeta()
    {
        if (_estiloTarjeta is not null) return _estiloTarjeta;
        var sb = (StyleBox)GetThemeStylebox("panel", "Tarjeta").Duplicate();
        sb.ContentMarginLeft = sb.ContentMarginRight = 14;
        sb.ContentMarginTop = 14;
        sb.ContentMarginBottom = 16;
        return _estiloTarjeta = sb;
    }

    private bool PuedeMarcarAgotado()
    {
        var s = Sesion.Instancia;
        return _carta is not null && s.Tiene("catalogo.disponibilidad")
               && (s.Tiene("sucursales.todas") || s.Perfil!.Sucursales.Any(x => x.Id == _carta.Sucursal.Id));
    }

    private async void CambiarDisponibilidad(ProductoCartaDto p)
    {
        string? motivo = null;
        if (p.Disponible)
        {
            var (cMotivo, campo, _) = Ui.Campo("Motivo (opcional)", "Se terminaron las de hoy");
            var modal = Modal.Abrir($"Marcar \"{p.Nombre}\" como agotado", Ui.Columna(12,
                Ui.Texto($"Deja de ofrecerse en {_carta!.Sucursal.Nombre} hasta que lo vuelvas a habilitar. Las demás sucursales no cambian.", "", true),
                cMotivo), 480);
            var confirmado = new TaskCompletionSource<bool>();
            modal.AlCerrar += () => confirmado.TrySetResult(false);
            modal.AgregarBoton("Cancelar", modal.Cerrar, "BotonSecundario");
            modal.AgregarBoton("Marcar agotado", () => { motivo = campo.Text; confirmado.TrySetResult(true); modal.Cerrar(); });
            if (!await confirmado.Task) return;
        }
        var r = await new controlCatalogo().cambiarDisponibilidad(_carta!.Sucursal.Id, p.Id, new PeticionDisponibilidad(Disponible: !p.Disponible, Motivo: string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim()));
        if (!IsInsideTree()) return;
        if (!r.Exito) { Navegacion.Instancia.MostrarAviso(r.Error!.Mensaje, TipoAviso.Error); return; }
        Navegacion.Instancia.MostrarAviso(p.Disponible ? $"\"{p.Nombre}\" quedó como agotado." : $"\"{p.Nombre}\" se ofrece de nuevo.", TipoAviso.Exito);
        await CargarAsync(_carta.Sucursal.Id);
    }

    // =================================================================
    // Detalle: elegir tamaño y complementos y ver el precio del servidor
    // =================================================================

    private void AbrirDetalle(ProductoCartaDto p)
    {
        var sucursal = _carta!.Sucursal;
        var sucursalId = sucursal.Id;
        var contenido = Ui.Columna(14);
        var foto = new FotoProducto(p.Nombre, p.ImagenCodigo, new Vector2(220, 220)) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        contenido.AddChild(foto);
        if (p.Descripcion is { } desc) contenido.AddChild(Ui.Texto(desc, "", true));
        if (!p.Disponible)
            contenido.AddChild(Ui.Texto("Hoy no está disponible en esta sucursal" + (p.MotivoNoDisponible is { } m ? $": {m}" : "."), "TextoError", true));

        var tomaPedidos = sucursal.RetiroActivo || sucursal.DeliveryActivo;
        var puedePedir = EsCliente && !Sesion.Instancia.EnMuestra && Sesion.Instancia.Tiene("pedidos.propios");
        var armador = new ArmadorProducto(p, sucursalId, conNotas: puedePedir && tomaPedidos);
        contenido.AddChild(armador.Vista);
        if (puedePedir && !tomaPedidos)
            contenido.AddChild(Ui.Texto($"{sucursal.Nombre} no está tomando pedidos por la app en este momento.", "TextoSecundario", true));

        var modal = Modal.Abrir(p.Nombre, contenido, 560);

        if (EsCliente && !Sesion.Instancia.EnMuestra)
        {
            var esFavorito = p.EsFavorito;
            Button? fav = null;
            fav = modal.AgregarBoton(esFavorito ? "Quitar de favoritos" : "Agregar a favoritos", async () =>
            {
                fav!.Disabled = true;
                var cuenta = new controlMiCuenta();
                var r = esFavorito ? await cuenta.quitarFavorito(p.Id) : await cuenta.agregarFavorito(p.Id);
                if (!IsInstanceValid(fav)) return;
                fav.Disabled = false;
                if (!r.Exito) { modal.MostrarError(r.Error!.Mensaje); return; }
                esFavorito = !esFavorito;
                fav.Text = esFavorito ? "Quitar de favoritos" : "Agregar a favoritos";
                Navegacion.Instancia.MostrarAviso(esFavorito ? $"\"{p.Nombre}\" está en tus favoritos." : $"Quitaste \"{p.Nombre}\" de tus favoritos.", TipoAviso.Exito);
            }, "BotonSecundario");
            modal.AlCerrar += () =>
            {
                if (esFavorito != p.EsFavorito && IsInsideTree()) _ = CargarAsync(sucursalId);
            };
        }
        if (puedePedir && tomaPedidos && p.Disponible)
        {
            modal.AgregarBoton("Cerrar", modal.Cerrar, "BotonSecundario");
            var agregar = modal.AgregarBoton("Agregar al pedido", async () =>
            {
                var item = armador.Elegido();
                if (!Carrito.Agregar(sucursalId, item))
                {
                    var otra = _sucursales.FirstOrDefault(x => x.Id == Carrito.SucursalId)?.Nombre ?? "otra sucursal";
                    if (!await Modal.ConfirmarAsync("Tu pedido es de otra sucursal",
                            $"Ya tenés productos de {otra}. Un pedido es de una sola sucursal: ¿lo vaciamos y empezás uno nuevo en {sucursal.Nombre}?",
                            "Empezar uno nuevo"))
                        return;
                    Carrito.Vaciar();
                    Carrito.Agregar(sucursalId, item);
                }
                if (IsInstanceValid(modal)) modal.Cerrar();
                Navegacion.Instancia.MostrarAviso($"Sumaste {item.Descripcion} a tu pedido.", TipoAviso.Exito);
            });
            agregar.Disabled = true;
            armador.Cotizado += () => { if (IsInstanceValid(agregar)) agregar.Disabled = !armador.Valido; };
        }
        else
        {
            modal.AgregarBoton("Cerrar", modal.Cerrar);
        }
    }

    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sb = new StringBuilder();
        foreach (var c in texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}
