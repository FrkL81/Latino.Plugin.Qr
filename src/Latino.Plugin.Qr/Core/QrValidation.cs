using System.Globalization;
using System.Text;
using System.Xml;
using Latino.Core.Runtime;
using Latino.Core.Types;

namespace Latino.Plugin.Qr.Core;

/// <summary>Color RGBA normalizado (8 bits por canal) con validación hexadecimal estricta.</summary>
public readonly struct QrColor
{
    public byte R { get; }
    public byte G { get; }
    public byte B { get; }
    public byte A { get; }

    public QrColor(byte r, byte g, byte b, byte a = 255)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public static readonly QrColor Negro = new(0, 0, 0, 255);
    public static readonly QrColor Blanco = new(255, 255, 255, 255);

    public bool EsOpaco => A == 255;

    /// <summary>Representación "#RRGGBB".</summary>
    public string HexRgb => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", R, G, B);

    /// <summary>Representación "#RRGGBBAA".</summary>
    public string HexRgba => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", R, G, B, A);

    /// <summary>Opacidad como cadena canónica invariante (0 a 1, hasta 4 decimales).</summary>
    public string OpacidadTexto => Math.Round(A / 255.0, 4).ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>Opciones completas ya normalizadas de una llamada a qr.*.</summary>
public sealed class OpcionesQrCompletas
{
    public OpcionesQr Codificacion { get; } = new();
    public int? Margen { get; set; }
    public QrColor ColorOscuro { get; set; } = QrColor.Negro;
    public QrColor ColorClaro { get; set; } = QrColor.Blanco;
    public bool FondoTransparente { get; set; }
    public string? Titulo { get; set; }
    public bool Ansi { get; set; }
}

/// <summary>Validación de argumentos y opciones de las funciones qr.* (mensajes en español, ADR-002/ADR-008).</summary>
public static class QrValidation
{
    public const int MargenMinimo = 0;
    public const int MargenMaximo = 100;
    public const int MargenSvgDefecto = 4;
    public const int MargenConsolaDefecto = 2;
    public const int TamanoMinimo = 1;
    public const int TamanoMaximo = 16384;
    public const int TamanoDefecto = 256;
    public const int EscalaMinima = 1;
    public const int EscalaMaxima = 64;
    public const int EscalaDefecto = 8;
    public const double ContrasteMinimo = 3.0;

    private static readonly HashSet<string> ClavesConocidas = new(StringComparer.Ordinal)
    {
        "margen", "colorOscuro", "colorClaro", "fondoTransparente", "titulo",
        "eci", "versionMinima", "mascara", "elevarNivel", "ansi", "forzarByte"
    };

    public static void ValidarAridad(string funcion, List<LatinoObject> args, int minimo, int maximo)
    {
        if (args.Count < minimo || args.Count > maximo)
        {
            string rango = minimo == maximo
                ? string.Format(CultureInfo.InvariantCulture, "exactamente {0}", minimo)
                : string.Format(CultureInfo.InvariantCulture, "entre {0} y {1}", minimo, maximo);
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): se esperaban {1} argumento(s) y se recibieron {2}.", funcion, rango, args.Count));
        }
    }

    public static bool EsNulo(LatinoObject? valor) => valor is null or LatinoNull;

    public static string ExigirCadena(string funcion, string parametro, LatinoObject? valor)
    {
        if (valor is LatinoString s)
            return s.Value;
        throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): '{1}' debe ser una cadena de texto.", funcion, parametro));
    }

    public static string ExigirTexto(string funcion, LatinoObject? valor, string parametro = "texto")
    {
        string texto = ExigirCadena(funcion, parametro, valor);
        if (texto.Length == 0)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): '{1}' no puede estar vacío.", funcion, parametro));
        return texto;
    }

    public static string OpcionalCadena(string funcion, List<LatinoObject> args, int indice, string parametro, string defecto)
    {
        if (args.Count <= indice || EsNulo(args[indice]))
            return defecto;
        return ExigirCadena(funcion, parametro, args[indice]);
    }

    public static bool OpcionalLogico(string funcion, List<LatinoObject> args, int indice, string parametro, bool defecto)
    {
        if (args.Count <= indice || EsNulo(args[indice]))
            return defecto;
        if (args[indice] is LatinoBoolean b)
            return b.Value;
        throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): '{1}' debe ser lógico (cierto/falso).", funcion, parametro));
    }

    public static int OpcionalEntero(string funcion, List<LatinoObject> args, int indice, string parametro, int defecto, int minimo, int maximo)
    {
        if (args.Count <= indice || EsNulo(args[indice]))
            return defecto;
        return ConvertirEntero(funcion, parametro, args[indice], minimo, maximo);
    }

    public static int ConvertirEntero(string funcion, string parametro, LatinoObject? valor, int minimo, int maximo)
    {
        if (valor is LatinoNumber n && double.IsFinite(n.Value) && n.Value == Math.Floor(n.Value))
        {
            double v = n.Value;
            if (v >= minimo && v <= maximo)
                return (int)v;
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): '{1}' debe ser un entero entre {2} y {3} (recibido {4}).",
                funcion, parametro, minimo, maximo, v.ToString("0.######", CultureInfo.InvariantCulture)));
        }
        throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): '{1}' debe ser un entero entre {2} y {3}.", funcion, parametro, minimo, maximo));
    }

    public static bool ConvertirLogico(string funcion, string parametro, LatinoObject? valor)
    {
        if (valor is LatinoBoolean b)
            return b.Value;
        throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): '{1}' debe ser lógico (cierto/falso).", funcion, parametro));
    }

    public static NivelCorreccion LeerNivel(string funcion, List<LatinoObject> args, int indice)
    {
        if (args.Count <= indice || EsNulo(args[indice]))
            return NivelCorreccion.M;
        if (args[indice] is not LatinoString s)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): 'nivel' debe ser una cadena: \"L\", \"M\", \"Q\" o \"H\".", funcion));
        return ParsearNivel(funcion, s.Value);
    }

    public static NivelCorreccion ParsearNivel(string funcion, string texto)
    {
        switch (texto.Trim().ToUpperInvariant())
        {
            case "L": return NivelCorreccion.L;
            case "M": return NivelCorreccion.M;
            case "Q": return NivelCorreccion.Q;
            case "H": return NivelCorreccion.H;
            default:
                throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                    "qr.{0}(): 'nivel' inválido '{1}'; valores permitidos: \"L\", \"M\", \"Q\" o \"H\".", funcion, texto));
        }
    }

    public static QrColor ParsearColor(string funcion, string parametro, string texto)
    {
        string hex = texto.StartsWith('#') ? texto.Substring(1) : string.Empty;
        if (hex.Length != 3 && hex.Length != 6 && hex.Length != 8)
            throw ErrorColor(funcion, parametro, texto);
        foreach (char c in hex)
        {
            if (!Uri.IsHexDigit(c))
                throw ErrorColor(funcion, parametro, texto);
        }
        if (hex.Length == 3)
        {
            byte r = (byte)(Convert.ToInt32(new string(hex[0], 2), 16));
            byte g = (byte)(Convert.ToInt32(new string(hex[1], 2), 16));
            byte b = (byte)(Convert.ToInt32(new string(hex[2], 2), 16));
            return new QrColor(r, g, b, 255);
        }
        byte rr = (byte)Convert.ToInt32(hex.Substring(0, 2), 16);
        byte gg = (byte)Convert.ToInt32(hex.Substring(2, 2), 16);
        byte bb = (byte)Convert.ToInt32(hex.Substring(4, 2), 16);
        byte aa = hex.Length == 8 ? (byte)Convert.ToInt32(hex.Substring(6, 2), 16) : (byte)255;
        return new QrColor(rr, gg, bb, aa);
    }

    private static RuntimeError ErrorColor(string funcion, string parametro, string recibido) =>
        new(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): '{1}' debe ser un color hexadecimal estricto #RGB, #RRGGBB o #RRGGBBAA (recibido '{2}').",
            funcion, parametro, recibido));

    /// <summary>Lee el diccionario de opciones (posición indicada) y valida todas sus claves y valores.</summary>
    public static OpcionesQrCompletas LeerOpciones(string funcion, List<LatinoObject> args, int indice)
    {
        var opc = new OpcionesQrCompletas();
        if (args.Count <= indice || EsNulo(args[indice]))
            return opc;
        if (args[indice] is not LatinoDictionary dict)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): 'opciones' debe ser un diccionario o nulo.", funcion));

        foreach (var par in dict.Pairs)
        {
            if (par.Key is not LatinoString claveObj)
                throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                    "qr.{0}(): las claves de 'opciones' deben ser cadenas.", funcion));
            string clave = claveObj.Value;
            if (!ClavesConocidas.Contains(clave))
                throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                    "qr.{0}(): opción desconocida '{1}'. Claves válidas: {2}.",
                    funcion, clave, string.Join(", ", ClavesConocidas)));
            if (EsNulo(par.Value))
                continue;

            switch (clave)
            {
                case "margen":
                    opc.Margen = ConvertirEntero(funcion, "margen", par.Value, MargenMinimo, MargenMaximo);
                    break;
                case "colorOscuro":
                    opc.ColorOscuro = ParsearColor(funcion, "colorOscuro", ExigirCadena(funcion, "colorOscuro", par.Value));
                    break;
                case "colorClaro":
                    opc.ColorClaro = ParsearColor(funcion, "colorClaro", ExigirCadena(funcion, "colorClaro", par.Value));
                    break;
                case "fondoTransparente":
                    opc.FondoTransparente = ConvertirLogico(funcion, "fondoTransparente", par.Value);
                    break;
                case "titulo":
                    opc.Titulo = ExigirCadena(funcion, "titulo", par.Value);
                    ValidarTituloXml(funcion, opc.Titulo);
                    break;
                case "eci":
                    opc.Codificacion.Eci = ParsearEci(funcion, par.Value);
                    break;
                case "versionMinima":
                    opc.Codificacion.VersionMinima = ConvertirEntero(funcion, "versionMinima", par.Value, 1, 40);
                    break;
                case "mascara":
                    opc.Codificacion.Mascara = ConvertirEntero(funcion, "mascara", par.Value, 0, 7);
                    break;
                case "elevarNivel":
                    opc.Codificacion.ElevarNivel = ConvertirLogico(funcion, "elevarNivel", par.Value);
                    break;
                case "ansi":
                    opc.Ansi = ConvertirLogico(funcion, "ansi", par.Value);
                    break;
                case "forzarByte":
                    opc.Codificacion.ForzarByte = ConvertirLogico(funcion, "forzarByte", par.Value);
                    break;
            }
        }
        return opc;
    }

    private static PoliticaEci ParsearEci(string funcion, LatinoObject valor)
    {
        if (valor is LatinoBoolean b)
            return b.Value ? PoliticaEci.Siempre : PoliticaEci.Nunca;
        if (valor is LatinoString s)
        {
            if (string.Equals(s.Value, "auto", StringComparison.OrdinalIgnoreCase))
                return PoliticaEci.Auto;
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): 'eci' debe ser \"auto\", cierto o falso (recibido '{1}').", funcion, s.Value));
        }
        throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): 'eci' debe ser \"auto\", cierto o falso.", funcion));
    }

    public static void ValidarTituloXml(string funcion, string titulo)
    {
        for (int i = 0; i < titulo.Length; i++)
        {
            char c = titulo[i];
            if (char.IsHighSurrogate(c) && i + 1 < titulo.Length && char.IsLowSurrogate(titulo[i + 1]))
            {
                if (XmlConvert.IsXmlSurrogatePair(titulo[i + 1], c))
                {
                    i++;
                    continue;
                }
                throw ErrorTitulo(funcion);
            }
            if (char.IsSurrogate(c) || !XmlConvert.IsXmlChar(c))
                throw ErrorTitulo(funcion);
        }
    }

    private static RuntimeError ErrorTitulo(string funcion) =>
        new(null!, string.Format(CultureInfo.InvariantCulture,
            "qr.{0}(): 'titulo' contiene caracteres de control no válidos en XML 1.0.", funcion));

    public static void ValidarRango(string funcion, string parametro, int valor, int minimo, int maximo)
    {
        if (valor < minimo || valor > maximo)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): '{1}' debe ser un entero entre {2} y {3} (recibido {4}).", funcion, parametro, minimo, maximo, valor));
    }

    /// <summary>Valida contraste WCAG (>= 3:1) entre color oscuro y fondo efectivo.</summary>
    public static void ValidarContraste(string funcion, QrColor oscuro, QrColor claro, bool fondoTransparente)
    {
        if (!fondoTransparente && oscuro.R == claro.R && oscuro.G == claro.G && oscuro.B == claro.B && oscuro.A == claro.A)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): 'colorOscuro' y 'colorClaro' no pueden ser idénticos.", funcion));

        var blanco = new QrColor(255, 255, 255, 255);
        QrColor fondo = fondoTransparente ? blanco : ComponerSobre(claro, blanco);
        QrColor oscuroEfectivo = ComponerSobre(oscuro, fondo);
        double l1 = LuminanciaRelativa(oscuroEfectivo);
        double l2 = LuminanciaRelativa(fondo);
        double relacion = (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
        if (relacion + 1e-9 < ContrasteMinimo)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.{0}(): contraste insuficiente entre 'colorOscuro' y 'colorClaro' (relación {1:0.00}:1; mínimo {2:0.0}:1).",
                funcion, relacion, ContrasteMinimo));
    }

    private static QrColor ComponerSobre(QrColor color, QrColor fondo)
    {
        double a = color.A / 255.0;
        byte Mezclar(byte c, byte f) => (byte)Math.Round(c * a + f * (1.0 - a));
        return new QrColor(Mezclar(color.R, fondo.R), Mezclar(color.G, fondo.G), Mezclar(color.B, fondo.B), 255);
    }

    private static double LuminanciaRelativa(QrColor c)
    {
        static double Canal(byte v)
        {
            double s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B);
    }

    /// <summary>Escapa texto para contenido XML (título).</summary>
    public static string EscaparXml(string texto)
    {
        var sb = new StringBuilder(texto.Length + 8);
        foreach (char c in texto)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}
