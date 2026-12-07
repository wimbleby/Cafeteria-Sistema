using MySql.Data.MySqlClient;

namespace BonBun.Control;

/*
 * CONTROL BASE
 * <<Responsabilidades>>
 * Clase base de todas las clases control (controlPedidos, controlCaja, ...).
 * Las pantallas (vista) llaman a las clases control; cada servicio de una clase control:
 *   1) averigua quién es el usuario y controla que tenga el permiso necesario,
 *   2) llama a la lógica del negocio, que usa las clases modelo para leer y guardar en MySQL,
 *   3) devuelve un Resultado: Exito y Valor, o un Error con el mensaje para mostrar.
 * Si MySQL no responde, devuelve un error claro en lugar de cerrar la app.
 */
public abstract class controlBase
{
    // Atributos de instancia
    protected readonly Fabrica fabrica;

    // Constructores
    protected controlBase()
    {
        fabrica = new Fabrica();
    }

    // Consultas
    protected ContextoUsuario contexto => fabrica.Contexto;

    // ------------------------------------------------------------------ Permisos

    /// <summary>Lee quién es el usuario de la sesión (puede no haber nadie).</summary>
    protected async Task<Error?> identificar()
    {
        try
        {
            await contexto.actualizar();
            return null;
        }
        catch (Exception ex)
        {
            return errorDe(ex);
        }
    }

    /// <summary>
    /// Exige una sesión iniciada. Si se pasan permisos, alcanza con tener uno de ellos.
    /// Con una contraseña temporal solo se puede ver el perfil propio y cambiarla.
    /// </summary>
    protected async Task<Error?> exigir(params string[] algunoDe)
    {
        if (await identificar() is { } error) return error;
        if (!contexto.EstaAutenticado)
            return Error.NoAutenticado("Tenés que iniciar sesión (o tu sesión expiró).");
        if (algunoDe.Length == 0) return null;
        if (contexto.DebeCambiarPassword)
            return Error.Prohibido("Tenés que cambiar tu contraseña temporal antes de continuar.");
        if (!algunoDe.Any(contexto.Tiene))
            return Error.Prohibido("No tenés permiso para esta operación.");
        return null;
    }

    /// <summary>Como exigir, pero con varios grupos: hay que cumplir todos (en cada grupo alcanza con uno).</summary>
    protected async Task<Error?> exigirGrupos(params string[][] grupos)
    {
        foreach (string[] grupo in grupos)
            if (await exigir(grupo) is { } error) return error;
        return null;
    }

    // ------------------------------------------------------------------ Ejecución

    protected async Task<Resultado<T>> intentar<T>(Func<Task<Resultado<T>>> accion)
    {
        try
        {
            return await accion();
        }
        catch (Exception ex)
        {
            return errorDe(ex);
        }
    }

    protected async Task<Resultado> intentar(Func<Task<Resultado>> accion)
    {
        try
        {
            return await accion();
        }
        catch (Exception ex)
        {
            return errorDe(ex);
        }
    }

    /// <summary>Traduce una excepción en un mensaje para mostrar en pantalla.</summary>
    protected static Error errorDe(Exception ex)
    {
        Exception raiz = ex is AggregateException { InnerException: { } interna } ? interna : ex;
        if (raiz is MySqlException mysql)
        {
            return mysql.Number switch
            {
                1045 => new Error(TipoError.SinConexion,
                    "MySQL rechazó el usuario o la contraseña. Revisá la contraseña en conexion.txt (al lado del programa) o en la clase Conexion (Modelo/Conexion.cs)."),
                1049 => new Error(TipoError.SinConexion,
                    "No existe la base de datos 'bonbuncoffee'. Creala con herramientas\\2-crear-base-de-datos.bat."),
                0 or 1042 => new Error(TipoError.SinConexion,
                    "No se pudo conectar con MySQL en 127.0.0.1, puerto 3306. Revisá que el servicio MySQL esté iniciado."),
                _ => new Error(TipoError.Interno, "Error de la base de datos: " + mysql.Message),
            };
        }
        // Se muestra también la causa de fondo (por ejemplo, la de un TypeInitializationException).
        string mensaje = raiz.Message;
        for (Exception? causa = raiz.InnerException; causa is not null; causa = causa.InnerException)
            mensaje += " → " + causa.GetType().Name + ": " + causa.Message;
        return new Error(TipoError.Interno, "Ocurrió un error inesperado: " + mensaje);
    }
}
