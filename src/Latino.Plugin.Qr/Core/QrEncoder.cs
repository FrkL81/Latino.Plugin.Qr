using System.Globalization;
using System.Text;

namespace Latino.Plugin.Qr.Core;

/// <summary>Error de validación o de capacidad del núcleo QR (se traduce a RuntimeError en el plugin).</summary>
public sealed class QrError : Exception
{
    public QrError(string message) : base(message) { }
}

/// <summary>Niveles de corrección de errores del estándar ISO/IEC 18004 (orden de menor a mayor robustez).</summary>
public enum NivelCorreccion
{
    L = 0,
    M = 1,
    Q = 2,
    H = 3
}

/// <summary>Modos de segmento soportados por el codificador.</summary>
public enum ModoQr
{
    Numerico,
    Alfanumerico,
    Byte
}

/// <summary>Política de emisión del indicador ECI 26 (UTF-8) en modo byte.</summary>
public enum PoliticaEci
{
    Auto,
    Siempre,
    Nunca
}

/// <summary>Opciones de codificación comunes a todas las funciones <c>qr.*</c>.</summary>
public sealed class OpcionesQr
{
    public NivelCorreccion Nivel { get; set; } = NivelCorreccion.M;
    public PoliticaEci Eci { get; set; } = PoliticaEci.Auto;
    public int? VersionMinima { get; set; }
    public int? Mascara { get; set; }
    public bool ElevarNivel { get; set; }
    public bool ForzarByte { get; set; }

    public OpcionesQr Clonar() => (OpcionesQr)MemberwiseClone();
}

/// <summary>Resultado de codificar un texto: matriz de módulos y metadatos.</summary>
public sealed class ResultadoQr
{
    public ResultadoQr(bool[][] modulos, int version, NivelCorreccion nivel, ModoQr modo, int mascara, bool eci, int bytesUtf8, int caracteres)
    {
        Modulos = modulos;
        Version = version;
        Nivel = nivel;
        Modo = modo;
        Mascara = mascara;
        Eci = eci;
        BytesUtf8 = bytesUtf8;
        Caracteres = caracteres;
    }

    /// <summary>Módulos indexados como <c>Modulos[fila][columna]</c>, sin margen. <c>true</c> = oscuro.</summary>
    public bool[][] Modulos { get; }
    public int Version { get; }
    public NivelCorreccion Nivel { get; }
    public ModoQr Modo { get; }
    public int Mascara { get; }
    public bool Eci { get; }
    public int BytesUtf8 { get; }
    public int Caracteres { get; }

    /// <summary>Número de módulos por lado (sin margen): 17 + 4·versión.</summary>
    public int ModulosPorLado => 17 + 4 * Version;

    /// <summary>Nombre canónico del modo: "numerico", "alfanumerico" o "byte".</summary>
    public string NombreModo => Modo switch
    {
        ModoQr.Numerico => "numerico",
        ModoQr.Alfanumerico => "alfanumerico",
        _ => "byte"
    };

    /// <summary>Nombre canónico del nivel: "L", "M", "Q" o "H".</summary>
    public string NombreNivel => Nivel.ToString();
}

/// <summary>
/// Codificador QR Code Model 2 (ISO/IEC 18004:2024), versiones 1–40, niveles L/M/Q/H.
/// Diseño basado en la biblioteca de referencia de Project Nayuki (MIT); implementación C# pura sin dependencias.
/// </summary>
public static class QrEncoder
{
    public const int VersionMinima = 1;
    public const int VersionMaxima = 40;

    private const string Alfanumerico = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    // Índice [nivel][versión]; el índice 0 es un centinela no usado.
    private static readonly int[][] EccPorBloque =
    {
        new[] { -1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new[] { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
        new[] { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new[] { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }
    };

    // Índice [nivel][versión]; el índice 0 es un centinela no usado.
    private static readonly int[][] BloquesPorNivel =
    {
        new[] { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
        new[] { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
        new[] { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
        new[] { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 }
    };

    private static readonly UTF8Encoding Utf8Estricto = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Codifica el texto o lanza <see cref="QrError"/> si no cabe en la versión 40.</summary>
    public static ResultadoQr Codificar(string texto, OpcionesQr? opciones = null)
    {
        ResultadoQr? resultado = IntentarCodificar(texto, opciones);
        if (resultado is null)
        {
            var opc = opciones ?? new OpcionesQr();
            throw new QrError(string.Format(CultureInfo.InvariantCulture,
                "El texto no cabe en un código QR (versión máxima 40, nivel {0}).", opc.Nivel));
        }
        return resultado;
    }

    /// <summary>Indica si el texto cabe en la versión 40 con el nivel y opciones indicados (sin lanzar por capacidad).</summary>
    public static bool Cabe(string texto, OpcionesQr? opciones = null) => IntentarCodificar(texto, opciones) is not null;

    /// <summary>Codifica el texto; devuelve <c>null</c> si no cabe en la versión 40.</summary>
    public static ResultadoQr? IntentarCodificar(string texto, OpcionesQr? opciones = null)
    {
        if (texto is null)
            throw new QrError("El parámetro 'texto' es obligatorio.");
        if (texto.Length == 0)
            throw new QrError("El parámetro 'texto' no puede estar vacío.");

        var opc = opciones ?? new OpcionesQr();
        ValidarOpciones(opc);

        byte[] bytesUtf8;
        try
        {
            bytesUtf8 = Utf8Estricto.GetBytes(texto);
        }
        catch (EncoderFallbackException)
        {
            throw new QrError("El texto contiene un sustituto UTF-16 suelto y no puede codificarse en UTF-8.");
        }

        ModoQr modo = DeterminarModo(texto, opc.ForzarByte);
        bool incluirEci = modo == ModoQr.Byte &&
                          (opc.Eci == PoliticaEci.Siempre ||
                           (opc.Eci == PoliticaEci.Auto && ContieneByteNoAscii(bytesUtf8)));
        int numCaracteres = modo == ModoQr.Byte ? bytesUtf8.Length : texto.Length;

        int version = -1;
        for (int v = opc.VersionMinima ?? VersionMinima; v <= VersionMaxima; v++)
        {
            if (BitsSegmento(v, modo, numCaracteres, incluirEci) <= (long)TotalDatosCodewords(v, opc.Nivel) * 8)
            {
                version = v;
                break;
            }
        }
        if (version < 0)
            return null;

        NivelCorreccion nivel = opc.Nivel;
        if (opc.ElevarNivel)
        {
            for (int n = (int)nivel + 1; n <= (int)NivelCorreccion.H; n++)
            {
                if (BitsSegmento(version, modo, numCaracteres, incluirEci) <= (long)TotalDatosCodewords(version, (NivelCorreccion)n) * 8)
                    nivel = (NivelCorreccion)n;
                else
                    break;
            }
        }

        byte[] datos = ConstruirCodewordsDatos(texto, bytesUtf8, version, nivel, modo, incluirEci);
        byte[] codewords = IntercalarBloques(datos, version, nivel);

        int tamano = 17 + 4 * version;
        bool[][] modulos = CrearMatrizCuadrada(tamano);
        bool[][] esFuncion = CrearMatrizCuadrada(tamano);

        DibujarPatronesFuncion(modulos, esFuncion, version, nivel);
        ColocarCodewords(modulos, esFuncion, codewords);

        int mascara;
        if (opc.Mascara.HasValue)
        {
            mascara = opc.Mascara.Value;
        }
        else
        {
            mascara = 0;
            int mejorPuntuacion = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                AplicarMascara(modulos, esFuncion, m);
                DibujarBitsFormato(modulos, esFuncion, tamano, nivel, m);
                int puntuacion = CalcularPenalizacion(modulos);
                if (puntuacion < mejorPuntuacion)
                {
                    mejorPuntuacion = puntuacion;
                    mascara = m;
                }
                AplicarMascara(modulos, esFuncion, m);
            }
        }
        AplicarMascara(modulos, esFuncion, mascara);
        DibujarBitsFormato(modulos, esFuncion, tamano, nivel, mascara);

        int caracteres = new StringInfo(texto).LengthInTextElements;
        return new ResultadoQr(modulos, version, nivel, modo, mascara, incluirEci, bytesUtf8.Length, caracteres);
    }

    private static void ValidarOpciones(OpcionesQr opc)
    {
        if (opc.VersionMinima is int v && (v < VersionMinima || v > VersionMaxima))
            throw new QrError("'versionMinima' debe ser un entero entre 1 y 40.");
        if (opc.Mascara is int m && (m < 0 || m > 7))
            throw new QrError("'mascara' debe ser un entero entre 0 y 7.");
    }

    private static ModoQr DeterminarModo(string texto, bool forzarByte)
    {
        if (forzarByte)
            return ModoQr.Byte;

        bool soloDigitos = true;
        bool soloAlfanumerico = true;
        foreach (char c in texto)
        {
            if (c < '0' || c > '9')
                soloDigitos = false;
            if (Alfanumerico.IndexOf(c) < 0)
                soloAlfanumerico = false;
            if (!soloDigitos && !soloAlfanumerico)
                break;
        }
        if (soloDigitos)
            return ModoQr.Numerico;
        if (soloAlfanumerico)
            return ModoQr.Alfanumerico;
        return ModoQr.Byte;
    }

    private static bool ContieneByteNoAscii(byte[] bytes)
    {
        foreach (byte b in bytes)
        {
            if (b >= 0x80)
                return true;
        }
        return false;
    }

    /// <summary>Número de bits del indicador de conteo de caracteres según versión y modo.</summary>
    private static int BitsConteo(int version, ModoQr modo)
    {
        int grupo = version <= 9 ? 0 : (version <= 26 ? 1 : 2);
        return modo switch
        {
            ModoQr.Numerico => grupo == 0 ? 10 : (grupo == 1 ? 12 : 14),
            ModoQr.Alfanumerico => grupo == 0 ? 9 : (grupo == 1 ? 11 : 13),
            _ => grupo == 0 ? 8 : 16
        };
    }

    /// <summary>Bits totales del segmento (cabecera ECI opcional + modo + conteo + datos) para una versión dada.</summary>
    public static long BitsSegmento(int version, ModoQr modo, int numCaracteres, bool incluirEci)
    {
        long cabecera = 4 + BitsConteo(version, modo) + (incluirEci ? 12 : 0);
        long datos = modo switch
        {
            ModoQr.Numerico => (numCaracteres / 3) * 10 + (numCaracteres % 3 == 2 ? 7 : (numCaracteres % 3 == 1 ? 4 : 0)),
            ModoQr.Alfanumerico => (numCaracteres / 2) * 11 + (numCaracteres % 2) * 6,
            _ => (long)numCaracteres * 8
        };
        return cabecera + datos;
    }

    /// <summary>Módulos de datos crudos (sin patrones de función) de una versión: fórmula del estándar.</summary>
    public static int ModulosDatosCrudos(int version)
    {
        int resultado = (16 * version + 128) * version + 64;
        if (version >= 2)
        {
            int numAlineacion = version / 7 + 2;
            resultado -= (25 * numAlineacion - 10) * numAlineacion - 55;
            if (version >= 7)
                resultado -= 36;
        }
        return resultado;
    }

    /// <summary>Total de codewords (datos + corrección) de una versión.</summary>
    public static int TotalCodewords(int version) => ModulosDatosCrudos(version) / 8;

    /// <summary>Codewords de datos disponibles para una versión y nivel.</summary>
    public static int TotalDatosCodewords(int version, NivelCorreccion nivel)
    {
        return TotalCodewords(version) - BloquesPorNivel[(int)nivel][version] * EccPorBloque[(int)nivel][version];
    }

    private static byte[] ConstruirCodewordsDatos(string texto, byte[] bytesUtf8, int version, NivelCorreccion nivel, ModoQr modo, bool incluirEci)
    {
        var bits = new List<bool>(TotalDatosCodewords(version, nivel) * 8);
        if (incluirEci)
        {
            AgregarBits(bits, 0b0111, 4); // indicador de modo ECI
            AgregarBits(bits, 26, 8);     // asignación 26 = UTF-8
        }

        AgregarBits(bits, modo switch
        {
            ModoQr.Numerico => 0b0001,
            ModoQr.Alfanumerico => 0b0010,
            _ => 0b0100
        }, 4);

        int numCaracteres = modo == ModoQr.Byte ? bytesUtf8.Length : texto.Length;
        AgregarBits(bits, numCaracteres, BitsConteo(version, modo));

        switch (modo)
        {
            case ModoQr.Numerico:
                for (int i = 0; i < texto.Length; i += 3)
                {
                    int longitud = Math.Min(3, texto.Length - i);
                    int valor = 0;
                    for (int j = 0; j < longitud; j++)
                        valor = valor * 10 + (texto[i + j] - '0');
                    AgregarBits(bits, valor, longitud * 3 + 1);
                }
                break;
            case ModoQr.Alfanumerico:
                for (int i = 0; i < texto.Length; i += 2)
                {
                    int primero = Alfanumerico.IndexOf(texto[i]);
                    if (i + 1 < texto.Length)
                    {
                        int segundo = Alfanumerico.IndexOf(texto[i + 1]);
                        AgregarBits(bits, primero * 45 + segundo, 11);
                    }
                    else
                    {
                        AgregarBits(bits, primero, 6);
                    }
                }
                break;
            default:
                foreach (byte b in bytesUtf8)
                    AgregarBits(bits, b, 8);
                break;
        }

        int capacidadBits = TotalDatosCodewords(version, nivel) * 8;
        if (bits.Count > capacidadBits)
            throw new QrError("El texto no cabe en la versión seleccionada.");

        // Terminador de hasta 4 bits cero.
        int terminador = Math.Min(4, capacidadBits - bits.Count);
        AgregarBits(bits, 0, terminador);
        // Relleno hasta límite de byte.
        AgregarBits(bits, 0, (8 - bits.Count % 8) % 8);

        // Bytes de relleno alternos 0xEC / 0x11.
        for (int relleno = 0xEC; bits.Count < capacidadBits; relleno ^= 0xEC ^ 0x11)
            AgregarBits(bits, relleno, 8);

        var resultado = new byte[capacidadBits / 8];
        for (int i = 0; i < bits.Count; i++)
        {
            if (bits[i])
                resultado[i >> 3] |= (byte)(1 << (7 - (i & 7)));
        }
        return resultado;
    }

    private static void AgregarBits(List<bool> bits, int valor, int cantidad)
    {
        for (int i = cantidad - 1; i >= 0; i--)
            bits.Add(((valor >> i) & 1) != 0);
    }

    private static byte[] IntercalarBloques(byte[] datos, int version, NivelCorreccion nivel)
    {
        int totalCodewords = TotalCodewords(version);
        int eccPorBloque = EccPorBloque[(int)nivel][version];
        int numBloques = BloquesPorNivel[(int)nivel][version];
        int totalDatos = totalCodewords - numBloques * eccPorBloque;
        int bloquesCortos = numBloques - totalDatos % numBloques;
        int longitudCorta = totalDatos / numBloques;

        var bloquesDatos = new byte[numBloques][];
        var bloquesEcc = new byte[numBloques][];
        int pos = 0;
        for (int i = 0; i < numBloques; i++)
        {
            int longitud = longitudCorta + (i < bloquesCortos ? 0 : 1);
            var bloque = new byte[longitud];
            Array.Copy(datos, pos, bloque, 0, longitud);
            pos += longitud;
            bloquesDatos[i] = bloque;
            bloquesEcc[i] = CalcularRestoRs(bloque, CalcularDivisorRs(eccPorBloque));
        }

        var resultado = new byte[totalCodewords];
        int idx = 0;
        int longitudMaxima = bloquesCortos < numBloques ? longitudCorta + 1 : longitudCorta;
        for (int i = 0; i < longitudMaxima; i++)
        {
            for (int b = 0; b < numBloques; b++)
            {
                if (i < bloquesDatos[b].Length)
                    resultado[idx++] = bloquesDatos[b][i];
            }
        }
        for (int i = 0; i < eccPorBloque; i++)
        {
            for (int b = 0; b < numBloques; b++)
                resultado[idx++] = bloquesEcc[b][i];
        }
        return resultado;
    }

    private static byte[] CalcularDivisorRs(int grado)
    {
        var resultado = new byte[grado];
        resultado[grado - 1] = 1;
        int raiz = 1;
        for (int i = 0; i < grado; i++)
        {
            for (int j = 0; j < resultado.Length; j++)
            {
                resultado[j] = (byte)MultiplicarRs(resultado[j] & 0xFF, raiz);
                if (j + 1 < resultado.Length)
                    resultado[j] ^= resultado[j + 1];
            }
            raiz = MultiplicarRs(raiz, 0x02);
        }
        return resultado;
    }

    private static byte[] CalcularRestoRs(byte[] datos, byte[] divisor)
    {
        var resultado = new byte[divisor.Length];
        foreach (byte b in datos)
        {
            int factor = (b ^ resultado[0]) & 0xFF;
            Array.Copy(resultado, 1, resultado, 0, resultado.Length - 1);
            resultado[resultado.Length - 1] = 0;
            for (int i = 0; i < resultado.Length; i++)
                resultado[i] ^= (byte)MultiplicarRs(divisor[i] & 0xFF, factor);
        }
        return resultado;
    }

    private static int MultiplicarRs(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return z;
    }

    private static bool[][] CrearMatrizCuadrada(int tamano)
    {
        var matriz = new bool[tamano][];
        for (int i = 0; i < tamano; i++)
            matriz[i] = new bool[tamano];
        return matriz;
    }

    private static int[] PosicionesAlineacion(int version)
    {
        if (version == 1)
            return Array.Empty<int>();
        int num = version / 7 + 2;
        int paso = version == 32 ? 26 : (version * 4 + num * 2 + 1) / (num * 2 - 2) * 2;
        var resultado = new int[num];
        resultado[0] = 6;
        for (int i = num - 1, pos = version * 4 + 10; i >= 1; i--, pos -= paso)
            resultado[i] = pos;
        return resultado;
    }

    private static void DibujarPatronesFuncion(bool[][] modulos, bool[][] esFuncion, int version, NivelCorreccion nivel)
    {
        int tamano = modulos.Length;

        // Patrones de sincronización (fila 6 y columna 6).
        for (int i = 0; i < tamano; i++)
        {
            EstablecerFuncion(modulos, esFuncion, 6, i, i % 2 == 0);
            EstablecerFuncion(modulos, esFuncion, i, 6, i % 2 == 0);
        }

        // Patrones localizadores (centros en (3,3), (tamano-4,3) y (3,tamano-4)).
        DibujarLocalizador(modulos, esFuncion, 3, 3);
        DibujarLocalizador(modulos, esFuncion, tamano - 4, 3);
        DibujarLocalizador(modulos, esFuncion, 3, tamano - 4);

        // Patrones de alineación.
        int[] posiciones = PosicionesAlineacion(version);
        int numAlineacion = posiciones.Length;
        for (int i = 0; i < numAlineacion; i++)
        {
            for (int j = 0; j < numAlineacion; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == numAlineacion - 1) || (i == numAlineacion - 1 && j == 0))
                    continue;
                DibujarAlineacion(modulos, esFuncion, posiciones[i], posiciones[j]);
            }
        }

        // Reserva y dibujo provisional de los bits de formato (máscara 0; se reescriben al final).
        DibujarBitsFormato(modulos, esFuncion, tamano, nivel, 0);

        // Información de versión (versiones 7–40).
        if (version >= 7)
            DibujarInfoVersion(modulos, esFuncion, version);
    }

    private static void EstablecerFuncion(bool[][] modulos, bool[][] esFuncion, int x, int y, bool oscuro)
    {
        modulos[y][x] = oscuro;
        esFuncion[y][x] = true;
    }

    private static void DibujarLocalizador(bool[][] modulos, bool[][] esFuncion, int centroX, int centroY)
    {
        int tamano = modulos.Length;
        for (int dy = -4; dy <= 4; dy++)
        {
            for (int dx = -4; dx <= 4; dx++)
            {
                int distancia = Math.Max(Math.Abs(dx), Math.Abs(dy));
                int x = centroX + dx;
                int y = centroY + dy;
                if (x >= 0 && x < tamano && y >= 0 && y < tamano)
                    EstablecerFuncion(modulos, esFuncion, x, y, distancia != 2 && distancia != 4);
            }
        }
    }

    private static void DibujarAlineacion(bool[][] modulos, bool[][] esFuncion, int centroX, int centroY)
    {
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
                EstablecerFuncion(modulos, esFuncion, centroX + dx, centroY + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }
    }

    private static void DibujarBitsFormato(bool[][] modulos, bool[][] esFuncion, int tamano, NivelCorreccion nivel, int mascara)
    {
        int bitsNivel = nivel switch
        {
            NivelCorreccion.L => 1,
            NivelCorreccion.M => 0,
            NivelCorreccion.Q => 3,
            _ => 2
        };
        int datos = (bitsNivel << 3) | mascara;
        int resto = datos;
        for (int i = 0; i < 10; i++)
            resto = (resto << 1) ^ ((resto >> 9) * 0x537);
        int bits = ((datos << 10) | resto) ^ 0x5412;

        // Primera copia (alrededor del localizador superior izquierdo).
        for (int i = 0; i <= 5; i++)
            EstablecerFuncion(modulos, esFuncion, 8, i, ObtenerBit(bits, i));
        EstablecerFuncion(modulos, esFuncion, 8, 7, ObtenerBit(bits, 6));
        EstablecerFuncion(modulos, esFuncion, 8, 8, ObtenerBit(bits, 7));
        EstablecerFuncion(modulos, esFuncion, 7, 8, ObtenerBit(bits, 8));
        for (int i = 9; i < 15; i++)
            EstablecerFuncion(modulos, esFuncion, 14 - i, 8, ObtenerBit(bits, i));

        // Segunda copia (esquina inferior izquierda y superior derecha).
        for (int i = 0; i < 8; i++)
            EstablecerFuncion(modulos, esFuncion, tamano - 1 - i, 8, ObtenerBit(bits, i));
        for (int i = 8; i < 15; i++)
            EstablecerFuncion(modulos, esFuncion, 8, tamano - 15 + i, ObtenerBit(bits, i));
        // Módulo oscuro fijo.
        EstablecerFuncion(modulos, esFuncion, 8, tamano - 8, true);
    }

    private static void DibujarInfoVersion(bool[][] modulos, bool[][] esFuncion, int version)
    {
        int resto = version;
        for (int i = 0; i < 12; i++)
            resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
        int bits = (version << 12) | resto;
        int tamano = modulos.Length;
        for (int i = 0; i < 18; i++)
        {
            bool bit = ObtenerBit(bits, i);
            int a = tamano - 11 + i % 3;
            int b = i / 3;
            EstablecerFuncion(modulos, esFuncion, a, b, bit);
            EstablecerFuncion(modulos, esFuncion, b, a, bit);
        }
    }

    private static bool ObtenerBit(int valor, int indice) => ((valor >> indice) & 1) != 0;

    private static void ColocarCodewords(bool[][] modulos, bool[][] esFuncion, byte[] datos)
    {
        int tamano = modulos.Length;
        int bit = 0;
        for (int derecha = tamano - 1; derecha >= 1; derecha -= 2)
        {
            if (derecha == 6)
                derecha = 5;
            for (int vertical = 0; vertical < tamano; vertical++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int x = derecha - j;
                    bool haciaArriba = ((derecha + 1) & 2) == 0;
                    int y = haciaArriba ? tamano - 1 - vertical : vertical;
                    if (!esFuncion[y][x] && bit < datos.Length * 8)
                    {
                        modulos[y][x] = ObtenerBit(datos[bit >> 3], 7 - (bit & 7));
                        bit++;
                    }
                }
            }
        }
    }

    private static void AplicarMascara(bool[][] modulos, bool[][] esFuncion, int mascara)
    {
        int tamano = modulos.Length;
        for (int y = 0; y < tamano; y++)
        {
            for (int x = 0; x < tamano; x++)
            {
                if (!esFuncion[y][x] && BitMascara(mascara, x, y))
                    modulos[y][x] = !modulos[y][x];
            }
        }
    }

    private static bool BitMascara(int mascara, int x, int y) => mascara switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (x / 3 + y / 2) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0
    };

    private const int PenalizacionN1 = 3;
    private const int PenalizacionN2 = 3;
    private const int PenalizacionN3 = 40;
    private const int PenalizacionN4 = 10;

    /// <summary>Penalización ISO/Nayuki: reglas N1 (rachas), N2 (bloques 2×2), N3 (1:1:3:1:1) y N4 (balance).</summary>
    public static int CalcularPenalizacion(bool[][] modulos)
    {
        int tamano = modulos.Length;
        int resultado = 0;

        for (int y = 0; y < tamano; y++)
        {
            bool colorRacha = false;
            int longitudRacha = 0;
            var historial = new int[7];
            for (int x = 0; x < tamano; x++)
            {
                if (modulos[y][x] == colorRacha)
                {
                    longitudRacha++;
                    if (longitudRacha == 5)
                        resultado += PenalizacionN1;
                    else if (longitudRacha > 5)
                        resultado++;
                }
                else
                {
                    AgregarHistorialRacha(longitudRacha, historial, tamano);
                    if (!colorRacha)
                        resultado += ContarPatronesLocalizador(historial) * PenalizacionN3;
                    colorRacha = modulos[y][x];
                    longitudRacha = 1;
                }
            }
            resultado += TerminarYContarRacha(colorRacha, longitudRacha, historial, tamano) * PenalizacionN3;
        }

        for (int x = 0; x < tamano; x++)
        {
            bool colorRacha = false;
            int longitudRacha = 0;
            var historial = new int[7];
            for (int y = 0; y < tamano; y++)
            {
                if (modulos[y][x] == colorRacha)
                {
                    longitudRacha++;
                    if (longitudRacha == 5)
                        resultado += PenalizacionN1;
                    else if (longitudRacha > 5)
                        resultado++;
                }
                else
                {
                    AgregarHistorialRacha(longitudRacha, historial, tamano);
                    if (!colorRacha)
                        resultado += ContarPatronesLocalizador(historial) * PenalizacionN3;
                    colorRacha = modulos[y][x];
                    longitudRacha = 1;
                }
            }
            resultado += TerminarYContarRacha(colorRacha, longitudRacha, historial, tamano) * PenalizacionN3;
        }

        for (int y = 0; y < tamano - 1; y++)
        {
            for (int x = 0; x < tamano - 1; x++)
            {
                bool color = modulos[y][x];
                if (color == modulos[y][x + 1] && color == modulos[y + 1][x] && color == modulos[y + 1][x + 1])
                    resultado += PenalizacionN2;
            }
        }

        int oscuros = 0;
        for (int y = 0; y < tamano; y++)
        {
            for (int x = 0; x < tamano; x++)
            {
                if (modulos[y][x])
                    oscuros++;
            }
        }
        int total = tamano * tamano;
        // Menor k >= 0 tal que (45-5k)% <= oscuros/total <= (55+5k)%.
        // En matrices hipotéticas de lado par con exactamente 50 % de módulos oscuros el redondeo
        // hacia arriba daría -1: se blinda con Math.Max(0, ...) para que k nunca sea negativo.
        int k = Math.Max(0, (Math.Abs(oscuros * 20 - total * 10) + total - 1) / total - 1);
        resultado += k * PenalizacionN4;
        return resultado;
    }

    private static void AgregarHistorialRacha(int longitudRacha, int[] historial, int tamano)
    {
        if (historial[0] == 0)
            longitudRacha += tamano; // borde claro virtual (zona de silencio)
        Array.Copy(historial, 0, historial, 1, historial.Length - 1);
        historial[0] = longitudRacha;
    }

    private static int ContarPatronesLocalizador(int[] historial)
    {
        int n = historial[1];
        bool nucleo = n > 0 && historial[2] == n && historial[3] == n * 3 && historial[4] == n && historial[5] == n;
        return (nucleo && historial[0] >= n * 4 && historial[6] >= n ? 1 : 0)
             + (nucleo && historial[6] >= n * 4 && historial[0] >= n ? 1 : 0);
    }

    private static int TerminarYContarRacha(bool colorRacha, int longitudRacha, int[] historial, int tamano)
    {
        if (colorRacha)
        {
            AgregarHistorialRacha(longitudRacha, historial, tamano);
            longitudRacha = 0;
        }
        longitudRacha += tamano; // borde claro virtual final
        AgregarHistorialRacha(longitudRacha, historial, tamano);
        return ContarPatronesLocalizador(historial);
    }
}
