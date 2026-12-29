using System.Globalization;
using System.Text;

namespace Latino.Plugin.Qr.Tests;

/// <summary>Resultado de decodificar una matriz QR con el decodificador estricto de pruebas.</summary>
public sealed class ResultadoDecodificado
{
    public required string Texto { get; init; }
    public required int Version { get; init; }
    public required string Nivel { get; init; }
    public required int Mascara { get; init; }
    public required string Modo { get; init; }
    public required bool Eci { get; init; }
    public required int BytesUtf8 { get; init; }
    public required int Bloques { get; init; }
    public required int CodewordsDatos { get; init; }
}

/// <summary>
/// Decodificador QR estricto para el arnés de pruebas (solo BCL, sin reutilizar código del plugin).
/// Verifica BCH de formato y versión, desenmascara, desintercala bloques, exige síndromes
/// Reed-Solomon == 0, comprueba el relleno del flujo de datos y recupera el texto original.
/// No corrige errores: cualquier inconsistencia lanza <see cref="InvalidDataException"/>.
/// </summary>
public static class QrDecoder
{
    private const string Alfanumerico = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
    private static readonly UTF8Encoding Utf8Estricto = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Tablas propias del decodificador (independientes del código de producción): [nivel][versión].
    private static readonly int[][] EccPorBloque =
    {
        new[] { -1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new[] { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
        new[] { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        new[] { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 }
    };

    private static readonly int[][] BloquesPorNivel =
    {
        new[] { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
        new[] { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
        new[] { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
        new[] { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 }
    };

    private static readonly string[] Niveles = { "L", "M", "Q", "H" };

    /// <summary>Decodifica desde filas de texto compuestas por '0' y '1'.</summary>
    public static ResultadoDecodificado DecodificarFilas(IReadOnlyList<string> filas)
    {
        int n = filas.Count;
        var modulos = new bool[n][];
        for (int y = 0; y < n; y++)
        {
            string fila = filas[y];
            if (fila.Length != n)
                throw new InvalidDataException("La fila " + y + " no tiene longitud " + n + ".");
            modulos[y] = new bool[n];
            for (int x = 0; x < n; x++)
            {
                char c = fila[x];
                if (c != '0' && c != '1')
                    throw new InvalidDataException("Carácter inválido en la matriz: '" + c + "'.");
                modulos[y][x] = c == '1';
            }
        }
        return Decodificar(modulos);
    }

    /// <summary>Decodifica una matriz de módulos (true = oscuro), sin margen.</summary>
    public static ResultadoDecodificado Decodificar(bool[][] modulos)
    {
        if (modulos is null || modulos.Length < 21 || modulos.Length > 177 || (modulos.Length - 17) % 4 != 0)
            throw new InvalidDataException("Tamaño de matriz QR inválido.");
        int n = modulos.Length;
        foreach (bool[] fila in modulos)
        {
            if (fila is null || fila.Length != n)
                throw new InvalidDataException("La matriz no es cuadrada.");
        }
        int version = (n - 17) / 4;
        bool[][] funciones = MapaFunciones(version);

        if (!modulos[n - 8][8])
            throw new InvalidDataException("Falta el módulo oscuro fijo (8, N-8).");

        int formato1 = ValidarFormato(LeerBitsFormato(modulos, false), 1);
        int formato2 = ValidarFormato(LeerBitsFormato(modulos, true), 2);
        if (formato1 != formato2)
            throw new InvalidDataException("Las dos copias de la información de formato no coinciden.");
        int mascara = formato1 & 7;
        int idxNivel = (formato1 >> 3) & 3;
        int idxNivelTabla = idxNivel switch { 1 => 0, 0 => 1, 3 => 2, 2 => 3, _ => throw new InvalidDataException("Nivel de corrección inválido.") };

        if (version >= 7)
        {
            int v1 = ValidarVersion(LeerBitsVersion(modulos, false), version, 1);
            int v2 = ValidarVersion(LeerBitsVersion(modulos, true), version, 2);
            if (v1 != v2)
                throw new InvalidDataException("Las dos copias de la información de versión no coinciden.");
        }

        // Desenmascarar y leer el flujo de bits en zigzag.
        var bits = new List<bool>(n * n);
        for (int derecha = n - 1; derecha >= 1; derecha -= 2)
        {
            if (derecha == 6)
                derecha = 5;
            for (int vertical = 0; vertical < n; vertical++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int x = derecha - j;
                    bool haciaArriba = ((derecha + 1) & 2) == 0;
                    int y = haciaArriba ? n - 1 - vertical : vertical;
                    if (!funciones[y][x])
                        bits.Add(modulos[y][x] ^ BitMascara(mascara, x, y));
                }
            }
        }

        int totalCodewords = bits.Count / 8;
        for (int i = totalCodewords * 8; i < bits.Count; i++)
        {
            if (bits[i])
                throw new InvalidDataException("Los bits de resto finales deben ser cero tras desenmascarar.");
        }

        var codewords = new byte[totalCodewords];
        for (int i = 0; i < totalCodewords * 8; i++)
        {
            if (bits[i])
                codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));
        }

        // Desintercalar bloques.
        int eccPorBloque = EccPorBloque[idxNivelTabla][version];
        int numBloques = BloquesPorNivel[idxNivelTabla][version];
        int totalDatos = totalCodewords - numBloques * eccPorBloque;
        if (totalDatos <= 0)
            throw new InvalidDataException("Capacidad de datos inconsistente para versión/nivel.");
        int bloquesCortos = numBloques - totalDatos % numBloques;
        int longitudCorta = totalDatos / numBloques;
        int longitudMaxima = longitudCorta + (bloquesCortos < numBloques ? 1 : 0);
        var datosBloques = new byte[numBloques][];
        var eccBloques = new byte[numBloques][];
        for (int b = 0; b < numBloques; b++)
        {
            datosBloques[b] = new byte[longitudCorta + (b < bloquesCortos ? 0 : 1)];
            eccBloques[b] = new byte[eccPorBloque];
        }
        int pos = 0;
        for (int i = 0; i < longitudMaxima; i++)
        {
            for (int b = 0; b < numBloques; b++)
            {
                if (i < datosBloques[b].Length)
                    datosBloques[b][i] = codewords[pos++];
            }
        }
        for (int i = 0; i < eccPorBloque; i++)
        {
            for (int b = 0; b < numBloques; b++)
                eccBloques[b][i] = codewords[pos++];
        }
        if (pos != totalCodewords)
            throw new InvalidDataException("El desintercalado no consumió todos los codewords.");

        // Síndromes Reed-Solomon estrictos (deben ser todos cero).
        for (int b = 0; b < numBloques; b++)
        {
            var bloque = new byte[datosBloques[b].Length + eccPorBloque];
            Array.Copy(datosBloques[b], 0, bloque, 0, datosBloques[b].Length);
            Array.Copy(eccBloques[b], 0, bloque, datosBloques[b].Length, eccPorBloque);
            for (int j = 0; j < eccPorBloque; j++)
            {
                int raiz = PotenciaGf(2, j);
                int sindrome = 0;
                foreach (byte c in bloque)
                    sindrome = MultiplicarGf(sindrome, raiz) ^ c;
                if (sindrome != 0)
                    throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture,
                        "Síndrome Reed-Solomon no nulo en el bloque {0} (syndrome[{1}] = 0x{2:X2}).", b, j, sindrome));
            }
        }

        var datos = new byte[totalDatos];
        int dp = 0;
        for (int b = 0; b < numBloques; b++)
        {
            Array.Copy(datosBloques[b], 0, datos, dp, datosBloques[b].Length);
            dp += datosBloques[b].Length;
        }

        // Parsear segmentos del flujo de datos.
        var lector = new LectorBits(datos);
        var texto = new StringBuilder();
        bool eci = false;
        string modo = string.Empty;
        int segmentos = 0;
        bool terminado = false;
        while (lector.BitsRestantes >= 4)
        {
            int indicadorModo = lector.Leer(4);
            if (indicadorModo == 0)
            {
                terminado = true;
                break;
            }
            if (indicadorModo == 7)
            {
                int asignacion = lector.Leer(8);
                if (asignacion != 26)
                    throw new InvalidDataException("Asignación ECI no soportada por el decodificador de pruebas: " + asignacion + ".");
                eci = true;
                continue;
            }
            string modoSegmento;
            int conteo;
            switch (indicadorModo)
            {
                case 1: modoSegmento = "numerico"; conteo = lector.Leer(BitsConteo(version, 1)); break;
                case 2: modoSegmento = "alfanumerico"; conteo = lector.Leer(BitsConteo(version, 2)); break;
                case 4: modoSegmento = "byte"; conteo = lector.Leer(BitsConteo(version, 4)); break;
                default: throw new InvalidDataException("Indicador de modo QR desconocido: " + indicadorModo + ".");
            }
            if (segmentos == 0)
                modo = modoSegmento;
            else if (modo != modoSegmento)
                modo = "mixto";
            segmentos++;

            switch (indicadorModo)
            {
                case 1:
                    DecodificarNumerico(lector, conteo, texto);
                    break;
                case 2:
                    DecodificarAlfanumerico(lector, conteo, texto);
                    break;
                default:
                    DecodificarByte(lector, conteo, texto);
                    break;
            }
        }

        if (segmentos == 0)
            throw new InvalidDataException("El flujo de datos no contiene ningún segmento.");

        // Bits restantes hasta el límite de byte deben ser cero.
        int bitsHastaByte = lector.BitsRestantes % 8;
        for (int i = 0; i < bitsHastaByte; i++)
        {
            if (lector.Leer(1) != 0)
                throw new InvalidDataException("Los bits de terminador/relleno hasta el límite de byte deben ser cero.");
        }
        // Bytes de relleno restantes: 0xEC, 0x11 alternos empezando por 0xEC.
        int rellenoEsperado = 0xEC;
        while (lector.BitsRestantes >= 8)
        {
            int valor = lector.Leer(8);
            if (valor != rellenoEsperado)
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture,
                    "Byte de relleno inesperado 0x{0:X2} (se esperaba 0x{1:X2}).", valor, rellenoEsperado));
            rellenoEsperado = rellenoEsperado == 0xEC ? 0x11 : 0xEC;
        }
        if (!terminado && lector.BitsRestantes != 0)
            throw new InvalidDataException("Sobran bits sin consumir en el flujo de datos.");

        string resultadoTexto = texto.ToString();
        return new ResultadoDecodificado
        {
            Texto = resultadoTexto,
            Version = version,
            Nivel = Niveles[idxNivelTabla],
            Mascara = mascara,
            Modo = modo,
            Eci = eci,
            BytesUtf8 = Utf8Estricto.GetByteCount(resultadoTexto),
            Bloques = numBloques,
            CodewordsDatos = totalDatos
        };
    }

    /// <summary>Módulos de datos crudos (sin patrones de función) de una versión según el estándar.</summary>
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

    /// <summary>Codewords de datos para versión e índice de nivel (0=L, 1=M, 2=Q, 3=H).</summary>
    public static int TotalDatosCodewords(int version, int idxNivel) =>
        TotalCodewords(version) - BloquesPorNivel[idxNivel][version] * EccPorBloque[idxNivel][version];

    /// <summary>Capacidad máxima de caracteres (sin ECI) para versión, nivel y modo (1=numerico, 2=alfanumerico, 4=byte).</summary>
    public static int CapacidadMaxima(int version, int idxNivel, int indicadorModo)
    {
        long bits = (long)TotalDatosCodewords(version, idxNivel) * 8;
        long disponibles = bits - 4 - BitsConteo(version, indicadorModo);
        if (disponibles < 0)
            return 0;
        return indicadorModo switch
        {
            1 => (int)(disponibles / 10 * 3 + (disponibles % 10 >= 7 ? 2 : disponibles % 10 >= 4 ? 1 : 0)),
            2 => (int)(disponibles / 11 * 2 + (disponibles % 11 >= 6 ? 1 : 0)),
            _ => (int)(disponibles / 8)
        };
    }

    private static int BitsConteo(int version, int indicadorModo)
    {
        int grupo = version <= 9 ? 0 : (version <= 26 ? 1 : 2);
        return indicadorModo switch
        {
            1 => grupo == 0 ? 10 : (grupo == 1 ? 12 : 14),
            2 => grupo == 0 ? 9 : (grupo == 1 ? 11 : 13),
            _ => grupo == 0 ? 8 : 16
        };
    }

    private static void DecodificarNumerico(LectorBits lector, int conteo, StringBuilder texto)
    {
        int restantes = conteo;
        while (restantes > 0)
        {
            int grupo = Math.Min(3, restantes);
            int bits = grupo == 3 ? 10 : (grupo == 2 ? 7 : 4);
            int valor = lector.Leer(bits);
            int maximo = grupo == 3 ? 999 : (grupo == 2 ? 99 : 9);
            if (valor > maximo)
                throw new InvalidDataException("Grupo numérico fuera de rango: " + valor + ".");
            texto.Append(valor.ToString("D" + grupo.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
            restantes -= grupo;
        }
    }

    private static void DecodificarAlfanumerico(LectorBits lector, int conteo, StringBuilder texto)
    {
        int restantes = conteo;
        while (restantes > 0)
        {
            if (restantes >= 2)
            {
                int valor = lector.Leer(11);
                int primero = valor / 45;
                int segundo = valor % 45;
                if (primero >= 45)
                    throw new InvalidDataException("Par alfanumérico fuera de rango: " + valor + ".");
                texto.Append(Alfanumerico[primero]).Append(Alfanumerico[segundo]);
                restantes -= 2;
            }
            else
            {
                int valor = lector.Leer(6);
                if (valor >= 45)
                    throw new InvalidDataException("Carácter alfanumérico fuera de rango: " + valor + ".");
                texto.Append(Alfanumerico[valor]);
                restantes -= 1;
            }
        }
    }

    private static void DecodificarByte(LectorBits lector, int conteo, StringBuilder texto)
    {
        if (conteo * 8 > lector.BitsRestantes)
            throw new InvalidDataException("Conteo de bytes excede los bits disponibles.");
        var bytes = new byte[conteo];
        for (int i = 0; i < conteo; i++)
            bytes[i] = (byte)lector.Leer(8);
        try
        {
            texto.Append(Utf8Estricto.GetString(bytes));
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("Los bytes del segmento no son UTF-8 válido.");
        }
    }

    private static int LeerBitsFormato(bool[][] m, bool segunda)
    {
        int n = m.Length;
        int bits = 0;
        for (int i = 0; i < 15; i++)
        {
            bool b;
            if (!segunda)
            {
                if (i <= 5) b = m[i][8];
                else if (i == 6) b = m[7][8];
                else if (i == 7) b = m[8][8];
                else if (i == 8) b = m[8][7];
                else b = m[8][14 - i];
            }
            else
            {
                if (i < 8) b = m[8][n - 1 - i];
                else b = m[n - 15 + i][8];
            }
            if (b) bits |= 1 << i;
        }
        return bits;
    }

    private static int ValidarFormato(int bits, int copia)
    {
        int datos = (bits ^ 0x5412) >> 10;
        int resto = datos;
        for (int i = 0; i < 10; i++)
            resto = (resto << 1) ^ ((resto >> 9) * 0x537);
        int esperado = ((datos << 10) | resto) ^ 0x5412;
        if (esperado != bits)
            throw new InvalidDataException("Información de formato inválida (BCH) en la copia " + copia + ".");
        return datos;
    }

    private static int LeerBitsVersion(bool[][] m, bool segunda)
    {
        int n = m.Length;
        int bits = 0;
        for (int i = 0; i < 18; i++)
        {
            int a = n - 11 + i % 3;
            int b = i / 3;
            bool bit = segunda ? m[a][b] : m[b][a];
            if (bit) bits |= 1 << i;
        }
        return bits;
    }

    private static int ValidarVersion(int bits, int version, int copia)
    {
        int leida = bits >> 12;
        int resto = leida;
        for (int i = 0; i < 12; i++)
            resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
        int esperado = (leida << 12) | resto;
        if (esperado != bits || leida != version)
            throw new InvalidDataException("Información de versión inválida (BCH) en la copia " + copia + ".");
        return leida;
    }

    private static bool[][] MapaFunciones(int version)
    {
        int n = 17 + 4 * version;
        var f = new bool[n][];
        for (int i = 0; i < n; i++)
            f[i] = new bool[n];

        void MarcarArea(int cx, int cy, int radio)
        {
            for (int dy = -radio; dy <= radio; dy++)
            {
                for (int dx = -radio; dx <= radio; dx++)
                {
                    int x = cx + dx;
                    int y = cy + dy;
                    if (x >= 0 && x < n && y >= 0 && y < n)
                        f[y][x] = true;
                }
            }
        }

        MarcarArea(3, 3, 4);
        MarcarArea(n - 4, 3, 4);
        MarcarArea(3, n - 4, 4);

        for (int i = 0; i < n; i++)
        {
            f[6][i] = true;
            f[i][6] = true;
        }

        int[] pos = PosicionesAlineacion(version);
        for (int i = 0; i < pos.Length; i++)
        {
            for (int j = 0; j < pos.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == pos.Length - 1) || (i == pos.Length - 1 && j == 0))
                    continue;
                MarcarArea(pos[i], pos[j], 2);
            }
        }

        for (int i = 0; i <= 5; i++)
            f[i][8] = true;
        f[7][8] = true;
        f[8][8] = true;
        f[8][7] = true;
        for (int i = 9; i < 15; i++)
            f[8][14 - i] = true;
        for (int i = 0; i < 8; i++)
            f[8][n - 1 - i] = true;
        for (int i = 8; i < 15; i++)
            f[n - 15 + i][8] = true;
        f[n - 8][8] = true;

        if (version >= 7)
        {
            for (int i = 0; i < 18; i++)
            {
                int a = n - 11 + i % 3;
                int b = i / 3;
                f[b][a] = true;
                f[a][b] = true;
            }
        }
        return f;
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

    private static int MultiplicarGf(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return z;
    }

    private static int PotenciaGf(int baseGf, int exponente)
    {
        int resultado = 1;
        for (int i = 0; i < exponente; i++)
            resultado = MultiplicarGf(resultado, baseGf);
        return resultado;
    }

    /// <summary>Lector de bits MSB-primero sobre codewords de datos; lanza si se agota.</summary>
    private sealed class LectorBits
    {
        private readonly byte[] _datos;
        private int _pos;

        public LectorBits(byte[] datos) => _datos = datos;

        public int BitsRestantes => _datos.Length * 8 - _pos;

        public int Leer(int cantidad)
        {
            if (cantidad < 0 || cantidad > 24)
                throw new InvalidDataException("Cantidad de bits inválida: " + cantidad + ".");
            if (cantidad > BitsRestantes)
                throw new InvalidDataException("Fin inesperado del flujo de datos.");
            int valor = 0;
            for (int i = 0; i < cantidad; i++)
            {
                int bit = (_datos[_pos >> 3] >> (7 - (_pos & 7))) & 1;
                valor = (valor << 1) | bit;
                _pos++;
            }
            return valor;
        }
    }
}
