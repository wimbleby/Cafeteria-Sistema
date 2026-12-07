namespace BonBun.Entidades;

/*
 * PERSONA (clase base)
 * <<Atributos de instancia>>  nombre, apellido, email, telefono
 * <<Constructores>>           Persona(), Persona(nombre, apellido, email, telefono)
 * <<Comandos>>                copy(p)
 * <<Consultas>>               nombreCompleto(), tipo(), equals(p), ToString()
 * <<Responsabilidades>>
 * Datos que comparten los clientes y los empleados de Bon&Bun. En la base de datos
 * corresponde a la tabla "usuario"; las clases derivadas agregan lo propio de cada uno
 * (tablas "cliente" y "empleado", unidas por usuario_id).
 */
public abstract class Persona
{
    // Atributos de instancia
    protected string _nombre;
    protected string _apellido;
    private string _email;
    private string? _telefono;

    // Constructores
    protected Persona() : this("", "", "", null)
    {
    }

    protected Persona(string nombre, string apellido, string email, string? telefono)
    {
        _nombre = nombre.Trim();
        _apellido = apellido.Trim();
        _email = email.Trim();
        _telefono = telefono;
    }

    // Propiedades
    public string Nombre
    {
        get { return _nombre; }
        set { _nombre = (value ?? "").Trim(); }
    }

    public string Apellido
    {
        get { return _apellido; }
        set { _apellido = (value ?? "").Trim(); }
    }

    public string Email
    {
        get { return _email; }
        set
        {
            if (value is null || !value.Contains('@'))
                throw new ArgumentException("El email no es válido.");
            _email = value.Trim();
        }
    }

    public string? Telefono
    {
        get { return _telefono; }
        set { _telefono = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }
    }

    // Comandos

    /// <summary>Copia el estado interno de otra persona sobre esta.</summary>
    public void copy(Persona p)
    {
        _nombre = p.Nombre;
        _apellido = p.Apellido;
        _email = p.Email;
        _telefono = p.Telefono;
    }

    // Consultas
    public string nombreCompleto()
    {
        return (_nombre + " " + _apellido).Trim();
    }

    /// <summary>"Cliente" o "Empleado": cada clase derivada responde lo suyo.</summary>
    public abstract string tipo();

    /// <summary>Dos personas son equivalentes si tienen el mismo email (identifica a la cuenta).</summary>
    public bool equals(Persona p)
    {
        return string.Equals(_email, p.Email, StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString()
    {
        return nombreCompleto() + " <" + _email + ">";
    }

    /// <summary>Crea el cliente o el empleado que corresponde al perfil del usuario.</summary>
    public static Persona desde(PerfilUsuario perfil)
    {
        if (perfil.Empleado is { } e)
            return new PersonaEmpleado(perfil.Nombre, perfil.Apellido, perfil.Email, perfil.Telefono, e.Legajo, e.FechaIngreso);
        return new PersonaCliente(perfil.Nombre, perfil.Apellido, perfil.Email, perfil.Telefono,
            perfil.Cliente?.FechaNacimiento, perfil.Cliente?.AceptaComunicaciones ?? false);
    }
}

/*
 * PERSONA CLIENTE (hereda de Persona)
 * <<Atributos de instancia>>  fechaNacimiento, aceptaComunicaciones
 * <<Consultas>>               edad(hoy), diasParaCumpleanos(hoy), clone()
 */
public class PersonaCliente : Persona
{
    // Atributos de instancia
    private DateOnly? _fechaNacimiento;
    private bool _aceptaComunicaciones;

    // Constructores
    public PersonaCliente() : base()
    {
        _fechaNacimiento = null;
        _aceptaComunicaciones = false;
    }

    public PersonaCliente(string nombre, string apellido, string email, string? telefono, DateOnly? fechaNacimiento, bool aceptaComunicaciones)
        : base(nombre, apellido, email, telefono)
    {
        _fechaNacimiento = fechaNacimiento;
        _aceptaComunicaciones = aceptaComunicaciones;
    }

    // Propiedades
    public DateOnly? FechaNacimiento
    {
        get { return _fechaNacimiento; }
        set { _fechaNacimiento = value; }
    }

    public bool AceptaComunicaciones
    {
        get { return _aceptaComunicaciones; }
        set { _aceptaComunicaciones = value; }
    }

    // Consultas
    public override string tipo()
    {
        return "Cliente";
    }

    /// <summary>Años cumplidos a la fecha (null si no cargó la fecha de nacimiento).</summary>
    public int? edad(DateOnly hoy)
    {
        if (_fechaNacimiento is not { } nacimiento) return null;
        int anios = hoy.Year - nacimiento.Year;
        if (hoy < nacimiento.AddYears(anios)) anios--;
        return anios;
    }

    /// <summary>Días que faltan para su próximo cumpleaños (0 = hoy).</summary>
    public int? diasParaCumpleanos(DateOnly hoy)
    {
        if (_fechaNacimiento is not { } nacimiento) return null;
        DateOnly proximo = SumarAnios(nacimiento, hoy.Year - nacimiento.Year);
        if (proximo < hoy) proximo = SumarAnios(nacimiento, hoy.Year - nacimiento.Year + 1);
        return proximo.DayNumber - hoy.DayNumber;
    }

    /// <summary>Un objeto nuevo con el mismo estado interno.</summary>
    public PersonaCliente clone()
    {
        return new PersonaCliente(Nombre, Apellido, Email, Telefono, _fechaNacimiento, _aceptaComunicaciones);
    }

    // 29 de febrero: en los años no bisiestos se toma el 28.
    private static DateOnly SumarAnios(DateOnly fecha, int anios)
    {
        int anio = fecha.Year + anios;
        int dia = Math.Min(fecha.Day, DateTime.DaysInMonth(anio, fecha.Month));
        return new DateOnly(anio, fecha.Month, dia);
    }
}

/*
 * PERSONA EMPLEADO (hereda de Persona)
 * <<Atributos de instancia>>  legajo, fechaIngreso
 * <<Consultas>>               antiguedad(hoy), diasVacaciones(hoy), masAntiguo(e), clone()
 * <<Responsabilidades>>
 * Las vacaciones siguen la Ley de Contrato de Trabajo (art. 150): 14 días hasta 5 años
 * de antigüedad, 21 hasta 10, 28 hasta 20 y 35 con más de 20 años.
 */
public class PersonaEmpleado : Persona
{
    // Atributos de instancia
    private string _legajo;
    private DateOnly? _fechaIngreso;

    // Constructores
    public PersonaEmpleado() : base()
    {
        _legajo = "";
        _fechaIngreso = null;
    }

    public PersonaEmpleado(string nombre, string apellido, string email, string? telefono, string legajo, DateOnly? fechaIngreso)
        : base(nombre, apellido, email, telefono)
    {
        _legajo = legajo;
        _fechaIngreso = fechaIngreso;
    }

    // Propiedades
    public string Legajo
    {
        get { return _legajo; }
        set { _legajo = value; }
    }

    public DateOnly? FechaIngreso
    {
        get { return _fechaIngreso; }
        set { _fechaIngreso = value; }
    }

    // Consultas
    public override string tipo()
    {
        return "Empleado";
    }

    /// <summary>Años completos trabajados (0 si no tiene fecha de ingreso).</summary>
    public int antiguedad(DateOnly hoy)
    {
        if (_fechaIngreso is not { } ingreso || ingreso > hoy) return 0;
        int anios = hoy.Year - ingreso.Year;
        if (hoy < ingreso.AddYears(anios)) anios--;
        return anios;
    }

    public int diasVacaciones(DateOnly hoy)
    {
        int anios = antiguedad(hoy);
        if (anios > 20) return 35;
        else if (anios > 10) return 28;
        else if (anios > 5) return 21;
        else return 14;
    }

    /// <summary>true si este empleado ingresó antes que el otro.</summary>
    public bool masAntiguo(PersonaEmpleado e)
    {
        return _fechaIngreso is { } mio && (e.FechaIngreso is not { } suyo || mio < suyo);
    }

    public PersonaEmpleado clone()
    {
        return new PersonaEmpleado(Nombre, Apellido, Email, Telefono, _legajo, _fechaIngreso);
    }

    public override string ToString()
    {
        return base.ToString() + " - Legajo " + _legajo;
    }
}
