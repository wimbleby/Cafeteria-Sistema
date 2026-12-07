using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BonBunCoffee.Modelos;
using BonBunCoffee.Nucleo;

namespace BonBunCoffee.Componentes;

/// <summary>Nombres para mostrar de canales, estados y acciones de los pedidos.</summary>
public static class TextosPedido
{
    public static string Canal(string canal) => canal switch
    {
        "SALON" => "Salón",
        "MOSTRADOR" => "Mostrador",
        "RETIRO" => "Para retirar",
        "DELIVERY" => "Delivery",
        _ => canal,
    };

    public static string Estado(string estado) => estado switch
    {
        "ABIERTO" => "Abierto",
        "CUENTA_PEDIDA" => "Cuenta pedida",
        "PENDIENTE" => "Por aceptar",
        "CONFIRMADO" => "Confirmado",
        "EN_PREPARACION" => "En preparación",
        "LISTO" => "Listo",
        "EN_CAMINO" => "En camino",
        "ENTREGADO" => "Entregado",
        "CERRADO" => "Cerrado",
        "CANCELADO" => "Cancelado",
        "RECHAZADO" => "Rechazado",
        _ => estado,
    };

    /// <summary>Cómo lo ve el cliente en "Mis pedidos".</summary>
    public static string EstadoParaCliente(string estado, string canal) => estado switch
    {
        "PENDIENTE" => "Esperando que el local lo acepte",
        "CONFIRMADO" => "Aceptado: enseguida lo preparamos",
        "EN_PREPARACION" => "Lo estamos preparando",
        "LISTO" => canal == "RETIRO" ? "¡Listo! Ya podés pasar a buscarlo" : "Listo: sale en un momento",
        "EN_CAMINO" => "Va en camino",
        "ENTREGADO" => "Entregado",
        "CANCELADO" => "Cancelado",
        "RECHAZADO" => "El local no pudo tomarlo",
        _ => Estado(estado),
    };

    /// <summary>Texto del botón que pasa el pedido a ese estado.</summary>
    public static string Accion(string estado, string canal) => estado switch
    {
        "CONFIRMADO" => "Aceptar",
        "RECHAZADO" => "Rechazar",
        "EN_PREPARACION" => "En preparación",
        "LISTO" => canal == "RETIRO" ? "Listo para retirar" : "Listo",
        "EN_CAMINO" => "Salió a entregar",
        "ENTREGADO" => "Entregado",
        "CUENTA_PEDIDA" => "Pedir la cuenta",
        "CERRADO" => "Cerrar mesa",
        "ABIERTO" => "Reabrir mesa",
        "CANCELADO" => "Cancelar pedido",
        _ => Estado(estado),
    };

    public static string Insignia(string estado) => estado switch
    {
        "PENDIENTE" or "CUENTA_PEDIDA" => "InsigniaRosa",
        "CANCELADO" or "RECHAZADO" => "InsigniaError",
        "ENTREGADO" or "CERRADO" => "InsigniaApagada",
        _ => "Insignia",
    };

    public static bool EsFinal(string estado) => estado is "ENTREGADO" or "CERRADO" or "CANCELADO" or "RECHAZADO";

    // Copia de MaquinaEstadosPedido (backend): solo para el botón rápido del tablero.
    // Lo que vale es lo que responde el servidor.
    private static readonly Dictionary<string, string[]> Secuencias = new()
    {
        ["SALON"] = ["ABIERTO", "CUENTA_PEDIDA", "CERRADO"],
        ["MOSTRADOR"] = ["CONFIRMADO", "EN_PREPARACION", "LISTO", "ENTREGADO"],
        ["RETIRO"] = ["PENDIENTE", "CONFIRMADO", "EN_PREPARACION", "LISTO", "ENTREGADO"],
        ["DELIVERY"] = ["PENDIENTE", "CONFIRMADO", "EN_PREPARACION", "LISTO", "EN_CAMINO", "ENTREGADO"],
    };

    public static string? Siguiente(string canal, string estado)
    {
        if (!Secuencias.TryGetValue(canal, out var s)) return null;
        var i = Array.IndexOf(s, estado);
        return i >= 0 && i < s.Length - 1 ? s[i + 1] : null;
    }

    public static string Hace(DateTime utc)
    {
        var minutos = (int)Math.Max(0, (DateTime.UtcNow - utc).TotalMinutes);
        if (minutos < 1) return "recién";
        if (minutos < 60) return $"hace {minutos} min";
        var horas = minutos / 60;
        return horas < 24 ? $"hace {horas} h {minutos % 60:00} min" : Ui.Fecha(utc);
    }

    public static string Productos(int cantidad) => cantidad == 1 ? "1 producto" : $"{cantidad} productos";

    /// <summary>Estado de un producto en barra o cocina.</summary>
    public static string EstadoItem(string estado) => estado switch
    {
        "PENDIENTE" => "Por preparar",
        "EN_PREPARACION" => "Preparando",
        "LISTO" => "Listo",
        "ENTREGADO" => "Entregado",
        _ => estado,
    };

    public static readonly string[] Medios = ["EFECTIVO", "DEBITO", "CREDITO", "TRANSFERENCIA", "QR", "NFC"];

    public static string Medio(string medio) => medio switch
    {
        "EFECTIVO" => "Efectivo",
        "DEBITO" => "Débito",
        "CREDITO" => "Crédito",
        "TRANSFERENCIA" => "Transferencia",
        "QR" => "QR",
        "NFC" => "NFC (sin contacto)",
        _ => medio,
    };

    /// <summary>"8 min", "1 h 05 min": cuánto hace, corto (para las comandas).</summary>
    public static string Espera(DateTime utc)
    {
        var minutos = (int)Math.Max(0, (DateTime.UtcNow - utc).TotalMinutes);
        return minutos < 60 ? $"{minutos} min" : $"{minutos / 60} h {minutos % 60:00} min";
    }
}

/// <summary>Sucursales en las que trabaja el usuario (todas, si tiene "sucursales.todas").</summary>
public static class SucursalesDeTrabajo
{
    /// <summary>La última elegida en esta sesión (para no tener que elegirla en cada pantalla).</summary>
    public static long? Ultima { get; set; }

    public static async Task<List<(long Id, string Nombre)>> CargarAsync()
    {
        var sesion = Sesion.Instancia;
        if (sesion.Tiene("sucursales.todas"))
        {
            var r = await Muestra.O("/api/v1/carta/sucursales", () => new controlCarta().sucursales());
            return (r.Valor ?? []).Select(s => (s.Id, s.Ciudad is null ? s.Nombre : $"{s.Nombre} ({s.Ciudad})")).ToList();
        }
        return (sesion.Perfil?.Sucursales ?? []).OrderByDescending(s => s.EsPrincipal).Select(s => (s.Id, s.Nombre)).ToList();
    }

    /// <summary>Llena el selector y devuelve la sucursal elegida (la última usada, la principal o la primera).</summary>
    public static long? Llenar(Godot.OptionButton selector, List<(long Id, string Nombre)> sucursales)
    {
        selector.Clear();
        var elegida = sucursales.Any(s => s.Id == Ultima) ? Ultima : sucursales.Select(s => (long?)s.Id).FirstOrDefault();
        for (var i = 0; i < sucursales.Count; i++)
        {
            selector.AddItem(sucursales[i].Nombre, i);
            if (sucursales[i].Id == elegida) selector.Select(i);
        }
        selector.Visible = sucursales.Count > 1;
        Ultima = elegida;
        return elegida;
    }
}
