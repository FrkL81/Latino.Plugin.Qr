using System.Globalization;
using System.Text;
using Latino.Core.Runtime;
using Latino.Core.Types;
using Latino.Plugin.Qr.Core;

namespace Latino.Plugin.Qr;

/// <summary>
/// Plugin oficial Latino.NET para generación de códigos QR (ISO/IEC 18004:2024).
/// Expone 10 funciones bajo el espacio de nombres <c>qr.*</c> mediante <c>incluir("qr")</c>.
/// </summary>
public static class QrPlugin
{
    public const string Version = "1.0.0";
    public const string PrefijoDataUri = "data:image/svg+xml;base64,";

    // ---------------------------------------------------------------------
    // 1. qr.matriz
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.matriz",
        Args = "texto, [nivel = \"M\"], [opciones]",
        Help = "Devuelve la matriz de módulos (lista de filas con 0/1) sin margen, origen arriba-izquierda.",
        Returns = "lista")]
    public static LatinoObject Matriz(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "matriz";
        QrValidation.ValidarAridad(fn, args, 1, 3);
        string texto = QrValidation.ExigirTexto(fn, args[0]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 1);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 2);
        opc.Codificacion.Nivel = nivel;

        ResultadoQr qr = Codificar(fn, texto, opc);
        var filas = new List<LatinoObject>(qr.ModulosPorLado);
        foreach (bool[] fila in qr.Modulos)
        {
            var elementos = new List<LatinoObject>(fila.Length);
            foreach (bool oscuro in fila)
                elementos.Add(new LatinoNumber(oscuro ? 1 : 0));
            filas.Add(new LatinoList(elementos));
        }
        return new LatinoList(filas);
    }

    // ---------------------------------------------------------------------
    // 2. qr.generar
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.generar",
        Args = "texto, [nivel = \"M\"], [tamano = 256], [opciones]",
        Help = "Genera un SVG canónico UTF-8 del código QR como cadena.",
        Returns = "cadena")]
    public static LatinoObject Generar(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "generar";
        QrValidation.ValidarAridad(fn, args, 1, 4);
        string texto = QrValidation.ExigirTexto(fn, args[0]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 1);
        int tamano = QrValidation.OpcionalEntero(fn, args, 2, "tamano", QrValidation.TamanoDefecto, QrValidation.TamanoMinimo, QrValidation.TamanoMaximo);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 3);
        opc.Codificacion.Nivel = nivel;

        ResultadoQr qr = Codificar(fn, texto, opc);
        return new LatinoString(RenderizarSvg(fn, qr, opc, tamano));
    }

    // ---------------------------------------------------------------------
    // 3. qr.guardarSvg
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.guardarSvg",
        Args = "ruta, texto, [nivel = \"M\"], [tamano = 256], [opciones]",
        Help = "Guarda el SVG del código QR con escritura atómica UTF-8 sin BOM y devuelve cierto.",
        Returns = "logico")]
    public static LatinoObject GuardarSvg(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "guardarSvg";
        QrValidation.ValidarAridad(fn, args, 2, 5);
        string ruta = QrValidation.ExigirTexto(fn, args[0], "ruta");
        string texto = QrValidation.ExigirTexto(fn, args[1]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 2);
        int tamano = QrValidation.OpcionalEntero(fn, args, 3, "tamano", QrValidation.TamanoDefecto, QrValidation.TamanoMinimo, QrValidation.TamanoMaximo);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 4);
        opc.Codificacion.Nivel = nivel;

        ResultadoQr qr = Codificar(fn, texto, opc);
        string svg = RenderizarSvg(fn, qr, opc, tamano);
        Escribir(fn, () => EscrituraAtomica.EscribirTextoUtf8(ruta, svg));
        return new LatinoBoolean(true);
    }

    // ---------------------------------------------------------------------
    // 4. qr.guardarPng
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.guardarPng",
        Args = "ruta, texto, [nivel = \"M\"], [escala = 8], [opciones]",
        Help = "Guarda un PNG 8-bit puro (ZLibStream + CRC-32 manual) con escritura atómica y devuelve cierto.",
        Returns = "logico")]
    public static LatinoObject GuardarPng(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "guardarPng";
        QrValidation.ValidarAridad(fn, args, 2, 5);
        string ruta = QrValidation.ExigirTexto(fn, args[0], "ruta");
        string texto = QrValidation.ExigirTexto(fn, args[1]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 2);
        int escala = QrValidation.OpcionalEntero(fn, args, 3, "escala", QrValidation.EscalaDefecto, QrValidation.EscalaMinima, QrValidation.EscalaMaxima);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 4);
        opc.Codificacion.Nivel = nivel;

        ResultadoQr qr = Codificar(fn, texto, opc);
        int margen = opc.Margen ?? QrValidation.MargenSvgDefecto;
        QrValidation.ValidarContraste(fn, opc.ColorOscuro, opc.ColorClaro, opc.FondoTransparente);
        byte[] png = QrPngRenderer.Renderizar(qr, escala, margen, opc.ColorOscuro, opc.ColorClaro, opc.FondoTransparente);
        Escribir(fn, () => EscrituraAtomica.EscribirBytes(ruta, png));
        return new LatinoBoolean(true);
    }

    // ---------------------------------------------------------------------
    // 5. qr.dataUri
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.dataUri",
        Args = "texto, [nivel = \"M\"], [tamano = 256], [opciones]",
        Help = "Devuelve \"data:image/svg+xml;base64,...\" del SVG generado.",
        Returns = "cadena")]
    public static LatinoObject DataUri(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "dataUri";
        QrValidation.ValidarAridad(fn, args, 1, 4);
        string texto = QrValidation.ExigirTexto(fn, args[0]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 1);
        int tamano = QrValidation.OpcionalEntero(fn, args, 2, "tamano", QrValidation.TamanoDefecto, QrValidation.TamanoMinimo, QrValidation.TamanoMaximo);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 3);
        opc.Codificacion.Nivel = nivel;

        ResultadoQr qr = Codificar(fn, texto, opc);
        string svg = RenderizarSvg(fn, qr, opc, tamano);
        string base64 = Convert.ToBase64String(new UTF8Encoding(false).GetBytes(svg));
        return new LatinoString(PrefijoDataUri + base64);
    }

    // ---------------------------------------------------------------------
    // 6. qr.consola
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.consola",
        Args = "texto, [nivel = \"M\"], [invertido = falso], [margen = 2], [opciones]",
        Help = "Devuelve el código QR en medios bloques Unicode para consola (opción \"ansi\": cierto para colores ANSI).",
        Returns = "cadena")]
    public static LatinoObject Consola(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "consola";
        QrValidation.ValidarAridad(fn, args, 1, 5);
        string texto = QrValidation.ExigirTexto(fn, args[0]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 1);
        bool invertido = QrValidation.OpcionalLogico(fn, args, 2, "invertido", false);
        int margen = QrValidation.OpcionalEntero(fn, args, 3, "margen", QrValidation.MargenConsolaDefecto, QrValidation.MargenMinimo, QrValidation.MargenMaximo);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 4);
        opc.Codificacion.Nivel = nivel;
        if (opc.Margen.HasValue)
            margen = opc.Margen.Value;

        ResultadoQr qr = Codificar(fn, texto, opc);
        return new LatinoString(QrConsoleRenderer.Renderizar(qr, margen, invertido, opc.Ansi));
    }

    // ---------------------------------------------------------------------
    // 7. qr.info
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.info",
        Args = "texto, [nivel = \"M\"], [opciones]",
        Help = "Devuelve un diccionario con version, modulos, nivel, modo, bytesUtf8, caracteres, mascara y eci.",
        Returns = "diccionario")]
    public static LatinoObject Info(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "info";
        QrValidation.ValidarAridad(fn, args, 1, 3);
        string texto = QrValidation.ExigirTexto(fn, args[0]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 1);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 2);
        opc.Codificacion.Nivel = nivel;

        ResultadoQr qr = Codificar(fn, texto, opc);
        var pares = new Dictionary<LatinoObject, LatinoObject>(LatinoObjectComparer.Instance)
        {
            [new LatinoString("version")] = new LatinoNumber(qr.Version),
            [new LatinoString("modulos")] = new LatinoNumber(qr.ModulosPorLado),
            [new LatinoString("nivel")] = new LatinoString(qr.NombreNivel),
            [new LatinoString("modo")] = new LatinoString(qr.NombreModo),
            [new LatinoString("bytesUtf8")] = new LatinoNumber(qr.BytesUtf8),
            [new LatinoString("caracteres")] = new LatinoNumber(qr.Caracteres),
            [new LatinoString("mascara")] = new LatinoNumber(qr.Mascara),
            [new LatinoString("eci")] = new LatinoBoolean(qr.Eci)
        };
        return new LatinoDictionary(pares, false);
    }

    // ---------------------------------------------------------------------
    // 8. qr.cabe
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.cabe",
        Args = "texto, [nivel = \"M\"], [opciones]",
        Help = "Indica si el texto cabe en la versión 40 para el nivel y opciones indicados, sin lanzar error por capacidad.",
        Returns = "logico")]
    public static LatinoObject Cabe(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "cabe";
        QrValidation.ValidarAridad(fn, args, 1, 3);
        string texto = QrValidation.ExigirTexto(fn, args[0]);
        NivelCorreccion nivel = QrValidation.LeerNivel(fn, args, 1);
        OpcionesQrCompletas opc = QrValidation.LeerOpciones(fn, args, 2);
        opc.Codificacion.Nivel = nivel;

        try
        {
            return new LatinoBoolean(QrEncoder.Cabe(texto, opc.Codificacion));
        }
        catch (QrError ex)
        {
            throw new RuntimeError(null!, ex.Message);
        }
    }

    // ---------------------------------------------------------------------
    // 9. qr.wifi
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.wifi",
        Args = "ssid, clave, [seguridad = \"WPA\"], [oculta = falso]",
        Help = "Devuelve la cadena estándar WIFI:T:...;S:...;P:...;H:...;; con escapado de \\, ;, ,, \" y :.",
        Returns = "cadena")]
    public static LatinoObject Wifi(Interpreter interp, List<LatinoObject> args)
    {
        const string fn = "wifi";
        QrValidation.ValidarAridad(fn, args, 2, 4);
        string ssid = QrValidation.ExigirTexto(fn, args[0], "ssid");
        string clave = QrValidation.ExigirCadena(fn, "clave", args[1]);
        string seguridadTexto = QrValidation.OpcionalCadena(fn, args, 2, "seguridad", "WPA");
        bool oculta = QrValidation.OpcionalLogico(fn, args, 3, "oculta", false);

        string seguridad;
        if (string.Equals(seguridadTexto, "WPA", StringComparison.OrdinalIgnoreCase))
            seguridad = "WPA";
        else if (string.Equals(seguridadTexto, "WEP", StringComparison.OrdinalIgnoreCase))
            seguridad = "WEP";
        else if (string.Equals(seguridadTexto, "nopass", StringComparison.OrdinalIgnoreCase))
            seguridad = "nopass";
        else
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.wifi(): 'seguridad' inválida '{0}'; valores permitidos: \"WPA\", \"WEP\" o \"nopass\".", seguridadTexto));

        if (seguridad != "nopass" && clave.Length == 0)
            throw new RuntimeError(null!, string.Format(CultureInfo.InvariantCulture,
                "qr.wifi(): 'clave' no puede estar vacía cuando la seguridad es \"{0}\".", seguridad));

        var sb = new StringBuilder();
        sb.Append("WIFI:T:").Append(seguridad)
          .Append(";S:").Append(EscaparWifi(ssid)).Append(';');
        if (seguridad != "nopass")
            sb.Append("P:").Append(EscaparWifi(clave)).Append(';');
        if (oculta)
            sb.Append("H:true;");
        sb.Append(';');
        return new LatinoString(sb.ToString());
    }

    private static string EscaparWifi(string valor)
    {
        var sb = new StringBuilder(valor.Length + 4);
        foreach (char c in valor)
        {
            if (c is '\\' or ';' or ',' or '"' or ':')
                sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------------
    // 10. qr.creditos
    // ---------------------------------------------------------------------
    [LatinoExtension("qr.creditos",
        Args = "",
        Help = "Devuelve el aviso de implementación, licencia MIT de referencia y marca registrada de DENSO WAVE.",
        Returns = "cadena")]
    public static LatinoObject Creditos(Interpreter interp, List<LatinoObject> args)
    {
        QrValidation.ValidarAridad("creditos", args, 0, 0);
        return new LatinoString(
            "Latino.Plugin.Qr (qr.dll) v" + Version + " — implementación propia en C# puro, sin dependencias NuGet externas, " +
            "del estándar ISO/IEC 18004:2024 (QR Code Model 2, versiones 1-40, niveles L/M/Q/H).\n" +
            "Diseño basado en la biblioteca de referencia QR Code generator library de Project Nayuki " +
            "(https://www.nayuki.io/page/qr-code-generator-library), licencia MIT; aviso completo en THIRD-PARTY-NOTICES.txt.\n" +
            "QR Code is a registered trademark of DENSO WAVE INCORPORATED.");
    }

    // ---------------------------------------------------------------------
    // Utilidades internas
    // ---------------------------------------------------------------------
    private static ResultadoQr Codificar(string funcion, string texto, OpcionesQrCompletas opc)
    {
        try
        {
            return QrEncoder.Codificar(texto, opc.Codificacion);
        }
        catch (QrError ex)
        {
            throw new RuntimeError(null!, ex.Message);
        }
    }

    private static string RenderizarSvg(string funcion, ResultadoQr qr, OpcionesQrCompletas opc, int tamano)
    {
        int margen = opc.Margen ?? QrValidation.MargenSvgDefecto;
        QrValidation.ValidarContraste(funcion, opc.ColorOscuro, opc.ColorClaro, opc.FondoTransparente);
        return QrSvgRenderer.Renderizar(qr, tamano, margen, opc.ColorOscuro, opc.ColorClaro, opc.FondoTransparente, opc.Titulo);
    }

    private static void Escribir(string funcion, Action accion)
    {
        try
        {
            accion();
        }
        catch (QrError ex)
        {
            throw new RuntimeError(null!, ex.Message);
        }
    }
}
