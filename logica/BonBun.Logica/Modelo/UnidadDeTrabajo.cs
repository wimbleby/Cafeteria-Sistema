using MySql.Data.MySqlClient;

namespace BonBun.Modelo;

/*
 * UNIDAD DE TRABAJO
 * <<Responsabilidades>>
 * Permite que varias operaciones (por ejemplo: guardar un pedido y sus productos)
 * se confirmen todas juntas o no se guarde ninguna (transacción de MySQL).
 *   await using var tx = await unidadDeTrabajo.iniciarTransaccion();
 *   ... consultas y comandos de los modelos ...
 *   await tx.confirmar();
 * Si no se llega a confirmar, al terminar el bloque se deshace todo (Rollback).
 */
public sealed class UnidadDeTrabajo
{
    // Atributos de instancia
    private readonly Conexion miConexion;

    // Constructores
    public UnidadDeTrabajo()
    {
        miConexion = new Conexion();
    }

    // Comandos

    /// <summary>Abre una conexión, inicia la transacción y la deja disponible para los modelos.</summary>
    public Task<Transaccion> iniciarTransaccion()
    {
        if (Transaccion.actual is not null)
            throw new InvalidOperationException("Ya hay una transacción en curso.");
        MySqlConnection conectar = miConexion.getConexion();
        conectar.Open();
        Transaccion transaccion = new Transaccion(conectar, conectar.BeginTransaction());
        // Sin "async": así la transacción queda visible para el método que la pidió.
        Transaccion.actual = transaccion;
        return Task.FromResult(transaccion);
    }
}

/*
 * TRANSACCION
 * <<Responsabilidades>>
 * Mantiene la conexión abierta y la transacción mientras dura la operación.
 */
public sealed class Transaccion : IAsyncDisposable
{
    // Atributos de clase
    private static readonly AsyncLocal<Transaccion?> enCurso = new();

    // Atributos de instancia
    internal readonly MySqlConnection conectar;
    internal readonly MySqlTransaction transaccion;
    private bool terminada;

    // Constructores
    internal Transaccion(MySqlConnection conectar, MySqlTransaction transaccion)
    {
        this.conectar = conectar;
        this.transaccion = transaccion;
    }

    // Consultas
    internal static Transaccion? actual
    {
        get => enCurso.Value is { terminada: false } t ? t : null;
        set => enCurso.Value = value;
    }

    // Comandos

    /// <summary>Confirma (Commit) todo lo hecho dentro de la transacción.</summary>
    public Task confirmar()
    {
        if (terminada) return Task.CompletedTask;
        transaccion.Commit();
        cerrar();
        return Task.CompletedTask;
    }

    /// <summary>Si no se confirmó, deshace todo (Rollback) y cierra la conexión.</summary>
    public ValueTask DisposeAsync()
    {
        if (terminada) return ValueTask.CompletedTask;
        try
        {
            transaccion.Rollback();
        }
        catch (Exception ex) when (ex is MySqlException or InvalidOperationException)
        {
            // Si la conexión se cayó, MySQL ya descartó la transacción.
        }
        cerrar();
        return ValueTask.CompletedTask;
    }

    private void cerrar()
    {
        terminada = true;
        if (ReferenceEquals(enCurso.Value, this)) enCurso.Value = null;
        transaccion.Dispose();
        conectar.Close();
    }
}
