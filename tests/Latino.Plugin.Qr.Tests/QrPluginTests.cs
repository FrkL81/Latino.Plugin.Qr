using System.Reflection;
using System.Text;
using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Qr.Core;
using Xunit;

namespace Latino.Plugin.Qr.Tests;

public sealed class QrPluginTests
{
    private static LatinoString S(string v) => new(v);
    private static LatinoNumber N(double v) => new(v);
    private static LatinoBoolean B(bool v) => new(v);
    private static LatinoObject Nulo => LatinoNull.Instance;

    private static LatinoDictionary D(params (string clave, LatinoObject valor)[] pares)
    {
        var d = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance);
        foreach (var (clave, valor) in pares)
            d[new LatinoString(clave)] = valor;
        return new LatinoDictionary(d, false);
    }

    private static LatinoList L(params LatinoObject[] elementos) => new(new List<LatinoObject>(elementos));

    private static LatinoObject Invocar(Func<Interpreter, List<LatinoObject>, LatinoObject> fn, params LatinoObject[] args) =>
        fn(null!, new List<LatinoObject>(args));

    private static LatinoObject Valor(LatinoDictionary dict, string clave)
    {
        foreach (var par in dict.Pairs)
        {
            if (par.Key is LatinoString s && s.Value == clave)
                return par.Value;
        }
        throw new Xunit.Sdk.XunitException("No existe la clave '" + clave + "' en el diccionario.");
    }

    private static RuntimeError Error(Func<Interpreter, List<LatinoObject>, LatinoObject> fn, string contiene, params LatinoObject[] args)
    {
        var ex = Assert.Throws<RuntimeError>(() => Invocar(fn, args));
        Assert.Contains(contiene, ex.Message);
        return ex;
    }

    // =====================================================================
    // Superficie pública: 10 funciones con [LatinoExtension]
    // =====================================================================
    [Fact]
    public void Expone_Exactamente_Las_10_Funciones_Con_LatinoExtension()
    {
        var esperadas = new Dictionary<string, string>
        {
            ["qr.matriz"] = "lista",
            ["qr.generar"] = "cadena",
            ["qr.guardarSvg"] = "logico",
            ["qr.guardarPng"] = "logico",
            ["qr.dataUri"] = "cadena",
            ["qr.consola"] = "cadena",
            ["qr.info"] = "diccionario",
            ["qr.cabe"] = "logico",
            ["qr.wifi"] = "cadena",
            ["qr.creditos"] = "cadena"
        };
        var metodos = typeof(QrPlugin).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Select(m => (Metodo: m, Atributo: m.GetCustomAttribute<LatinoExtensionAttribute>()))
            .Where(x => x.Atributo is not null)
            .ToList();

        Assert.Equal(10, metodos.Count);
        Assert.Equal(esperadas.Keys.OrderBy(k => k), metodos.Select(x => x.Atributo!.FunctionName).OrderBy(k => k));
        foreach (var (metodo, atributo) in metodos)
        {
            Assert.Equal(esperadas[atributo!.FunctionName], atributo.Returns);
            Assert.NotNull(atributo.Args);
            if (atributo.FunctionName != "qr.creditos")
                Assert.False(string.IsNullOrWhiteSpace(atributo.Args), "Args vacío en " + atributo.FunctionName);
            Assert.False(string.IsNullOrWhiteSpace(atributo.Help), "Help vacío en " + atributo.FunctionName);
            var parametros = metodo.GetParameters();
            Assert.Equal(2, parametros.Length);
            Assert.Equal(typeof(Interpreter), parametros[0].ParameterType);
            Assert.Equal(typeof(List<LatinoObject>), parametros[1].ParameterType);
        }
    }

    // =====================================================================
    // qr.matriz
    // =====================================================================
    [Fact]
    public void Matriz_Devuelve_Lista_De_Filas_0_1_Coherente_Con_El_Codificador()
    {
        var res = Invocar(QrPlugin.Matriz, S("Hola QR"));
        var lista = Assert.IsType<LatinoList>(res);
        Assert.Equal("lista", lista.TypeName);
        var esperado = QrEncoder.Codificar("Hola QR");
        Assert.Equal(esperado.ModulosPorLado, lista.Elements.Count);
        for (int y = 0; y < lista.Elements.Count; y++)
        {
            var fila = Assert.IsType<LatinoList>(lista.Elements[y]);
            Assert.Equal(esperado.ModulosPorLado, fila.Elements.Count);
            for (int x = 0; x < fila.Elements.Count; x++)
            {
                var num = Assert.IsType<LatinoNumber>(fila.Elements[x]);
                Assert.Equal(esperado.Modulos[y][x] ? 1.0 : 0.0, num.Value);
            }
        }
        // Origen arriba-izquierda: el localizador superior izquierdo empieza en (0,0).
        var primera = Assert.IsType<LatinoList>(lista.Elements[0]);
        Assert.Equal(1.0, Assert.IsType<LatinoNumber>(primera.Elements[0]).Value);
        Assert.Equal(1.0, Assert.IsType<LatinoNumber>(primera.Elements[6]).Value);
        Assert.Equal(0.0, Assert.IsType<LatinoNumber>(Assert.IsType<LatinoList>(lista.Elements[7]).Elements[0]).Value);
    }

    [Fact]
    public void Matriz_Nivel_Y_Opciones_Invalidas()
    {
        var listaM = Assert.IsType<LatinoList>(Invocar(QrPlugin.Matriz, S("A"), Nulo, Nulo));
        var listaQ = Assert.IsType<LatinoList>(Invocar(QrPlugin.Matriz, S("A"), S("q")));
        var listaDefecto = Assert.IsType<LatinoList>(Invocar(QrPlugin.Matriz, S("A")));
        Assert.Equal(listaDefecto.Elements.Count, listaM.Elements.Count);
        Assert.Equal(listaDefecto.Elements.Count, listaQ.Elements.Count);
        // Nivel Q vs M por defecto produce matrices distintas.
        bool iguales = true;
        for (int y = 0; y < listaM.Elements.Count; y++)
        {
            var fm = Assert.IsType<LatinoList>(listaM.Elements[y]);
            var fq = Assert.IsType<LatinoList>(listaQ.Elements[y]);
            for (int x = 0; x < fm.Elements.Count; x++)
                if (((LatinoNumber)fm.Elements[x]).Value != ((LatinoNumber)fq.Elements[x]).Value)
                    iguales = false;
        }
        Assert.False(iguales);

        Error(QrPlugin.Matriz, "entre 1 y 3", Array.Empty<LatinoObject>());
        Error(QrPlugin.Matriz, "entre 1 y 3", S("A"), S("M"), Nulo, Nulo);
        Error(QrPlugin.Matriz, "no puede estar vacío", S(""));
        Error(QrPlugin.Matriz, "'texto' debe ser una cadena", N(42));
        Error(QrPlugin.Matriz, "'texto' debe ser una cadena", Nulo);
        Error(QrPlugin.Matriz, "'nivel' debe ser una cadena", S("A"), N(1));
        Error(QrPlugin.Matriz, "'nivel' inválido", S("A"), S("X"));
        Error(QrPlugin.Matriz, "sustituto UTF-16 suelto", S("\uD83D"));
        // Opciones: claves conocidas no aplicables se ignoran sin error.
        Invocar(QrPlugin.Matriz, S("A"), S("M"), D(("margen", N(2)), ("ansi", B(true)), ("titulo", S("t"))));
        // nulo en cualquier parámetro opcional intermedio o final toma el defecto.
        Invocar(QrPlugin.Matriz, S("A"), Nulo, Nulo);
    }

    // =====================================================================
    // qr.generar / qr.dataUri / qr.guardarSvg / qr.guardarPng
    // =====================================================================
    [Fact]
    public void Generar_DataUri_Y_GuardarSvg_Coinciden()
    {
        string svg = Assert.IsType<LatinoString>(Invocar(QrPlugin.Generar, S("https://ejemplo.com/ñandú"), S("Q"), N(512), D(("titulo", S("Mi <QR> & \"título\""))))).Value;
        var doc = System.Xml.Linq.XDocument.Parse(svg);
        Assert.Equal("http://www.w3.org/2000/svg", doc.Root!.Name.NamespaceName);
        Assert.Contains("width=\"512\" height=\"512\"", svg);
        Assert.Contains("Mi &lt;QR&gt; &amp; &quot;título&quot;", svg);

        string dataUri = Assert.IsType<LatinoString>(Invocar(QrPlugin.DataUri, S("https://ejemplo.com/ñandú"), S("Q"), N(512), D(("titulo", S("Mi <QR> & \"título\""))))).Value;
        Assert.StartsWith("data:image/svg+xml;base64,", dataUri);
        string decodificado = Encoding.UTF8.GetString(Convert.FromBase64String(dataUri.Substring("data:image/svg+xml;base64,".Length)));
        Assert.Equal(svg, decodificado);

        string dir = Path.Combine(Path.GetTempPath(), "latino_qr_plugin_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string rutaSvg = Path.Combine(dir, "salida.svg");
            var retorno = Invocar(QrPlugin.GuardarSvg, S(rutaSvg), S("https://ejemplo.com/ñandú"), S("Q"), N(512), D(("titulo", S("Mi <QR> & \"título\""))));
            Assert.True(Assert.IsType<LatinoBoolean>(retorno).Value);
            byte[] bytes = File.ReadAllBytes(rutaSvg);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            Assert.Equal(svg, Encoding.UTF8.GetString(bytes));
            Assert.Equal(new[] { "salida.svg" }, Directory.GetFiles(dir).Select(Path.GetFileName).ToArray());

            // Sobrescritura.
            Invocar(QrPlugin.GuardarSvg, S(rutaSvg), S("otro"), S("L"));
            string esperadoOtro = QrSvgRenderer.Renderizar(QrEncoder.Codificar("otro", new OpcionesQr { Nivel = NivelCorreccion.L }), 256, 4, QrColor.Negro, QrColor.Blanco, false, null);
            Assert.Equal(esperadoOtro, Encoding.UTF8.GetString(File.ReadAllBytes(rutaSvg)));
            Assert.NotEqual(svg, Encoding.UTF8.GetString(File.ReadAllBytes(rutaSvg)));

            // Directorio inexistente → RuntimeError en español.
            Error(QrPlugin.GuardarSvg, "directorio de destino no existe", S(Path.Combine(dir, "falta", "x.svg")), S("hola"));
            Error(QrPlugin.GuardarPng, "directorio de destino no existe", S(Path.Combine(dir, "falta", "x.png")), S("hola"));
            Error(QrPlugin.GuardarSvg, "entre 2 y 5", S(rutaSvg));
            Error(QrPlugin.GuardarSvg, "no puede estar vacío", S(""), S("hola"));
            Error(QrPlugin.GuardarPng, "entre 2 y 5", S(rutaSvg));
            Error(QrPlugin.GuardarPng, "no puede estar vacío", S(""), S("hola"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void GuardarPng_Genera_El_Mismo_Png_Que_El_Renderizador()
    {
        string dir = Path.Combine(Path.GetTempPath(), "latino_qr_png_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string ruta = Path.Combine(dir, "qr.png");
            var retorno = Invocar(QrPlugin.GuardarPng, S(ruta), S("Hola PNG"), S("H"), N(4), D(("colorOscuro", S("#112233")), ("margen", N(2))));
            Assert.True(Assert.IsType<LatinoBoolean>(retorno).Value);
            byte[] png = File.ReadAllBytes(ruta);
            var esperado = QrPngRenderer.Renderizar(QrEncoder.Codificar("Hola PNG", new OpcionesQr { Nivel = NivelCorreccion.H }), 4, 2, new QrColor(0x11, 0x22, 0x33), QrColor.Blanco, false);
            Assert.Equal(esperado, png);
            Assert.Equal(new[] { "qr.png" }, Directory.GetFiles(dir).Select(Path.GetFileName).ToArray());

            // Transparente RGBA.
            string rutaT = Path.Combine(dir, "transparente.png");
            Invocar(QrPlugin.GuardarPng, S(rutaT), S("Hola PNG"), Nulo, Nulo, D(("fondoTransparente", B(true)), ("colorOscuro", S("#00008080"))));
            byte[] pngT = File.ReadAllBytes(rutaT);
            Assert.Equal(6, pngT[25]); // tipo de color RGBA en IHDR
            var esperadoT = QrPngRenderer.Renderizar(QrEncoder.Codificar("Hola PNG"), 8, 4, new QrColor(0, 0, 0x80, 0x80), QrColor.Blanco, true);
            Assert.Equal(esperadoT, pngT);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Generar_Valida_Tamano_Colores_Contraste_Y_Titulo()
    {
        Error(QrPlugin.Generar, "'tamano' debe ser un entero entre 1 y 16384", S("A"), S("M"), N(0));
        Error(QrPlugin.Generar, "'tamano' debe ser un entero entre 1 y 16384", S("A"), S("M"), N(16385));
        Error(QrPlugin.Generar, "'tamano' debe ser un entero entre 1 y 16384", S("A"), S("M"), N(2.5));
        Error(QrPlugin.Generar, "'tamano' debe ser un entero entre 1 y 16384", S("A"), S("M"), S("256"));
        Error(QrPlugin.Generar, "'opciones' debe ser un diccionario", S("A"), S("M"), N(256), S("x"));
        Error(QrPlugin.Generar, "opción desconocida 'desconocida'", S("A"), S("M"), N(256), D(("desconocida", B(true))));
        Error(QrPlugin.Generar, "opción desconocida", S("A"), S("M"), N(256), D(("MARGEN", N(2))));
        Error(QrPlugin.Generar, "claves de 'opciones' deben ser cadenas", S("A"), S("M"), N(256), new LatinoDictionary(new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance) { [N(1)] = B(true) }, false));
        Error(QrPlugin.Generar, "color hexadecimal estricto", S("A"), S("M"), N(256), D(("colorOscuro", S("rojo"))));
        Error(QrPlugin.Generar, "color hexadecimal estricto", S("A"), S("M"), N(256), D(("colorOscuro", S("#12"))));
        Error(QrPlugin.Generar, "color hexadecimal estricto", S("A"), S("M"), N(256), D(("colorClaro", S("#GGGGGG"))));
        Error(QrPlugin.Generar, "color hexadecimal estricto", S("A"), S("M"), N(256), D(("colorOscuro", S("000000"))));
        Error(QrPlugin.Generar, "'colorOscuro' debe ser una cadena", S("A"), S("M"), N(256), D(("colorOscuro", N(0))));
        Error(QrPlugin.Generar, "no pueden ser idénticos", S("A"), S("M"), N(256), D(("colorOscuro", S("#000000")), ("colorClaro", S("#000"))));
        Error(QrPlugin.Generar, "contraste insuficiente", S("A"), S("M"), N(256), D(("colorOscuro", S("#000000")), ("colorClaro", S("#555555"))));
        Error(QrPlugin.Generar, "contraste insuficiente", S("A"), S("M"), N(256), D(("colorOscuro", S("#FFFFFF")), ("colorClaro", S("#EEEEEE"))));
        Error(QrPlugin.Generar, "contraste insuficiente", S("A"), S("M"), N(256), D(("fondoTransparente", B(true)), ("colorOscuro", S("#FFFFFF"))));
        Error(QrPlugin.Generar, "caracteres de control no válidos en XML 1.0", S("A"), S("M"), N(256), D(("titulo", S("mal\u0001titulo"))));
        Error(QrPlugin.Generar, "'titulo' debe ser una cadena", S("A"), S("M"), N(256), D(("titulo", N(5))));
        Error(QrPlugin.Generar, "'margen' debe ser un entero entre 0 y 100", S("A"), S("M"), N(256), D(("margen", N(101))));
        Error(QrPlugin.Generar, "'margen' debe ser un entero entre 0 y 100", S("A"), S("M"), N(256), D(("margen", N(-1))));
        Error(QrPlugin.Generar, "'fondoTransparente' debe ser lógico", S("A"), S("M"), N(256), D(("fondoTransparente", S("sí"))));
        Error(QrPlugin.Generar, "'eci' debe ser", S("A"), S("M"), N(256), D(("eci", S("utf8"))));
        Error(QrPlugin.Generar, "'versionMinima' debe ser un entero entre 1 y 40", S("A"), S("M"), N(256), D(("versionMinima", N(41))));
        Error(QrPlugin.Generar, "'mascara' debe ser un entero entre 0 y 7", S("A"), S("M"), N(256), D(("mascara", N(8))));
        Error(QrPlugin.Generar, "'elevarNivel' debe ser lógico", S("A"), S("M"), N(256), D(("elevarNivel", N(1))));
        Error(QrPlugin.Generar, "'forzarByte' debe ser lógico", S("A"), S("M"), N(256), D(("forzarByte", N(1))));
        Error(QrPlugin.Generar, "'ansi' debe ser lógico", S("A"), S("M"), N(256), D(("ansi", N(1))));
        Error(QrPlugin.Generar, "sustituto UTF-16 suelto", S("mal\uDE00"), S("M"));
        Error(QrPlugin.Generar, "no cabe", S(new string('9', 7090)), S("L"));
        Error(QrPlugin.Generar, "no cabe", S(new string('a', 2954)), S("L"));
        Error(QrPlugin.Generar, "'nivel' inválido", S("A"), S("Z"));

        // Valores nulos en opciones → defecto; mayúsculas/minúsculas de nivel aceptadas.
        string svg = Assert.IsType<LatinoString>(Invocar(QrPlugin.Generar, S("A"), S("l"), Nulo, D(("margen", Nulo), ("colorOscuro", Nulo), ("eci", Nulo)))).Value;
        Assert.Contains("<path fill=\"#000000\"", svg);
        string svgRojo = Assert.IsType<LatinoString>(Invocar(QrPlugin.Generar, S("A"), S("M"), Nulo, D(("colorOscuro", S("#F00"))))).Value;
        Assert.Contains("<path fill=\"#FF0000\"", svgRojo);
        string svgAlfa = Assert.IsType<LatinoString>(Invocar(QrPlugin.Generar, S("A"), S("M"), Nulo, D(("colorOscuro", S("#00000080"))))).Value;
        Assert.Contains("fill=\"#000000\" fill-opacity=\"0.502\"", svgAlfa);
    }

    // =====================================================================
    // qr.consola
    // =====================================================================
    [Fact]
    public void Consola_Parametros_Invertido_Margen_Y_Ansi()
    {
        string normal = Assert.IsType<LatinoString>(Invocar(QrPlugin.Consola, S("Consola"))).Value;
        var qr = QrEncoder.Codificar("Consola");
        Assert.Equal(QrConsoleRenderer.Renderizar(qr, 2, false, false), normal);
        Assert.Equal(13, normal.Split('\n').Length); // (21 + 2·2 + 1) / 2

        string invertido = Assert.IsType<LatinoString>(Invocar(QrPlugin.Consola, S("Consola"), Nulo, B(true))).Value;
        Assert.Equal(QrConsoleRenderer.Renderizar(qr, 2, true, false), invertido);
        Assert.NotEqual(normal, invertido);

        string margen0 = Assert.IsType<LatinoString>(Invocar(QrPlugin.Consola, S("Consola"), S("M"), B(false), N(0))).Value;
        Assert.Equal(11, margen0.Split('\n').Length); // (21 + 0 + 1) / 2
        Assert.All(margen0.Split('\n'), l => Assert.Equal(21, l.Length));

        string ansi = Assert.IsType<LatinoString>(Invocar(QrPlugin.Consola, S("Consola"), Nulo, Nulo, Nulo, D(("ansi", B(true))))).Value;
        Assert.StartsWith("\u001b[30;47m", ansi);
        Assert.EndsWith("\u001b[0m", ansi);
        Assert.Equal(normal, ansi.Replace("\u001b[30;47m", "").Replace("\u001b[0m", ""));

        // opciones["margen"] prevalece sobre el argumento posicional.
        string porOpciones = Assert.IsType<LatinoString>(Invocar(QrPlugin.Consola, S("Consola"), Nulo, Nulo, N(0), D(("margen", N(3))))).Value;
        Assert.Equal(QrConsoleRenderer.Renderizar(qr, 3, false, false), porOpciones);
        Assert.Equal(14, porOpciones.Split('\n').Length); // (21 + 6 + 1) / 2

        Error(QrPlugin.Consola, "'margen' debe ser un entero entre 0 y 100", S("A"), Nulo, Nulo, N(101));
        Error(QrPlugin.Consola, "'invertido' debe ser lógico", S("A"), Nulo, S("sí"));
        Error(QrPlugin.Consola, "entre 1 y 5", S("A"), Nulo, Nulo, Nulo, Nulo, Nulo);
    }

    // =====================================================================
    // qr.info y qr.cabe
    // =====================================================================
    [Fact]
    public void Info_Devuelve_Los_Ocho_Campos_Exactos()
    {
        var info = Assert.IsType<LatinoDictionary>(Invocar(QrPlugin.Info, S("canción"), S("Q")));
        Assert.Equal(8, info.Pairs.Count);
        Assert.Equal(1.0, Assert.IsType<LatinoNumber>(Valor(info, "version")).Value);
        Assert.Equal(21.0, Assert.IsType<LatinoNumber>(Valor(info, "modulos")).Value);
        Assert.Equal("Q", Assert.IsType<LatinoString>(Valor(info, "nivel")).Value);
        Assert.Equal("byte", Assert.IsType<LatinoString>(Valor(info, "modo")).Value);
        Assert.Equal(8.0, Assert.IsType<LatinoNumber>(Valor(info, "bytesUtf8")).Value);
        Assert.Equal(7.0, Assert.IsType<LatinoNumber>(Valor(info, "caracteres")).Value);
        double mascara = Assert.IsType<LatinoNumber>(Valor(info, "mascara")).Value;
        Assert.InRange(mascara, 0, 7);
        Assert.True(Assert.IsType<LatinoBoolean>(Valor(info, "eci")).Value);

        var infoEmoji = Assert.IsType<LatinoDictionary>(Invocar(QrPlugin.Info, S("😀e\u0301ñ")));
        Assert.Equal("M", Assert.IsType<LatinoString>(Valor(infoEmoji, "nivel")).Value);
        Assert.Equal(9.0, Assert.IsType<LatinoNumber>(Valor(infoEmoji, "bytesUtf8")).Value); // 4 + 1 + 2 + 2
        Assert.Equal(3.0, Assert.IsType<LatinoNumber>(Valor(infoEmoji, "caracteres")).Value); // 3 grafemas
        Assert.True(Assert.IsType<LatinoBoolean>(Valor(infoEmoji, "eci")).Value);

        var infoNum = Assert.IsType<LatinoDictionary>(Invocar(QrPlugin.Info, S("0123456789"), S("L")));
        Assert.Equal("numerico", Assert.IsType<LatinoString>(Valor(infoNum, "modo")).Value);
        Assert.False(Assert.IsType<LatinoBoolean>(Valor(infoNum, "eci")).Value);
        Assert.Equal(10.0, Assert.IsType<LatinoNumber>(Valor(infoNum, "caracteres")).Value);

        var infoAlfa = Assert.IsType<LatinoDictionary>(Invocar(QrPlugin.Info, S("HELLO WORLD"), S("H"), D(("forzarByte", B(true)), ("eci", B(true)))));
        Assert.Equal("byte", Assert.IsType<LatinoString>(Valor(infoAlfa, "modo")).Value);
        Assert.True(Assert.IsType<LatinoBoolean>(Valor(infoAlfa, "eci")).Value);
        Assert.Equal("H", Assert.IsType<LatinoString>(Valor(infoAlfa, "nivel")).Value);

        var info40 = Assert.IsType<LatinoDictionary>(Invocar(QrPlugin.Info, S("x"), S("M"), D(("versionMinima", N(40)), ("mascara", N(5)))));
        Assert.Equal(40.0, Assert.IsType<LatinoNumber>(Valor(info40, "version")).Value);
        Assert.Equal(177.0, Assert.IsType<LatinoNumber>(Valor(info40, "modulos")).Value);
        Assert.Equal(5.0, Assert.IsType<LatinoNumber>(Valor(info40, "mascara")).Value);

        Error(QrPlugin.Info, "no cabe", S(new string('x', 2332)), S("M"));
        Error(QrPlugin.Info, "entre 1 y 3", S("a"), S("M"), Nulo, Nulo);
    }

    [Fact]
    public void Cabe_Respeta_Limites_Y_No_Lanza_Por_Capacidad()
    {
        Assert.True(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('9', 7089)), S("L"))).Value);
        Assert.False(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('9', 7090)), S("L"))).Value);
        Assert.True(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('A', 1852)), S("H"))).Value);
        Assert.False(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('A', 1853)), S("H"))).Value);
        Assert.True(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('a', 2331)), S("M"))).Value);
        Assert.False(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('a', 2332)), S("M"))).Value);

        // ECI consume 12 bits: 2953 bytes ASCII caben sin ECI, pero con ECI solo caben 2952.
        Assert.True(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('a', 2953)), S("L"))).Value);
        Assert.False(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('a', 2953)), S("L"), D(("eci", B(true))))).Value);
        Assert.True(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('a', 2952)), S("L"), D(("eci", B(true))))).Value);
        // Con ECI "auto", ASCII no lleva ECI.
        Assert.True(Assert.IsType<LatinoBoolean>(Invocar(QrPlugin.Cabe, S(new string('a', 2953)), S("L"), D(("eci", S("auto"))))).Value);

        // Un texto inválido (vacío) sí lanza error; capacidad no.
        Error(QrPlugin.Cabe, "no puede estar vacío", S(""));
        Error(QrPlugin.Cabe, "'nivel' inválido", S("a"), S("W"));
    }

    // =====================================================================
    // qr.wifi y qr.creditos
    // =====================================================================
    [Fact]
    public void Wifi_Genera_Cadena_Con_Escapado_Correcto()
    {
        Assert.Equal("WIFI:T:WPA;S:MiRed;P:clave;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("MiRed"), S("clave"))).Value);
        Assert.Equal("WIFI:T:WEP;S:MiRed;P:1234;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("MiRed"), S("1234"), S("wep"))).Value);
        Assert.Equal("WIFI:T:nopass;S:Abierta;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("Abierta"), S(""), S("nopass"))).Value);
        Assert.Equal("WIFI:T:nopass;S:Abierta;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("Abierta"), S("ignorada"), S("NOPASS"))).Value);
        Assert.Equal("WIFI:T:WPA;S:Oculta;P:clave;H:true;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("Oculta"), S("clave"), Nulo, B(true))).Value);
        Assert.Equal("WIFI:T:nopass;S:Oculta;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("Oculta"), S(""), S("nopass"), B(false))).Value);
        Assert.Equal("WIFI:T:nopass;S:Oculta;H:true;;", Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi, S("Oculta"), S("x"), S("nopass"), B(true))).Value);

        string escapado = Assert.IsType<LatinoString>(Invocar(QrPlugin.Wifi,
            S("Mi;Red,con\"comillas:y\\barra"), S("p;a,s\"s:w\\d"), S("WPA"), B(true))).Value;
        Assert.Equal("WIFI:T:WPA;S:Mi\\;Red\\,con\\\"comillas\\:y\\\\barra;P:p\\;a\\,s\\\"s\\:w\\\\d;H:true;;", escapado);

        // La cadena wifi generada se codifica como QR y se recupera íntegra.
        var qr = QrEncoder.Codificar(escapado);
        Assert.Equal(escapado, QrDecoder.Decodificar(qr.Modulos).Texto);

        Error(QrPlugin.Wifi, "entre 2 y 4", S("solo-ssid"));
        Error(QrPlugin.Wifi, "'ssid' no puede estar vacío", S(""), S("clave"));
        Error(QrPlugin.Wifi, "'clave' debe ser una cadena", S("red"), Nulo);
        Error(QrPlugin.Wifi, "'clave' no puede estar vacía", S("red"), S(""), S("WPA"));
        Error(QrPlugin.Wifi, "'seguridad' inválida", S("red"), S("clave"), S("WPA3"));
        Error(QrPlugin.Wifi, "'seguridad' inválida", S("red"), S("clave"), S(""));
        Error(QrPlugin.Wifi, "'oculta' debe ser lógico", S("red"), S("clave"), Nulo, S("sí"));
    }

    [Fact]
    public void Creditos_Incluye_Licencia_Y_Marca()
    {
        string creditos = Assert.IsType<LatinoString>(Invocar(QrPlugin.Creditos)).Value;
        Assert.Contains("Latino.Plugin.Qr", creditos);
        Assert.Contains("1.0.0", creditos);
        Assert.Contains("ISO/IEC 18004:2024", creditos);
        Assert.Contains("Nayuki", creditos);
        Assert.Contains("MIT", creditos);
        Assert.Contains("DENSO WAVE", creditos);
        Assert.Contains("registered trademark", creditos);
        Error(QrPlugin.Creditos, "exactamente 0", S("x"));
    }

    // =====================================================================
    // Exportación opcional de muestras para zbarimg (CI) si QR_EXPORT_DIR está definido
    // =====================================================================
    [Fact]
    public void Exportar_Muestras_Pbm_Y_Png_Si_QrExportDir_Esta_Definido()
    {
        string? dir = Environment.GetEnvironmentVariable("QR_EXPORT_DIR");
        if (string.IsNullOrWhiteSpace(dir))
            return;
        Directory.CreateDirectory(dir);

        var muestras = new (string nombre, string texto, string nivel, int? versionMinima)[]
        {
            ("url", "https://ejemplo.com/ñandú?x=1&y=2#café", "M", null),
            ("unicode_eci", "canción, árbol, pingüino, niño 😀 — Latino.NET", "M", null),
            ("wifi", "WIFI:T:WPA;S:Mi\\;Red\\,casa;P:clave\\;secreta\\,con\\\"comillas\\:y\\\\barra;H:true;;", "M", null),
            ("v40", "Latino.NET v1.0.81 — QR versión 40 — ñáéíóú 😀", "M", 40)
        };

        var manifiesto = new StringBuilder();
        foreach (var (nombre, texto, nivel, versionMinima) in muestras)
        {
            var opc = new OpcionesQr { Nivel = Enum.Parse<NivelCorreccion>(nivel), VersionMinima = versionMinima };
            var qr = QrEncoder.Codificar(texto, opc);
            int escala = qr.Version >= 27 ? 5 : 6;
            const int margen = 4;
            int t = qr.ModulosPorLado + 2 * margen;

            // PBM P4 binario: 1 = negro, 0 = blanco, bits MSB primero.
            int lado = t * escala;
            var cabecera = Encoding.ASCII.GetBytes("P4\n" + lado.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + lado.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n");
            int bytesFila = (lado + 7) / 8;
            var cuerpo = new byte[lado * bytesFila];
            for (int py = 0; py < lado; py++)
            {
                int mf = py / escala - margen;
                for (int px = 0; px < lado; px++)
                {
                    int mc = px / escala - margen;
                    bool oscuro = mf >= 0 && mf < qr.ModulosPorLado && mc >= 0 && mc < qr.ModulosPorLado && qr.Modulos[mf][mc];
                    if (oscuro)
                        cuerpo[py * bytesFila + (px >> 3)] |= (byte)(0x80 >> (px & 7));
                }
            }
            using (var fs = File.Create(Path.Combine(dir, nombre + ".pbm")))
            {
                fs.Write(cabecera, 0, cabecera.Length);
                fs.Write(cuerpo, 0, cuerpo.Length);
            }

            byte[] png = QrPngRenderer.Renderizar(qr, escala, margen, QrColor.Negro, QrColor.Blanco, false);
            File.WriteAllBytes(Path.Combine(dir, nombre + ".png"), png);

            // Verificación local inmediata con el decodificador estricto de la matriz.
            Assert.Equal(texto, QrDecoder.Decodificar(qr.Modulos).Texto);
            manifiesto.Append(nombre).Append('\t').Append(nivel).Append('\t')
                .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(texto))).Append('\n');
        }
        File.WriteAllText(Path.Combine(dir, "manifiesto.tsv"), manifiesto.ToString(), new UTF8Encoding(false));
    }
}
