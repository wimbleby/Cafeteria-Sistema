namespace BonBun.Entidades;

/*
 * PUNTO (como el TDA Punto visto en clase, con latitud y longitud)
 * <<Atributos de instancia>>  latitud, longitud: real
 * <<Constructores>>           Punto(latitud, longitud)
 * <<Comandos>>                establecerLatitud(x), establecerLongitud(y), copy(p)
 * <<Consultas>>               obtenerLatitud(), obtenerLongitud(), equals(p), distancia(p), clone(), ToString()
 * <<Responsabilidades>>
 * Ubica una sucursal o una dirección de entrega. La distancia se calcula en línea recta
 * sobre la Tierra (fórmula de Haversine), en kilómetros con dos decimales.
 */
public class Punto
{
    // Atributos de clase
    private const double radioTierraKm = 6371.0088;

    // Atributos de instancia
    private decimal _latitud;
    private decimal _longitud;

    // Constructores
    public Punto(decimal latitud, decimal longitud)
    {
        _latitud = latitud;
        _longitud = longitud;
    }

    // Propiedades
    public decimal Latitud
    {
        get { return _latitud; }
        set { _latitud = value; }
    }

    public decimal Longitud
    {
        get { return _longitud; }
        set { _longitud = value; }
    }

    // Comandos
    public void establecerLatitud(decimal x)
    {
        _latitud = x;
    }

    public void establecerLongitud(decimal y)
    {
        _longitud = y;
    }

    public void copy(Punto p)
    {
        this.Latitud = p.Latitud;
        this.Longitud = p.Longitud;
    }

    // Consultas
    public decimal obtenerLatitud()
    {
        return _latitud;
    }

    public decimal obtenerLongitud()
    {
        return _longitud;
    }

    public bool equals(Punto p)
    {
        return this.Latitud == p.Latitud && this.Longitud == p.Longitud;
    }

    /// <summary>Distancia en km hasta el punto p (dos decimales).</summary>
    public decimal distancia(Punto p)
    {
        double dLat = Radianes(p.Latitud - this.Latitud);
        double dLon = Radianes(p.Longitud - this.Longitud);
        double h = Math.Pow(Math.Sin(dLat / 2), 2)
                   + Math.Cos(Radianes(this.Latitud)) * Math.Cos(Radianes(p.Latitud)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return Math.Round((decimal)(2 * radioTierraKm * Math.Asin(Math.Min(1, Math.Sqrt(h)))), 2);
    }

    public Punto clone()
    {
        return new Punto(this.Latitud, this.Longitud);
    }

    public override string ToString()
    {
        return "(" + this.Latitud + ", " + this.Longitud + ")";
    }

    private static double Radianes(decimal grados)
    {
        return (double)grados * Math.PI / 180;
    }
}
