
namespace BonBun.Control.Servicios;

/// <summary>
/// Convierte lo que pide la app (producto, tamaño, opciones, cantidad) en
/// ítems de pedido con nombre y precio del momento, usando los precios de la
/// sucursal. Valida que todo esté activo, disponible y bien combinado.
/// </summary>
public sealed class ArmadorItems
{
    // Atributos de instancia
    private readonly modeloCatalogo catalogo;

    // Constructores
    public ArmadorItems(
        modeloCatalogo catalogo)
    {
        this.catalogo = catalogo;
    }

    public const int MaximoItemsPorPeticion = 50;

    public async Task<(List<PedidoItem> Items, ErroresValidacion Errores)> armar(
        long sucursalId, IReadOnlyList<PeticionItemPedido> pedidos, int ronda, long? usuarioId, DateTime ahora)
    {
        var errores = new ErroresValidacion();
        var items = new List<PedidoItem>();
        if (pedidos.Count > MaximoItemsPorPeticion)
        {
            errores.Agregar("items", $"Se pueden agregar hasta {MaximoItemsPorPeticion} productos por vez.");
            return (items, errores);
        }

        var categorias = (await catalogo.listarCategorias()).ToDictionary(c => c.Id);
        var productos = (await catalogo.listarProductos()).ToDictionary(p => p.Id);
        var variantes = (await catalogo.listarVariantes()).ToDictionary(v => v.Id);
        var productoGrupos = await catalogo.listarProductoGrupos();
        var grupos = (await catalogo.listarGrupos()).ToDictionary(g => g.Id);
        var complementos = (await catalogo.listarComplementos()).ToDictionary(c => c.Id);
        var preciosVariantes = await catalogo.preciosVariantes(sucursalId);
        var preciosComplementos = await catalogo.preciosComplementos(sucursalId);
        var disponibilidad = await catalogo.disponibilidad(sucursalId);

        foreach (var p in pedidos)
        {
            if (p.ProductoId is not { } productoId || !productos.TryGetValue(productoId, out var producto)
                || !producto.Activo || !categorias.TryGetValue(producto.CategoriaId, out var categoria) || !categoria.Activa)
            {
                errores.Agregar("items", "Uno de los productos ya no está en la carta.");
                continue;
            }
            if (disponibilidad.TryGetValue(productoId, out var estado) && !estado.Disponible)
            {
                errores.Agregar("items", $"\"{producto.Nombre}\" está agotado en esta sucursal" + (estado.Motivo is { } m ? $" ({m})." : "."));
                continue;
            }
            if (p.VarianteId is not { } varianteId || !variantes.TryGetValue(varianteId, out var variante)
                || variante.ProductoId != productoId || !variante.Activa)
            {
                errores.Agregar("items", $"Elegí un tamaño válido para \"{producto.Nombre}\".");
                continue;
            }
            if (p.Notas is { Length: > 200 })
            {
                errores.Agregar("items", $"La aclaración de \"{producto.Nombre}\" no puede superar los 200 caracteres.");
                continue;
            }

            var gruposProducto = productoGrupos.Where(pg => pg.ProductoId == productoId).OrderBy(pg => pg.Orden)
                .Select(pg => grupos.GetValueOrDefault(pg.GrupoId))
                .Where(g => g is { Activo: true } && complementos.Values.Any(c => c.GrupoId == g.Id && c.Activo))
                .Select(g => new ReglaGrupo(g!.Id, g.Nombre, g.Minimo, g.Maximo)).ToList();
            var elegidas = new List<OpcionElegida>();
            var opcionInvalida = false;
            foreach (var id in p.ComplementoIds ?? [])
            {
                if (!complementos.TryGetValue(id, out var c) || !c.Activo || grupos.GetValueOrDefault(c.GrupoId) is not { Activo: true })
                {
                    opcionInvalida = true;
                    break;
                }
                elegidas.Add(new OpcionElegida(c.Id, c.GrupoId, c.Nombre,
                    preciosComplementos.TryGetValue(c.Id, out var pc) ? pc : c.PrecioLista));
            }
            if (opcionInvalida)
            {
                errores.Agregar("items", $"Alguna opción elegida para \"{producto.Nombre}\" ya no está disponible.");
                continue;
            }

            var precioVariante = preciosVariantes.TryGetValue(variante.Id, out var pv) ? pv : variante.PrecioLista;
            var (cotizacion, problemas) = CalculadoraPrecios.Cotizar(producto.Nombre, variante.Nombre, precioVariante,
                gruposProducto, elegidas, p.Cantidad ?? 1);
            if (cotizacion is null)
            {
                foreach (var problema in problemas) errores.Agregar("items", $"{producto.Nombre}: {problema}");
                continue;
            }

            items.Add(new PedidoItem
            {
                Ronda = ronda,
                ProductoId = producto.Id,
                VarianteId = variante.Id,
                NombreProducto = producto.Nombre,
                NombreVariante = variante.Nombre,
                Sector = producto.Sector,
                Estado = EstadosItem.Inicial(producto.Sector),
                ListoEn = EstadosItem.Inicial(producto.Sector) == EstadosItem.Listo ? ahora : null,
                PrecioUnitario = cotizacion.PrecioUnitario,
                Cantidad = cotizacion.Cantidad,
                Subtotal = cotizacion.Total,
                Notas = string.IsNullOrWhiteSpace(p.Notas) ? null : p.Notas.Trim(),
                CreadoEn = ahora,
                CreadoPorId = usuarioId,
                Complementos = elegidas.Select(o => new PedidoItemComplemento
                {
                    ComplementoId = o.Id,
                    Nombre = o.Nombre,
                    Precio = ReglasPrecio.Redondear(o.Precio),
                }).ToList(),
            });
        }
        return (items, errores);
    }
}
