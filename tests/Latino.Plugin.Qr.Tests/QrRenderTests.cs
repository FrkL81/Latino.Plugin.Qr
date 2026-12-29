using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Latino.Core.Runtime;
using Latino.Plugin.Qr.Core;
using Xunit;

namespace Latino.Plugin.Qr.Tests;

public sealed class QrRenderTests
{
    private static ResultadoQr QrSimple() => QrEncoder.Codificar("Hola QR ñ", new OpcionesQr { Nivel = NivelCorreccion.M });

    // =====================================================================
    // SVG
    // =====================================================================
    [Fact]
    public void Svg_Es_Canonico_Xml_Valido_Y_Con_Path_Unico()
    {
        var qr = QrSimple();
        int n = qr.ModulosPorLado;
        const int margen = 4;
        int t = n + 2 * margen;
        string svg = QrSvgRenderer.Renderizar(qr, 256, margen, QrColor.Negro, QrColor.Blanco, false, null);

        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"256\" height=\"256\" viewBox=\"0 0 " + t.ToString(CultureInfo.InvariantCulture) + " " + t.ToString(CultureInfo.InvariantCulture) + "\" shape-rendering=\"crispEdges\">\n", svg);
        Assert.EndsWith("</svg>\n", svg);
        Assert.DoesNotContain("\r", svg);
        Assert.Contains("xmlns=\"http://www.w3.org/2000/svg\"", svg);
        Assert.Contains("shape-rendering=\"crispEdges\"", svg);

        // XML estricto con XDocument.Parse y namespace SVG.
        var doc = XDocument.Parse(svg);
        XNamespace ns = "http://www.w3.org/2000/svg";
        Assert.Equal(ns + "svg", doc.Root!.Name);
        Assert.Equal("0 0 " + t.ToString(CultureInfo.InvariantCulture) + " " + t.ToString(CultureInfo.InvariantCulture), (string?)doc.Root.Attribute("viewBox"));
        Assert.Equal("256", (string?)doc.Root.Attribute("width"));
        Assert.Equal("256", (string?)doc.Root.Attribute("height"));
        Assert.Equal("crispEdges", (string?)doc.Root.Attribute("shape-rendering"));
        Assert.Single(doc.Root.Elements(ns + "path"));
        Assert.Single(doc.Root.Elements(ns + "rect"));

        // El rect de fondo es blanco y cubre todo el viewBox.
        var rect = doc.Root.Element(ns + "rect")!;
        Assert.Equal("#FFFFFF", (string?)rect.Attribute("fill"));
        Assert.Equal(t.ToString(CultureInfo.InvariantCulture), (string?)rect.Attribute("width"));
        Assert.Equal(t.ToString(CultureInfo.InvariantCulture), (string?)rect.Attribute("height"));

        // El path cubre exactamente los módulos oscuros, una sola vez cada uno.
        var path = doc.Root.Element(ns + "path")!;
        Assert.Equal("#000000", (string?)path.Attribute("fill"));
        Assert.Null(path.Attribute("fill-opacity"));
        string d = (string?)path.Attribute("d") ?? string.Empty;
        var cubiertos = new bool[n][];
        for (int y = 0; y < n; y++)
            cubiertos[y] = new bool[n];
        int segmentos = 0;
        var coincidencias = Regex.Matches(d, @"M(\d+),(\d+)h(\d+)v1h-(\d+)z");
        Assert.Equal(d, string.Concat(coincidencias.Select(m => m.Value)));
        foreach (Match m in coincidencias)
        {
            int x = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - margen;
            int y = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) - margen;
            int ancho = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            Assert.Equal(ancho, int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture));
            Assert.InRange(x, 0, n - 1);
            Assert.InRange(y, 0, n - 1);
            for (int i = 0; i < ancho; i++)
            {
                Assert.True(qr.Modulos[y][x + i], "El path dibuja un módulo claro.");
                Assert.False(cubiertos[y][x + i], "El path dibuja un módulo dos veces.");
                cubiertos[y][x + i] = true;
            }
            segmentos++;
        }
        Assert.True(segmentos > 0);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
                Assert.Equal(qr.Modulos[y][x], cubiertos[y][x]);
        }
    }

    [Fact]
    public void Svg_Colores_Rgba_Opacidad_Y_Fondo_Transparente()
    {
        var qr = QrSimple();
        string svg = QrSvgRenderer.Renderizar(qr, 512, 4, new QrColor(0x11, 0x22, 0x33, 0x80), new QrColor(0xFF, 0xEE, 0xDD, 0xCC), false, null);
        var doc = XDocument.Parse(svg);
        XNamespace ns = "http://www.w3.org/2000/svg";
        var path = doc.Root!.Element(ns + "path")!;
        Assert.Equal("#112233", (string?)path.Attribute("fill"));
        Assert.Equal("0.502", (string?)path.Attribute("fill-opacity"));
        var rect = doc.Root.Element(ns + "rect")!;
        Assert.Equal("#FFEEDD", (string?)rect.Attribute("fill"));
        Assert.Equal("0.8", (string?)rect.Attribute("fill-opacity"));
        Assert.Contains("width=\"512\" height=\"512\"", svg);
        Assert.Contains("viewBox=\"0 0 ", svg);

        // Fondo transparente: no se emite rect y se ignora colorClaro.
        string transparente = QrSvgRenderer.Renderizar(qr, 256, 4, QrColor.Negro, new QrColor(0, 0, 0, 0), true, null);
        var docT = XDocument.Parse(transparente);
        Assert.Empty(docT.Root!.Elements(ns + "rect"));
        Assert.Single(docT.Root.Elements(ns + "path"));
        Assert.DoesNotContain("fill-opacity", transparente);

        // #RGB se expande a #RRGGBB.
        var rojo = QrValidation.ParsearColor("generar", "colorOscuro", "#f0a");
        Assert.Equal("#FF00AA", rojo.HexRgb);
        Assert.True(rojo.EsOpaco);
        var conAlfa = QrValidation.ParsearColor("generar", "colorOscuro", "#11223380");
        Assert.Equal("#11223380", conAlfa.HexRgba);
        Assert.Equal("0.502", conAlfa.OpacidadTexto);
    }

    [Fact]
    public void Svg_Titulo_Escapado_Sin_Inyeccion_Xml_Y_Rechaza_Control()
    {
        var qr = QrSimple();
        string titulo = "A <b> & \"c\" 'd' </title><script>x</script>";
        string svg = QrSvgRenderer.Renderizar(qr, 256, 4, QrColor.Negro, QrColor.Blanco, false, titulo);
        Assert.DoesNotContain("<script>", svg);
        Assert.Contains("&lt;b&gt; &amp; &quot;c&quot; &apos;d&apos; &lt;/title&gt;&lt;script&gt;x&lt;/script&gt;", svg);
        var doc = XDocument.Parse(svg);
        XNamespace ns = "http://www.w3.org/2000/svg";
        Assert.Equal(titulo, doc.Root!.Element(ns + "title")!.Value);
        Assert.Single(doc.Root.Elements(ns + "title"));
        Assert.Single(doc.Root.Elements(ns + "path"));

        // Sin título no hay elemento <title>.
        string sinTitulo = QrSvgRenderer.Renderizar(qr, 256, 4, QrColor.Negro, QrColor.Blanco, false, null);
        Assert.DoesNotContain("<title>", sinTitulo);

        // Caracteres de control inválidos XML 1.0.
        foreach (string invalido in new[] { "hola\u0001", "a\u0000b", "x\u000B", "\uD83D", "\uFFFF" })
            Assert.Throws<RuntimeError>(() => QrValidation.ValidarTituloXml("generar", invalido));
        // Válidos: tabulador, salto de línea, emoji (par sustituto).
        QrValidation.ValidarTituloXml("generar", "ok\tcon\nsalto 😀 ñ");
    }

    [Fact]
    public void Svg_Contraste_Y_Colores_Identicos_Se_Rechazan()
    {
        // Idénticos.
        var ex1 = Assert.Throws<RuntimeError>(() => QrValidation.ValidarContraste("generar", QrColor.Negro, QrColor.Negro, false));
        Assert.Contains("idénticos", ex1.Message);

        // Contraste insuficiente: #000 sobre #555 (ratio ~2.8 < 3).
        var ex2 = Assert.Throws<RuntimeError>(() => QrValidation.ValidarContraste("generar", QrColor.Negro, new QrColor(0x55, 0x55, 0x55), false));
        Assert.Contains("contraste insuficiente", ex2.Message);

        // Fondo transparente: oscuro blanco sobre blanco efectivo → insuficiente.
        Assert.Throws<RuntimeError>(() => QrValidation.ValidarContraste("generar", QrColor.Blanco, QrColor.Blanco, true));

        // Válidos.
        QrValidation.ValidarContraste("generar", QrColor.Negro, QrColor.Blanco, false);
        QrValidation.ValidarContraste("generar", new QrColor(0, 0, 0x80), QrColor.Blanco, false);
        QrValidation.ValidarContraste("generar", new QrColor(0x20, 0x20, 0x20), new QrColor(0xEE, 0xEE, 0xEE), false);
        QrValidation.ValidarContraste("generar", QrColor.Negro, new QrColor(0, 0, 0, 0), true);
    }

    [Fact]
    public void Svg_Es_Determinista_Y_Margen_Cero_Valido()
    {
        var qr = QrSimple();
        string a = QrSvgRenderer.Renderizar(qr, 256, 4, QrColor.Negro, QrColor.Blanco, false, "t");
        string b = QrSvgRenderer.Renderizar(qr, 256, 4, QrColor.Negro, QrColor.Blanco, false, "t");
        Assert.Equal(a, b);
        int n = qr.ModulosPorLado;
        string sinMargen = QrSvgRenderer.Renderizar(qr, 128, 0, QrColor.Negro, QrColor.Blanco, true, null);
        Assert.Contains("viewBox=\"0 0 " + n.ToString(CultureInfo.InvariantCulture) + " " + n.ToString(CultureInfo.InvariantCulture) + "\"", sinMargen);
        Assert.Contains("M0,0", sinMargen);
    }

    // =====================================================================
    // PNG
    // =====================================================================
    [Fact]
    public void Png_Firma_Chunks_Crc32_E_Ihdr_Correctos()
    {
        var qr = QrSimple();
        const int escala = 6;
        const int margen = 4;
        byte[] png = QrPngRenderer.Renderizar(qr, escala, margen, QrColor.Negro, QrColor.Blanco, false);

        Assert.True(png.Length > 60);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());

        var chunks = LeerChunks(png);
        Assert.Equal(new[] { "IHDR", "IDAT", "IEND" }, chunks.Select(c => c.Tipo).ToArray());

        int t = qr.ModulosPorLado + 2 * margen;
        var ihdr = chunks[0].Datos;
        Assert.Equal(13, ihdr.Length);
        Assert.Equal(EnteroBe(ihdr, 0), t * escala);
        Assert.Equal(EnteroBe(ihdr, 4), t * escala);
        Assert.Equal(8, ihdr[8]);
        Assert.Equal(2, ihdr[9]); // RGB opaco
        Assert.Equal(0, ihdr[10]);
        Assert.Equal(0, ihdr[11]);
        Assert.Equal(0, ihdr[12]);
        Assert.Empty(chunks[2].Datos);
    }

    [Fact]
    public void Png_Descomprimido_Reproduce_Exactamente_La_Matriz()
    {
        var qr = QrSimple();
        foreach (var (escala, margen, oscuro, claro, transparente, tipoColorEsperado) in new[]
                 {
                     (5, 4, QrColor.Negro, QrColor.Blanco, false, (byte)2),
                     (1, 0, new QrColor(10, 20, 30), new QrColor(240, 230, 220), false, (byte)2),
                     (3, 2, QrColor.Negro, QrColor.Blanco, true, (byte)6),
                     (2, 1, new QrColor(0, 0, 0, 128), new QrColor(255, 255, 255, 200), false, (byte)6)
                 })
        {
            byte[] png = QrPngRenderer.Renderizar(qr, escala, margen, oscuro, claro, transparente);
            var chunks = LeerChunks(png);
            Assert.Equal(tipoColorEsperado, chunks[0].Datos[9]);

            int n = qr.ModulosPorLado;
            int t = n + 2 * margen;
            int lado = t * escala;
            int canales = tipoColorEsperado == 6 ? 4 : 3;
            byte[] crudo = DescomprimirZlib(Concatenar(chunks.Where(c => c.Tipo == "IDAT").Select(c => c.Datos).ToArray()));
            Assert.Equal(lado * (1 + lado * canales), crudo.Length);

            byte[] Px(byte[] fila, int x) => fila.Skip(1 + x * canales).Take(canales).ToArray();
            byte[] oscuroPx = tipoColorEsperado == 6
                ? new[] { oscuro.R, oscuro.G, oscuro.B, oscuro.A }
                : new[] { oscuro.R, oscuro.G, oscuro.B };
            byte[] claroPx = transparente
                ? new byte[] { 0, 0, 0, 0 }
                : (tipoColorEsperado == 6
                    ? new[] { claro.R, claro.G, claro.B, claro.A }
                    : new[] { claro.R, claro.G, claro.B });

            for (int py = 0; py < lado; py++)
            {
                byte[] fila = crudo.Skip(py * (1 + lado * canales)).Take(1 + lado * canales).ToArray();
                Assert.Equal(0, fila[0]);
                for (int px = 0; px < lado; px++)
                {
                    int moduloCol = px / escala - margen;
                    int moduloFila = py / escala - margen;
                    bool esOscuro = moduloFila >= 0 && moduloFila < n && moduloCol >= 0 && moduloCol < n && qr.Modulos[moduloFila][moduloCol];
                    Assert.Equal(esOscuro ? oscuroPx : claroPx, Px(fila, px));
                }
            }

            // Reconstruir la matriz leyendo píxeles del centro de cada módulo.
            var reconstruida = new bool[n][];
            for (int y = 0; y < n; y++)
            {
                reconstruida[y] = new bool[n];
                for (int x = 0; x < n; x++)
                {
                    int py = (y + margen) * escala + escala / 2;
                    int px = (x + margen) * escala + escala / 2;
                    byte[] fila = crudo.Skip(py * (1 + lado * canales)).Take(1 + lado * canales).ToArray();
                    reconstruida[y][x] = Px(fila, px).SequenceEqual(oscuroPx);
                }
            }
            Assert.Equal(qr.Modulos, reconstruida);
            Assert.Equal("Hola QR ñ", QrDecoder.Decodificar(reconstruida).Texto);
        }
    }

    [Fact]
    public void Png_Crc32_Manual_Coincide_Con_Implementacion_Bit_A_Bit()
    {
        var azar = new Random(42);
        for (int caso = 0; caso < 20; caso++)
        {
            byte[] tipo = Encoding.ASCII.GetBytes("IDAT");
            byte[] datos = new byte[azar.Next(0, 200)];
            azar.NextBytes(datos);
            Assert.Equal(Crc32BitABit(tipo.Concat(datos).ToArray()), QrPngRenderer.Crc32(tipo, datos));
        }
        var qr = QrSimple();
        byte[] png = QrPngRenderer.Renderizar(qr, 4, 4, QrColor.Negro, QrColor.Blanco, false);
        // LeerChunks ya verifica cada CRC con Crc32BitABit.
        Assert.Equal(3, LeerChunks(png).Count);
    }

    // =====================================================================
    // Consola
    // =====================================================================
    [Fact]
    public void Consola_Sigue_La_Tabla_Exacta_Normal_Invertido_Y_Fila_Impar()
    {
        var qr = QrEncoder.Codificar("A", new OpcionesQr { Nivel = NivelCorreccion.L, Mascara = 0 });
        int n = qr.ModulosPorLado;
        Assert.Equal(21, n);

        foreach (int margen in new[] { 0, 2 })
        {
            foreach (bool invertido in new[] { false, true })
            {
                string salida = QrConsoleRenderer.Renderizar(qr, margen, invertido, false);
                int t = n + 2 * margen;
                Assert.Equal(1, t % 2); // N + 2·margen siempre impar
                string[] lineas = salida.Split('\n');
                Assert.Equal((t + 1) / 2, lineas.Length);
                Assert.DoesNotContain("\r", salida);
                Assert.All(lineas, l => Assert.Equal(t, l.Length));

                for (int y = 0; y < t; y += 2)
                {
                    string linea = lineas[y / 2];
                    for (int x = 0; x < t; x++)
                    {
                        bool Oscuro(int fila)
                        {
                            int fy = fila - margen;
                            int fx = x - margen;
                            return fy >= 0 && fy < n && fx >= 0 && fx < n && qr.Modulos[fy][fx];
                        }
                        bool sup = Oscuro(y);
                        bool inf = y + 1 < t && Oscuro(y + 1);
                        char esperado = (invertido, sup, inf) switch
                        {
                            (false, true, true) => '█',
                            (false, true, false) => '▀',
                            (false, false, true) => '▄',
                            (false, false, false) => ' ',
                            (true, true, true) => ' ',
                            (true, true, false) => '▄',
                            (true, false, true) => '▀',
                            (true, false, false) => '█'
                        };
                        Assert.Equal(esperado, linea[x]);
                    }
                }
            }
        }
    }

    [Fact]
    public void Consola_Ansi_Envuelve_La_Salida_Y_Coincide_Sin_Codigos()
    {
        var qr = QrEncoder.Codificar("ANSI ñ", new OpcionesQr { Nivel = NivelCorreccion.M });
        string normal = QrConsoleRenderer.Renderizar(qr, 2, false, false);
        string ansi = QrConsoleRenderer.Renderizar(qr, 2, false, true);
        Assert.StartsWith("\u001b[30;47m", ansi);
        Assert.EndsWith("\u001b[0m", ansi);
        Assert.Equal(normal, ansi.Substring("\u001b[30;47m".Length, ansi.Length - "\u001b[30;47m".Length - "\u001b[0m".Length));
        Assert.Single(Regex.Matches(ansi, "\u001b\\[30;47m"));
        Assert.Single(Regex.Matches(ansi, "\u001b\\[0m"));

        string invertido = QrConsoleRenderer.Renderizar(qr, 2, true, false);
        Assert.NotEqual(normal, invertido);
        Assert.Equal(normal.Length, invertido.Length);
        Assert.Equal(normal.Count(c => c == '█'), invertido.Count(c => c == ' '));
    }

    // =====================================================================
    // Escritura atómica
    // =====================================================================
    [Fact]
    public void EscrituraAtomica_Escribe_Sin_Bom_Sin_Temporales_Y_Sobrescribe()
    {
        string dir = Path.Combine(Path.GetTempPath(), "latino_qr_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string ruta = Path.Combine(dir, "qr.svg");
            string contenido = "<svg>hola ñ</svg>\n";
            EscrituraAtomica.EscribirTextoUtf8(ruta, contenido);
            byte[] bytes = File.ReadAllBytes(ruta);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            Assert.Equal(contenido, Encoding.UTF8.GetString(bytes));
            Assert.Equal(new[] { "qr.svg" }, Directory.GetFiles(dir).Select(Path.GetFileName).ToArray());

            // Sobrescritura atómica y sin temporales residuales.
            EscrituraAtomica.EscribirTextoUtf8(ruta, "nuevo contenido");
            Assert.Equal("nuevo contenido", File.ReadAllText(ruta, Encoding.UTF8));
            Assert.Equal(new[] { "qr.svg" }, Directory.GetFiles(dir).Select(Path.GetFileName).ToArray());

            // Binario.
            string bin = Path.Combine(dir, "dato.bin");
            EscrituraAtomica.EscribirBytes(bin, new byte[] { 0, 1, 2, 255 });
            Assert.Equal(new byte[] { 0, 1, 2, 255 }, File.ReadAllBytes(bin));

            // Directorio inexistente: error en español.
            string inexistente = Path.Combine(dir, "no_existe", "x.svg");
            var ex = Assert.Throws<QrError>(() => EscrituraAtomica.EscribirTextoUtf8(inexistente, "x"));
            Assert.Contains("directorio de destino no existe", ex.Message);

            // Ruta vacía.
            Assert.Contains("vacía", Assert.Throws<QrError>(() => EscrituraAtomica.EscribirTextoUtf8("  ", "x")).Message);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // =====================================================================
    // Utilidades de prueba (independientes del renderizador)
    // =====================================================================
    private static List<(string Tipo, byte[] Datos)> LeerChunks(byte[] png)
    {
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
        var chunks = new List<(string, byte[])>();
        int pos = 8;
        while (pos < png.Length)
        {
            int longitud = EnteroBe(png, pos);
            string tipo = Encoding.ASCII.GetString(png, pos + 4, 4);
            byte[] datos = png.Skip(pos + 8).Take(longitud).ToArray();
            uint crcLeido = unchecked((uint)EnteroBe(png, pos + 8 + longitud));
            byte[] paraCrc = png.Skip(pos + 4).Take(4 + longitud).ToArray();
            Assert.Equal(Crc32BitABit(paraCrc), crcLeido);
            chunks.Add((tipo, datos));
            pos += 12 + longitud;
        }
        Assert.Equal(png.Length, pos);
        return chunks;
    }

    private static uint Crc32BitABit(byte[] datos)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in datos)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    private static int EnteroBe(byte[] datos, int offset) =>
        (datos[offset] << 24) | (datos[offset + 1] << 16) | (datos[offset + 2] << 8) | datos[offset + 3];

    private static byte[] Concatenar(byte[][] partes)
    {
        var resultado = new byte[partes.Sum(p => p.Length)];
        int pos = 0;
        foreach (byte[] p in partes)
        {
            Buffer.BlockCopy(p, 0, resultado, pos, p.Length);
            pos += p.Length;
        }
        return resultado;
    }

    private static byte[] DescomprimirZlib(byte[] datos)
    {
        using var entrada = new MemoryStream(datos);
        using var zlib = new ZLibStream(entrada, CompressionMode.Decompress);
        using var salida = new MemoryStream();
        zlib.CopyTo(salida);
        return salida.ToArray();
    }
}
