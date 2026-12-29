using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Latino.Plugin.Qr.Core;
using Xunit;

namespace Latino.Plugin.Qr.Tests;

public sealed class QrEncoderTests
{
    private static readonly string[] Niveles = { "L", "M", "Q", "H" };

    private static string TextoDeLongitud(string modo, int longitud)
    {
        return modo switch
        {
            "numerico" => new string((char)('0' + longitud % 10), longitud),
            "alfanumerico" => new string((char)('A' + longitud % 26), longitud),
            _ => new string((char)('a' + longitud % 26), longitud)
        };
    }

    private static int IndicadorModo(string modo) => modo switch
    {
        "numerico" => 1,
        "alfanumerico" => 2,
        _ => 4
    };

    private static string MatrizComoTexto(bool[][] modulos)
    {
        var sb = new StringBuilder();
        for (int y = 0; y < modulos.Length; y++)
        {
            if (y > 0)
                sb.Append('\n');
            foreach (bool b in modulos[y])
                sb.Append(b ? '1' : '0');
        }
        return sb.ToString();
    }

    // -----------------------------------------------------------------
    // 160 combinaciones (v1–v40 × L/M/Q/H): ida y vuelta completa
    // -----------------------------------------------------------------
    [Fact]
    public void Todas_Las_160_Combinaciones_Version_Nivel_Roundtrip()
    {
        var combinaciones = new List<(int version, int idxNivel, string nivel, ResultadoDecodificado decodificado)>();
        foreach (string nivel in Niveles)
        {
            for (int version = 1; version <= 40; version++)
            {
                string texto = "QR v" + version.ToString(CultureInfo.InvariantCulture) + "-" + nivel;
                var resultado = QrEncoder.Codificar(texto, new OpcionesQr
                {
                    Nivel = Enum.Parse<NivelCorreccion>(nivel),
                    VersionMinima = version
                });
                Assert.Equal(version, resultado.Version);
                Assert.Equal(nivel, resultado.NombreNivel);
                Assert.Equal(17 + 4 * version, resultado.ModulosPorLado);
                Assert.Equal(17 + 4 * version, resultado.Modulos.Length);
                Assert.All(resultado.Modulos, fila => Assert.Equal(17 + 4 * version, fila.Length));

                var dec = QrDecoder.Decodificar(resultado.Modulos);
                Assert.Equal(texto, dec.Texto);
                Assert.Equal(version, dec.Version);
                Assert.Equal(nivel, dec.Nivel);
                Assert.Equal(resultado.Mascara, dec.Mascara);
                combinaciones.Add((version, Array.IndexOf(Niveles, nivel), nivel, dec));
            }
        }

        Assert.Equal(160, combinaciones.Count);
        Assert.Equal(160, combinaciones.Select(c => (c.version, c.idxNivel)).Distinct().Count());
    }

    // -----------------------------------------------------------------
    // Límites exactos de capacidad (entra max, falla max + 1) para las 160 combinaciones × 3 modos
    // -----------------------------------------------------------------
    [Fact]
    public void Limites_Exactos_De_Capacidad_En_Las_160_Combinaciones()
    {
        int comprobaciones = 0;
        foreach (string modo in new[] { "numerico", "alfanumerico", "byte" })
        {
            int indicador = IndicadorModo(modo);
            for (int idxNivel = 0; idxNivel < 4; idxNivel++)
            {
                var nivel = (NivelCorreccion)idxNivel;
                for (int version = 1; version <= 40; version++)
                {
                    int maximo = QrDecoder.CapacidadMaxima(version, idxNivel, indicador);
                    Assert.True(maximo > 0, $"Capacidad no positiva en v{version} {Niveles[idxNivel]} {modo}");

                    // Entra el máximo exacto en la versión pedida.
                    string textoMax = TextoDeLongitud(modo, maximo);
                    var resMax = QrEncoder.Codificar(textoMax, new OpcionesQr { Nivel = nivel, VersionMinima = version });
                    Assert.Equal(version, resMax.Version);
                    Assert.Equal(modo, resMax.NombreModo);
                    var dec = QrDecoder.Decodificar(resMax.Modulos);
                    Assert.Equal(textoMax, dec.Texto);
                    Assert.Equal(version, dec.Version);
                    Assert.Equal(Niveles[idxNivel], dec.Nivel);

                    // El máximo + 1 ya no cabe en esa versión.
                    string textoExceso = TextoDeLongitud(modo, maximo + 1);
                    if (version < 40)
                    {
                        var resExceso = QrEncoder.Codificar(textoExceso, new OpcionesQr { Nivel = nivel, VersionMinima = version });
                        Assert.Equal(version + 1, resExceso.Version);
                        Assert.Equal(textoExceso, QrDecoder.Decodificar(resExceso.Modulos).Texto);
                    }
                    else
                    {
                        var ex = Assert.Throws<QrError>(() => QrEncoder.Codificar(textoExceso, new OpcionesQr { Nivel = nivel, VersionMinima = version }));
                        Assert.Contains("no cabe", ex.Message);
                        Assert.False(QrEncoder.Cabe(textoExceso, new OpcionesQr { Nivel = nivel }));
                        Assert.True(QrEncoder.Cabe(textoMax, new OpcionesQr { Nivel = nivel }));
                    }
                    comprobaciones++;
                }
            }
        }
        Assert.Equal(40 * 4 * 3, comprobaciones);
    }

    // -----------------------------------------------------------------
    // Tabla §1.7 de la especificación (v1 y v40)
    // -----------------------------------------------------------------
    [Theory]
    [InlineData("L", 41, 25, 17)]
    [InlineData("M", 34, 20, 14)]
    [InlineData("Q", 27, 16, 11)]
    [InlineData("H", 17, 10, 7)]
    public void Capacidades_V1_Coinciden_Con_La_Spec(string nivel, int num, int alfa, int bytes)
    {
        var opc = new OpcionesQr { Nivel = Enum.Parse<NivelCorreccion>(nivel) };
        Assert.Equal(1, QrEncoder.Codificar(new string('1', num), opc).Version);
        Assert.Equal(2, QrEncoder.Codificar(new string('1', num + 1), opc).Version);
        Assert.Equal(1, QrEncoder.Codificar(new string('A', alfa), opc).Version);
        Assert.Equal(2, QrEncoder.Codificar(new string('A', alfa + 1), opc).Version);
        Assert.Equal(1, QrEncoder.Codificar(new string('a', bytes), opc).Version);
        Assert.Equal(2, QrEncoder.Codificar(new string('a', bytes + 1), opc).Version);
    }

    [Theory]
    [InlineData("L", 7089, 4296, 2953)]
    [InlineData("M", 5596, 3391, 2331)]
    [InlineData("Q", 3993, 2420, 1663)]
    [InlineData("H", 3057, 1852, 1273)]
    public void Capacidades_V40_Coinciden_Con_La_Spec(string nivel, int num, int alfa, int bytes)
    {
        var opc = new OpcionesQr { Nivel = Enum.Parse<NivelCorreccion>(nivel) };
        foreach (var (texto, cabe) in new[]
                 {
                     (new string('1', num), true), (new string('1', num + 1), false),
                     (new string('A', alfa), true), (new string('A', alfa + 1), false),
                     (new string('a', bytes), true), (new string('a', bytes + 1), false)
                 })
        {
            Assert.Equal(cabe, QrEncoder.Cabe(texto, opc));
            if (cabe)
            {
                var res = QrEncoder.Codificar(texto, opc);
                Assert.Equal(40, res.Version);
                Assert.Equal(texto, QrDecoder.Decodificar(res.Modulos).Texto);
            }
            else
            {
                Assert.Throws<QrError>(() => QrEncoder.Codificar(texto, opc));
            }
        }
    }

    // -----------------------------------------------------------------
    // Saltos de indicador de conteo 9→10 y 26→27
    // -----------------------------------------------------------------
    [Theory]
    [InlineData("numerico", "L", 552, 9, 10)]
    [InlineData("numerico", "L", 3283, 26, 27)]
    [InlineData("alfanumerico", "L", 335, 9, 10)]
    [InlineData("alfanumerico", "L", 1990, 26, 27)]
    [InlineData("byte", "L", 230, 9, 10)]
    [InlineData("byte", "L", 1367, 26, 27)]
    public void Saltos_De_Version_9_10_Y_26_27(string modo, string nivel, int maximoVersionBaja, int versionBaja, int versionAlta)
    {
        var opc = new OpcionesQr { Nivel = Enum.Parse<NivelCorreccion>(nivel) };
        string textoBaja = TextoDeLongitud(modo, maximoVersionBaja);
        string textoAlta = TextoDeLongitud(modo, maximoVersionBaja + 1);

        var resBaja = QrEncoder.Codificar(textoBaja, opc);
        Assert.Equal(versionBaja, resBaja.Version);
        var decBaja = QrDecoder.Decodificar(resBaja.Modulos);
        Assert.Equal(textoBaja, decBaja.Texto);
        Assert.Equal(versionBaja, decBaja.Version);
        Assert.Equal(modo, decBaja.Modo);

        var resAlta = QrEncoder.Codificar(textoAlta, opc);
        Assert.Equal(versionAlta, resAlta.Version);
        var decAlta = QrDecoder.Decodificar(resAlta.Modulos);
        Assert.Equal(textoAlta, decAlta.Texto);
        Assert.Equal(versionAlta, decAlta.Version);
        Assert.Equal(modo, decAlta.Modo);
    }

    // -----------------------------------------------------------------
    // Modos y selección de segmento
    // -----------------------------------------------------------------
    [Theory]
    [InlineData("0123456789", ModoQr.Numerico)]
    [InlineData("HELLO WORLD $%*+-./:", ModoQr.Alfanumerico)]
    [InlineData("Hola mundo", ModoQr.Byte)]
    [InlineData("CAFÉ", ModoQr.Byte)]
    [InlineData("a1", ModoQr.Byte)]
    public void Modo_Mas_Compacto_Por_Defecto(string texto, ModoQr modoEsperado)
    {
        var res = QrEncoder.Codificar(texto);
        Assert.Equal(modoEsperado, res.Modo);
        Assert.Equal(texto, QrDecoder.Decodificar(res.Modulos).Texto);
    }

    [Fact]
    public void ForzarByte_Fuerza_Segmento_Byte()
    {
        var res = QrEncoder.Codificar("12345", new OpcionesQr { ForzarByte = true });
        Assert.Equal(ModoQr.Byte, res.Modo);
        Assert.False(res.Eci);
        var dec = QrDecoder.Decodificar(res.Modulos);
        Assert.Equal("12345", dec.Texto);
        Assert.Equal("byte", dec.Modo);
    }

    // -----------------------------------------------------------------
    // ECI 26
    // -----------------------------------------------------------------
    [Fact]
    public void Eci_Auto_Solo_En_Byte_Con_Bytes_No_Ascii()
    {
        Assert.False(QrEncoder.Codificar("Hola mundo").Eci);
        Assert.False(QrEncoder.Codificar("12345").Eci);
        Assert.False(QrEncoder.Codificar("HELLO WORLD").Eci);

        foreach (string texto in new[] { "ñ", "canción", "árbol", "pingüino", "😀", "e\u0301", "日本語" })
        {
            var res = QrEncoder.Codificar(texto);
            Assert.Equal(ModoQr.Byte, res.Modo);
            Assert.True(res.Eci, "Debe emitir ECI 26 para: " + texto);
            var dec = QrDecoder.Decodificar(res.Modulos);
            Assert.Equal(texto, dec.Texto);
            Assert.True(dec.Eci);
        }
    }

    [Fact]
    public void Eci_Cierto_Y_Falso_Forzados()
    {
        var conEci = QrEncoder.Codificar("hola", new OpcionesQr { Eci = PoliticaEci.Siempre });
        Assert.True(conEci.Eci);
        Assert.True(QrDecoder.Decodificar(conEci.Modulos).Eci);
        Assert.Equal("hola", QrDecoder.Decodificar(conEci.Modulos).Texto);

        var sinEci = QrEncoder.Codificar("canción", new OpcionesQr { Eci = PoliticaEci.Nunca });
        Assert.False(sinEci.Eci);
        var dec = QrDecoder.Decodificar(sinEci.Modulos);
        Assert.False(dec.Eci);
        Assert.Equal("canción", dec.Texto);

        // En modo no byte el ECI nunca se emite, aunque se pida.
        var numerico = QrEncoder.Codificar("12345", new OpcionesQr { Eci = PoliticaEci.Siempre });
        Assert.False(numerico.Eci);
    }

    [Fact]
    public void Eci_Consume_12_Bits_Adicionales()
    {
        // v1-M: 128 bits de datos. Byte sin ECI: cabecera 4+8=12 → 14 bytes; con ECI: 4+8+12=24 → 13 bytes.
        var sinEci = new OpcionesQr { Nivel = NivelCorreccion.M, Eci = PoliticaEci.Nunca };
        var conEci = new OpcionesQr { Nivel = NivelCorreccion.M, Eci = PoliticaEci.Siempre };
        Assert.Equal(1, QrEncoder.Codificar(new string('a', 14), sinEci).Version);
        Assert.Equal(2, QrEncoder.Codificar(new string('a', 15), sinEci).Version);
        Assert.Equal(1, QrEncoder.Codificar(new string('a', 13), conEci).Version);
        Assert.Equal(2, QrEncoder.Codificar(new string('a', 14), conEci).Version);
    }

    [Fact]
    public void Surrogate_Suelto_Lanza_QrError()
    {
        foreach (string texto in new[] { "\uD83D", "a\uD83Db", "\uDE00", "ñ\uD83D" })
        {
            var ex = Assert.Throws<QrError>(() => QrEncoder.Codificar(texto));
            Assert.Contains("sustituto UTF-16 suelto", ex.Message);
        }
        // Un par sustituto válido sí se codifica.
        var ok = QrEncoder.Codificar("\uD83D\uDE00");
        Assert.Equal("😀", QrDecoder.Decodificar(ok.Modulos).Texto);
        Assert.Equal(4, ok.BytesUtf8);
        Assert.Equal(1, ok.Caracteres);
    }

    [Fact]
    public void Texto_Vacio_O_Nulo_Lanza_QrError()
    {
        Assert.Contains("no puede estar vacío", Assert.Throws<QrError>(() => QrEncoder.Codificar(string.Empty)).Message);
        Assert.Contains("obligatorio", Assert.Throws<QrError>(() => QrEncoder.Codificar(null!)).Message);
    }

    // -----------------------------------------------------------------
    // Versión mínima, elevación de nivel y máscaras
    // -----------------------------------------------------------------
    [Fact]
    public void VersionMinima_Se_Respeta_Y_Nivel_No_Se_Eleva_Por_Defecto()
    {
        var res = QrEncoder.Codificar("A", new OpcionesQr { Nivel = NivelCorreccion.L, VersionMinima = 12 });
        Assert.Equal(12, res.Version);
        Assert.Equal(NivelCorreccion.L, res.Nivel);
        var dec = QrDecoder.Decodificar(res.Modulos);
        Assert.Equal("A", dec.Texto);
        Assert.Equal(12, dec.Version);
        Assert.Equal("L", dec.Nivel);
    }

    [Fact]
    public void ElevarNivel_Solo_Cuando_Se_Pide()
    {
        var sinElevar = QrEncoder.Codificar("HELLO WORLD", new OpcionesQr { Nivel = NivelCorreccion.L });
        Assert.Equal(NivelCorreccion.L, sinElevar.Nivel);
        Assert.Equal(1, sinElevar.Version);

        var elevado = QrEncoder.Codificar("HELLO WORLD", new OpcionesQr { Nivel = NivelCorreccion.L, ElevarNivel = true });
        Assert.Equal(1, elevado.Version);
        Assert.Equal(NivelCorreccion.Q, elevado.Nivel); // L→M→Q; en H no cabe en v1

        var elevadoH = QrEncoder.Codificar("A", new OpcionesQr { Nivel = NivelCorreccion.L, ElevarNivel = true });
        Assert.Equal(NivelCorreccion.H, elevadoH.Nivel);
        Assert.Equal(1, elevadoH.Version);
    }

    [Fact]
    public void Mascara_Forzada_0_A_7_Se_Respeta_Y_Decodifica()
    {
        for (int m = 0; m < 8; m++)
        {
            var res = QrEncoder.Codificar("Máscara forzada " + m.ToString(CultureInfo.InvariantCulture), new OpcionesQr { Mascara = m });
            Assert.Equal(m, res.Mascara);
            var dec = QrDecoder.Decodificar(res.Modulos);
            Assert.Equal(m, dec.Mascara);
            Assert.Equal("Máscara forzada " + m.ToString(CultureInfo.InvariantCulture), dec.Texto);
        }
    }

    [Theory]
    [InlineData("HELLO WORLD", "L")]
    [InlineData("01234567", "M")]
    [InlineData("Prueba de selección automática de máscara", "Q")]
    [InlineData("https://example.com/ñandú?x=1", "H")]
    [InlineData("😀 emoji y eñe ñ", "M")]
    public void Mascara_Automatica_Es_La_De_Menor_Penalizacion_Con_Desempate_Menor_Indice(string texto, string nivel)
    {
        var opcBase = new OpcionesQr { Nivel = Enum.Parse<NivelCorreccion>(nivel) };
        var auto = QrEncoder.Codificar(texto, opcBase);

        int mejorMascara = -1;
        int mejorPuntuacion = int.MaxValue;
        for (int m = 0; m < 8; m++)
        {
            var forzado = QrEncoder.Codificar(texto, new OpcionesQr { Nivel = opcBase.Nivel, Mascara = m });
            int puntuacion = QrEncoder.CalcularPenalizacion(forzado.Modulos);
            if (puntuacion < mejorPuntuacion)
            {
                mejorPuntuacion = puntuacion;
                mejorMascara = m;
            }
        }
        Assert.Equal(mejorMascara, auto.Mascara);
    }

    // -----------------------------------------------------------------
    // Penalización: implementación optimizada vs. implementación ingenua independiente
    // -----------------------------------------------------------------
    [Fact]
    public void Penalizacion_Coincide_Con_Implementacion_Ingenua()
    {
        var azar = new Random(20260101);
        var matrices = new List<bool[][]>
        {
            QrEncoder.Codificar("HELLO WORLD", new OpcionesQr { Nivel = NivelCorreccion.L }).Modulos,
            QrEncoder.Codificar("https://example.com/ñandú", new OpcionesQr { Nivel = NivelCorreccion.Q }).Modulos,
            QrEncoder.Codificar("Prueba de penalización con patrón 1:1:3:1:1", new OpcionesQr { Nivel = NivelCorreccion.H }).Modulos
        };
        foreach (int tamano in new[] { 21, 25, 29, 45, 77 })
        {
            for (int caso = 0; caso < 6; caso++)
            {
                var m = new bool[tamano][];
                for (int y = 0; y < tamano; y++)
                {
                    m[y] = new bool[tamano];
                    for (int x = 0; x < tamano; x++)
                        m[y][x] = azar.Next(2) == 1;
                }
                matrices.Add(m);
            }
        }
        // Matriz con patrón localizador embebido y zonas claras de 4 módulos alrededor.
        {
            int n = 33;
            var m = new bool[n][];
            for (int y = 0; y < n; y++)
                m[y] = new bool[n];
            int[] patron = { 1, 0, 1, 1, 1, 0, 1 };
            for (int i = 0; i < patron.Length; i++)
                m[10][10 + i] = patron[i] == 1;
            matrices.Add(m);
        }

        foreach (bool[][] m in matrices)
        {
            Assert.Equal(PenalizacionIngenua(m), QrEncoder.CalcularPenalizacion(m));
        }
    }

    [Fact]
    public void Penalizacion_N4_Es_No_Negativa_Con_Matriz_Par_Al_50_Por_Ciento()
    {
        // Matriz hipotética de lado par con exactamente 50 % de módulos oscuros (ajedrezado):
        // las reglas N1, N2 y N3 valen 0, por lo que la penalización total es k * 10 y k debe ser >= 0.
        foreach (int lado in new[] { 2, 4, 6, 8, 10 })
        {
            var m = new bool[lado][];
            for (int y = 0; y < lado; y++)
            {
                m[y] = new bool[lado];
                for (int x = 0; x < lado; x++)
                    m[y][x] = (x + y) % 2 == 0;
            }
            int puntuacion = QrEncoder.CalcularPenalizacion(m);
            Assert.True(puntuacion >= 0, $"Penalización negativa ({puntuacion}) en matriz {lado}x{lado} al 50 % de oscuros.");
            Assert.Equal(0, puntuacion);
            Assert.Equal(PenalizacionIngenua(m), puntuacion);
        }
    }

    private static int PenalizacionIngenua(bool[][] m)
    {
        int n = m.Length;
        int total = 0;

        for (int y = 0; y < n; y++)
            total += PenalizarLinea(m[y]);
        var columna = new bool[n];
        for (int x = 0; x < n; x++)
        {
            for (int y = 0; y < n; y++)
                columna[y] = m[y][x];
            total += PenalizarLinea(columna);
        }

        for (int y = 0; y < n - 1; y++)
        {
            for (int x = 0; x < n - 1; x++)
            {
                bool c = m[y][x];
                if (c == m[y][x + 1] && c == m[y + 1][x] && c == m[y + 1][x + 1])
                    total += 3;
            }
        }

        int oscuros = 0;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (m[y][x]) oscuros++;
        int totalModulos = n * n;
        int k = (int)Math.Floor(Math.Abs(oscuros * 100.0 / totalModulos - 50.0) / 5.0);
        total += k * 10;
        return total;
    }

    private static int PenalizarLinea(bool[] linea)
    {
        int n = linea.Length;
        int resultado = 0;

        // Rachas reales (regla 1).
        var rachas = new List<(bool color, int longitud)>();
        int i = 0;
        while (i < n)
        {
            int j = i;
            while (j < n && linea[j] == linea[i])
                j++;
            rachas.Add((linea[i], j - i));
            i = j;
        }
        foreach (var (_, longitud) in rachas)
        {
            if (longitud >= 5)
                resultado += 3 + (longitud - 5);
        }

        // Añadir zona de silencio virtual (clara) a ambos lados y fusionar con rachas claras contiguas.
        var extendidas = new List<(bool color, int longitud)> { (false, n) };
        extendidas.AddRange(rachas);
        extendidas.Add((false, n));
        var fusionadas = new List<(bool color, int longitud)>();
        foreach (var racha in extendidas)
        {
            if (fusionadas.Count > 0 && fusionadas[^1].color == racha.color)
                fusionadas[^1] = (racha.color, fusionadas[^1].longitud + racha.longitud);
            else
                fusionadas.Add(racha);
        }

        // Regla 3: núcleo oscuro/claro/oscuro/claro/oscuro con proporción 1:1:3:1:1 y >= 4n claros a un lado.
        for (int k = 1; k + 5 < fusionadas.Count; k += 2)
        {
            int ancho = fusionadas[k].longitud;
            bool nucleo = fusionadas[k + 1].longitud == ancho &&
                          fusionadas[k + 2].longitud == ancho * 3 &&
                          fusionadas[k + 3].longitud == ancho &&
                          fusionadas[k + 4].longitud == ancho;
            if (!nucleo)
                continue;
            if (fusionadas[k - 1].longitud >= ancho * 4)
                resultado += 40;
            if (fusionadas[k + 5].longitud >= ancho * 4)
                resultado += 40;
        }
        return resultado;
    }

    // -----------------------------------------------------------------
    // Vectores de referencia (qrcodegen de Project Nayuki) y ejemplo de matriz completa
    // -----------------------------------------------------------------
    [Fact]
    public void Vectores_De_Referencia_Coinciden_Y_Decodifican()
    {
        string ruta = Path.Combine(AppContext.BaseDirectory, "vectors", "vectores_qr.tsv");
        string[] lineas = File.ReadAllLines(ruta, Encoding.UTF8);
        int comprobados = 0;
        foreach (string linea in lineas)
        {
            if (linea.Length == 0 || linea.StartsWith('#'))
                continue;
            string[] c = linea.Split('\t');
            Assert.Equal(13, c.Length);
            string id = c[0];
            string nivel = c[1];
            int? versionMinima = c[2] == "-" ? null : int.Parse(c[2], CultureInfo.InvariantCulture);
            int? mascara = c[3] == "-" ? null : int.Parse(c[3], CultureInfo.InvariantCulture);
            var eci = c[4] switch { "auto" => PoliticaEci.Auto, "1" => PoliticaEci.Siempre, _ => PoliticaEci.Nunca };
            bool forzarByte = c[5] == "1";
            string texto = Encoding.UTF8.GetString(Convert.FromBase64String(c[6]));
            int versionEsperada = int.Parse(c[7], CultureInfo.InvariantCulture);
            string modoEsperado = c[8];
            int mascaraEsperada = int.Parse(c[9], CultureInfo.InvariantCulture);
            bool eciEsperado = c[10] == "1";
            int bytesEsperados = int.Parse(c[11], CultureInfo.InvariantCulture);
            string hashEsperado = c[12];

            var res = QrEncoder.Codificar(texto, new OpcionesQr
            {
                Nivel = Enum.Parse<NivelCorreccion>(nivel),
                VersionMinima = versionMinima,
                Mascara = mascara,
                Eci = eci,
                ForzarByte = forzarByte
            });

            Assert.Equal(versionEsperada, res.Version);
            Assert.Equal(modoEsperado, res.NombreModo);
            Assert.Equal(mascaraEsperada, res.Mascara);
            Assert.Equal(eciEsperado, res.Eci);
            Assert.Equal(bytesEsperados, res.BytesUtf8);
            string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(MatrizComoTexto(res.Modulos))));
            Assert.Equal(hashEsperado, hash);

            var dec = QrDecoder.Decodificar(res.Modulos);
            Assert.Equal(texto, dec.Texto);
            Assert.Equal(versionEsperada, dec.Version);
            Assert.Equal(nivel, dec.Nivel);
            Assert.Equal(mascaraEsperada, dec.Mascara);
            Assert.Equal(eciEsperado, dec.Eci);
            Assert.Equal(modoEsperado, dec.Modo);
            comprobados++;
        }
        Assert.True(comprobados >= 30, "Se esperaban al menos 30 vectores de referencia; se leyeron " + comprobados);
    }

    [Fact]
    public void Ejemplo_V1_Hello_World_Coincide_Linea_A_Linea()
    {
        string ruta = Path.Combine(AppContext.BaseDirectory, "vectors", "ejemplo_v1_hello_world.txt");
        string[] lineas = File.ReadAllLines(ruta, Encoding.UTF8);
        var filasEsperadas = lineas.Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray();
        Assert.Equal(21, filasEsperadas.Length);

        var res = QrEncoder.Codificar("HELLO WORLD", new OpcionesQr { Nivel = NivelCorreccion.L });
        Assert.Equal(1, res.Version);
        Assert.Equal(7, res.Mascara);
        Assert.Equal(filasEsperadas, res.Modulos.Select(f => new string(f.Select(b => b ? '1' : '0').ToArray())).ToArray());
    }

    // -----------------------------------------------------------------
    // Decodificador estricto: rechaza corrupción (BCH, RS, relleno)
    // -----------------------------------------------------------------
    [Fact]
    public void Decodificador_Rechaza_Datos_Corruptos()
    {
        var res = QrEncoder.Codificar("Prueba de integridad del decodificador", new OpcionesQr { Nivel = NivelCorreccion.M });
        var dec = QrDecoder.Decodificar(res.Modulos);
        Assert.Equal("Prueba de integridad del decodificador", dec.Texto);

        // Voltear un módulo de la zona de datos (esquina inferior derecha) → síndrome RS ≠ 0.
        var copia = res.Modulos.Select(f => f.ToArray()).ToArray();
        int ultimo = res.ModulosPorLado - 2;
        copia[ultimo][ultimo] = !copia[ultimo][ultimo];
        var ex = Assert.Throws<InvalidDataException>(() => QrDecoder.Decodificar(copia));
        Assert.True(ex.Message.Contains("Síndrome Reed-Solomon") || ex.Message.Contains("formato") || ex.Message.Contains("relleno") || ex.Message.Contains("terminador"),
            "Mensaje inesperado: " + ex.Message);

        // Corromper un bit de formato en la primera copia.
        var copiaFormato = res.Modulos.Select(f => f.ToArray()).ToArray();
        copiaFormato[0][8] = !copiaFormato[0][8];
        Assert.Throws<InvalidDataException>(() => QrDecoder.Decodificar(copiaFormato));

        // Módulo oscuro fijo ausente.
        var copiaOscuro = res.Modulos.Select(f => f.ToArray()).ToArray();
        copiaOscuro[res.ModulosPorLado - 8][8] = false;
        Assert.Contains("módulo oscuro", Assert.Throws<InvalidDataException>(() => QrDecoder.Decodificar(copiaOscuro)).Message);
    }

    [Fact]
    public void Decodificador_Valida_Informacion_De_Version_En_V7_Y_Mayores()
    {
        var res = QrEncoder.Codificar("Versión siete", new OpcionesQr { VersionMinima = 7 });
        Assert.Equal(7, res.Version);
        var dec = QrDecoder.Decodificar(res.Modulos);
        Assert.Equal("Versión siete", dec.Texto);

        // Corromper un bit de la información de versión (copia superior derecha).
        var copia = res.Modulos.Select(f => f.ToArray()).ToArray();
        copia[0][res.ModulosPorLado - 11] = !copia[0][res.ModulosPorLado - 11];
        var ex = Assert.Throws<InvalidDataException>(() => QrDecoder.Decodificar(copia));
        Assert.Contains("versión", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // -----------------------------------------------------------------
    // Determinismo e invariancia cultural
    // -----------------------------------------------------------------
    [Fact]
    public void Codificacion_Es_Determinista_E_Invariante_A_La_Cultura()
    {
        var original = CultureInfo.CurrentCulture;
        var originalUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            var a = QrEncoder.Codificar("Determinismo 12345 ñ", new OpcionesQr { Nivel = NivelCorreccion.Q });
            var b = QrEncoder.Codificar("Determinismo 12345 ñ", new OpcionesQr { Nivel = NivelCorreccion.Q });
            Assert.Equal(MatrizComoTexto(a.Modulos), MatrizComoTexto(b.Modulos));
            Assert.Equal(a.Mascara, b.Mascara);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }
}
