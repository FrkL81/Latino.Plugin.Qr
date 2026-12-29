using System.Globalization;
using System.Text;

namespace Latino.Plugin.Qr.Core;

/// <summary>Renderizador SVG canónico (UTF-8, LF, InvariantCulture, un único path para módulos oscuros).</summary>
public static class QrSvgRenderer
{
    public static string Renderizar(ResultadoQr qr, int tamano, int margen, QrColor colorOscuro, QrColor colorClaro, bool fondoTransparente, string? titulo)
    {
        int n = qr.ModulosPorLado;
        int t = n + 2 * margen;
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(2048);

        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(tamano.ToString(inv))
          .Append("\" height=\"").Append(tamano.ToString(inv))
          .Append("\" viewBox=\"0 0 ").Append(t.ToString(inv)).Append(' ').Append(t.ToString(inv))
          .Append("\" shape-rendering=\"crispEdges\">\n");

        if (!string.IsNullOrEmpty(titulo))
            sb.Append("<title>").Append(QrValidation.EscaparXml(titulo)).Append("</title>\n");

        if (!fondoTransparente)
        {
            sb.Append("<rect x=\"0\" y=\"0\" width=\"").Append(t.ToString(inv))
              .Append("\" height=\"").Append(t.ToString(inv))
              .Append("\" fill=\"").Append(colorClaro.HexRgb).Append('"');
            if (!colorClaro.EsOpaco)
                sb.Append(" fill-opacity=\"").Append(colorClaro.OpacidadTexto).Append('"');
            sb.Append("/>\n");
        }

        sb.Append("<path fill=\"").Append(colorOscuro.HexRgb).Append('"');
        if (!colorOscuro.EsOpaco)
            sb.Append(" fill-opacity=\"").Append(colorOscuro.OpacidadTexto).Append('"');
        sb.Append(" d=\"");
        for (int y = 0; y < n; y++)
        {
            bool[] fila = qr.Modulos[y];
            int x = 0;
            while (x < n)
            {
                if (!fila[x])
                {
                    x++;
                    continue;
                }
                int inicio = x;
                while (x < n && fila[x])
                    x++;
                int longitud = x - inicio;
                sb.Append('M').Append((inicio + margen).ToString(inv)).Append(',').Append((y + margen).ToString(inv))
                  .Append("h").Append(longitud.ToString(inv)).Append("v1h-").Append(longitud.ToString(inv)).Append('z');
            }
        }
        sb.Append("\"/>\n</svg>\n");
        return sb.ToString();
    }
}
