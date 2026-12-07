using System;
using System.Collections.Generic;
using System.Text;

namespace BonBunCoffee.Componentes;

/// <summary>
/// Generador de códigos QR (modo byte, corrección de errores nivel M, versiones 1 a 9:
/// hasta 180 caracteres). Alcanza para el código de la tarjeta y de los cupones.
/// Basado en el algoritmo de la norma ISO/IEC 18004 (como el generador de Nayuki, licencia MIT).
/// Sin dependencias de Godot: devuelve la matriz de módulos (true = negro).
/// </summary>
public static class CodigoQr
{
	// Nivel M, índice = versión (1..9; desde la 10 el largo usa 16 bits).
	private static readonly int[] EccPorBloque = [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
	private static readonly int[] Bloques = [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5];
	private const int BitsFormatoNivelM = 0;

	public static bool[,] Generar(string texto, int? mascaraFija = null)
	{
		var datos = Encoding.UTF8.GetBytes(texto);
		var version = 1;
		for (; version <= 9; version++)
			if (BitsDeDatos(datos.Length, version) <= CapacidadDatos(version) * 8) break;
		if (version > 9) throw new ArgumentException("El texto es demasiado largo para el código QR.", nameof(texto));

		// Bits: modo byte (0100), largo, datos, terminador y relleno.
		var bits = new List<bool>();
		void Agregar(int valor, int largo) { for (var i = largo - 1; i >= 0; i--) bits.Add(((valor >> i) & 1) != 0); }
		Agregar(0b0100, 4);
		Agregar(datos.Length, 8);
		foreach (var b in datos) Agregar(b, 8);
		var capacidad = CapacidadDatos(version) * 8;
		Agregar(0, Math.Min(4, capacidad - bits.Count));
		Agregar(0, (8 - bits.Count % 8) % 8);
		for (var relleno = 0xEC; bits.Count < capacidad; relleno ^= 0xEC ^ 0x11) Agregar(relleno, 8);
		var palabras = new byte[bits.Count / 8];
		for (var i = 0; i < bits.Count; i++) if (bits[i]) palabras[i >> 3] |= (byte)(1 << (7 - (i & 7)));

		var qr = new Matriz(version);
		qr.DibujarPatrones();
		qr.DibujarPalabras(AgregarCorreccion(palabras, version));

		var mejor = mascaraFija ?? 0;
		if (mascaraFija is null)
		{
			var menor = int.MaxValue;
			for (var m = 0; m < 8; m++)
			{
				qr.AplicarMascara(m);
				qr.DibujarFormato(m);
				var p = qr.Penalidad();
				if (p < menor) { menor = p; mejor = m; }
				qr.AplicarMascara(m); // la deshace
			}
		}
		qr.AplicarMascara(mejor);
		qr.DibujarFormato(mejor);
		return qr.Modulos;
	}

	private static int BitsDeDatos(int bytes, int version) => 4 + 8 + bytes * 8;

	private static int ModulosDeDatos(int version)
	{
		var r = (16 * version + 128) * version + 64;
		if (version >= 2)
		{
			var alineacion = version / 7 + 2;
			r -= (25 * alineacion - 10) * alineacion - 55;
			if (version >= 7) r -= 36;
		}
		return r;
	}

	private static int CapacidadDatos(int version) => ModulosDeDatos(version) / 8 - EccPorBloque[version] * Bloques[version];

	private static byte[] AgregarCorreccion(byte[] datos, int version)
	{
		var bloques = Bloques[version];
		var ecc = EccPorBloque[version];
		var total = ModulosDeDatos(version) / 8;
		var cortos = bloques - total % bloques;
		var largoCorto = total / bloques;
		var divisor = Divisor(ecc);
		var lista = new List<byte[]>();
		for (int i = 0, k = 0; i < bloques; i++)
		{
			var largo = largoCorto - ecc + (i < cortos ? 0 : 1);
			var dat = new byte[largo];
			Array.Copy(datos, k, dat, 0, largo);
			k += largo;
			var resto = Resto(dat, divisor);
			var bloque = new byte[largoCorto + 1];
			Array.Copy(dat, bloque, largo);
			Array.Copy(resto, 0, bloque, largoCorto + 1 - ecc, ecc);
			lista.Add(bloque);
		}
		var resultado = new List<byte>();
		for (var i = 0; i < lista[0].Length; i++)
			for (var j = 0; j < lista.Count; j++)
				if (i != largoCorto - ecc || j >= cortos) resultado.Add(lista[j][i]);
		return resultado.ToArray();
	}

	private static byte[] Divisor(int grado)
	{
		var r = new byte[grado];
		r[grado - 1] = 1;
		var raiz = 1;
		for (var i = 0; i < grado; i++)
		{
			for (var j = 0; j < grado; j++)
			{
				r[j] = (byte)Multiplicar(r[j], raiz);
				if (j + 1 < grado) r[j] ^= r[j + 1];
			}
			raiz = Multiplicar(raiz, 0x02);
		}
		return r;
	}

	private static byte[] Resto(byte[] datos, byte[] divisor)
	{
		var r = new byte[divisor.Length];
		foreach (var b in datos)
		{
			var factor = b ^ r[0];
			Array.Copy(r, 1, r, 0, r.Length - 1);
			r[^1] = 0;
			for (var i = 0; i < r.Length; i++) r[i] ^= (byte)Multiplicar(divisor[i], factor);
		}
		return r;
	}

	private static int Multiplicar(int x, int y)
	{
		var z = 0;
		for (var i = 7; i >= 0; i--)
		{
			z = (z << 1) ^ ((z >> 7) * 0x11D);
			z ^= ((y >> i) & 1) * x;
		}
		return z;
	}

	private sealed class Matriz
	{
		private readonly int _version;
		private readonly int _tam;
		private readonly bool[,] _funcion;
		public bool[,] Modulos { get; }

		public Matriz(int version)
		{
			_version = version;
			_tam = version * 4 + 17;
			Modulos = new bool[_tam, _tam];
			_funcion = new bool[_tam, _tam];
		}

		private void Fijar(int x, int y, bool negro)
		{
			Modulos[y, x] = negro;
			_funcion[y, x] = true;
		}

		public void DibujarPatrones()
		{
			for (var i = 0; i < _tam; i++)
			{
				Fijar(6, i, i % 2 == 0);
				Fijar(i, 6, i % 2 == 0);
			}
			Buscador(3, 3);
			Buscador(_tam - 4, 3);
			Buscador(3, _tam - 4);
			var pos = PosicionesAlineacion();
			for (var i = 0; i < pos.Length; i++)
				for (var j = 0; j < pos.Length; j++)
					if (!(i == 0 && j == 0 || i == 0 && j == pos.Length - 1 || i == pos.Length - 1 && j == 0))
						Alineacion(pos[i], pos[j]);
			DibujarFormato(0);
			DibujarVersion();
		}

		private void Buscador(int x, int y)
		{
			for (var dy = -4; dy <= 4; dy++)
				for (var dx = -4; dx <= 4; dx++)
				{
					var d = Math.Max(Math.Abs(dx), Math.Abs(dy));
					int xx = x + dx, yy = y + dy;
					if (xx >= 0 && xx < _tam && yy >= 0 && yy < _tam) Fijar(xx, yy, d != 2 && d != 4);
				}
		}

		private void Alineacion(int x, int y)
		{
			for (var dy = -2; dy <= 2; dy++)
				for (var dx = -2; dx <= 2; dx++)
					Fijar(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
		}

		private int[] PosicionesAlineacion()
		{
			if (_version == 1) return [];
			var cantidad = _version / 7 + 2;
			var paso = (_version * 4 + cantidad * 2 + 1) / (cantidad * 2 - 2) * 2;
			var r = new int[cantidad];
			r[0] = 6;
			for (int i = cantidad - 1, pos = _tam - 7; i >= 1; i--, pos -= paso) r[i] = pos;
			return r;
		}

		public void DibujarFormato(int mascara)
		{
			var dato = BitsFormatoNivelM << 3 | mascara;
			var resto = dato;
			for (var i = 0; i < 10; i++) resto = (resto << 1) ^ ((resto >> 9) * 0x537);
			var bits = (dato << 10 | resto) ^ 0x5412;
			bool Bit(int i) => ((bits >> i) & 1) != 0;
			for (var i = 0; i <= 5; i++) Fijar(8, i, Bit(i));
			Fijar(8, 7, Bit(6));
			Fijar(8, 8, Bit(7));
			Fijar(7, 8, Bit(8));
			for (var i = 9; i < 15; i++) Fijar(14 - i, 8, Bit(i));
			for (var i = 0; i < 8; i++) Fijar(_tam - 1 - i, 8, Bit(i));
			for (var i = 8; i < 15; i++) Fijar(8, _tam - 15 + i, Bit(i));
			Fijar(8, _tam - 8, true);
		}

		private void DibujarVersion()
		{
			if (_version < 7) return;
			var resto = _version;
			for (var i = 0; i < 12; i++) resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
			var bits = _version << 12 | resto;
			for (var i = 0; i < 18; i++)
			{
				var bit = ((bits >> i) & 1) != 0;
				int a = _tam - 11 + i % 3, b = i / 3;
				Fijar(a, b, bit);
				Fijar(b, a, bit);
			}
		}

		public void DibujarPalabras(byte[] datos)
		{
			var i = 0;
			for (var derecha = _tam - 1; derecha >= 1; derecha -= 2)
			{
				if (derecha == 6) derecha = 5;
				for (var vert = 0; vert < _tam; vert++)
					for (var j = 0; j < 2; j++)
					{
						var x = derecha - j;
						var subiendo = ((derecha + 1) & 2) == 0;
						var y = subiendo ? _tam - 1 - vert : vert;
						if (_funcion[y, x] || i >= datos.Length * 8) continue;
						Modulos[y, x] = ((datos[i >> 3] >> (7 - (i & 7))) & 1) != 0;
						i++;
					}
			}
		}

		public void AplicarMascara(int m)
		{
			for (var y = 0; y < _tam; y++)
				for (var x = 0; x < _tam; x++)
				{
					if (_funcion[y, x]) continue;
					var invertir = m switch
					{
						0 => (x + y) % 2 == 0,
						1 => y % 2 == 0,
						2 => x % 3 == 0,
						3 => (x + y) % 3 == 0,
						4 => (x / 3 + y / 2) % 2 == 0,
						5 => x * y % 2 + x * y % 3 == 0,
						6 => (x * y % 2 + x * y % 3) % 2 == 0,
						_ => ((x + y) % 2 + x * y % 3) % 2 == 0,
					};
					if (invertir) Modulos[y, x] = !Modulos[y, x];
				}
		}

		/// <summary>Penalidad simplificada (rachas, bloques de 2x2 y equilibrio de negros): sirve para elegir la máscara.</summary>
		public int Penalidad()
		{
			var p = 0;
			for (var eje = 0; eje < 2; eje++)
				for (var a = 0; a < _tam; a++)
				{
					var racha = 1;
					for (var b = 1; b < _tam; b++)
					{
						bool actual = eje == 0 ? Modulos[a, b] : Modulos[b, a], previo = eje == 0 ? Modulos[a, b - 1] : Modulos[b - 1, a];
						if (actual == previo)
						{
							racha++;
							if (racha == 5) p += 3;
							else if (racha > 5) p++;
						}
						else racha = 1;
					}
				}
			var negros = 0;
			for (var y = 0; y < _tam; y++)
				for (var x = 0; x < _tam; x++)
				{
					if (Modulos[y, x]) negros++;
					if (x + 1 < _tam && y + 1 < _tam && Modulos[y, x] == Modulos[y, x + 1] && Modulos[y, x] == Modulos[y + 1, x]
						&& Modulos[y, x] == Modulos[y + 1, x + 1]) p += 3;
				}
			var total = _tam * _tam;
			p += (Math.Abs(negros * 20 - total * 10) + total - 1) / total * 10;
			return p;
		}
	}

	/// <summary>El QR como SVG (para imprimir la tarjeta).</summary>
	public static string Svg(bool[,] modulos, int borde = 4, string color = "#373536")
	{
		var tam = modulos.GetLength(0);
		var sb = new StringBuilder();
		sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {tam + borde * 2} {tam + borde * 2}\" shape-rendering=\"crispEdges\">");
		sb.Append("<rect width=\"100%\" height=\"100%\" fill=\"#ffffff\"/><path fill=\"").Append(color).Append("\" d=\"");
		for (var y = 0; y < tam; y++)
			for (var x = 0; x < tam; x++)
				if (modulos[y, x]) sb.Append($"M{x + borde},{y + borde}h1v1h-1z");
		sb.Append("\"/></svg>");
		return sb.ToString();
	}
}
