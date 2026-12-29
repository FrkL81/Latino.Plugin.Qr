using System.Text;

namespace Latino.Plugin.Qr.Core;

/// <summary>Renderizador de consola con medios bloques Unicode (2 filas por línea).</summary>
public static class QrConsoleRenderer
{
    private const char BloqueCompleto = '\u2588'; // █
    private const char MitadSuperior = '\u2580';  // ▀
    private const char MitadInferior = '\u2584';  // ▄
    private const char Vacio = ' ';

    /// <summary>
    /// Empaqueta 2 filas por línea. La fila inferior faltante se trata como clara
    /// (N + 2·margen es siempre impar). Tabla exacta de §4.6 de la especificación.
    /// </summary>
    public static string Renderizar(ResultadoQr qr, int margen, bool invertido, bool ansi)
    {
        int n = qr.ModulosPorLado;
        int t = n + 2 * margen;
        var sb = new StringBuilder();

        bool Oscuro(int fila, int columna)
        {
            int fy = fila - margen;
            int fx = columna - margen;
            return fy >= 0 && fy < n && fx >= 0 && fx < n && qr.Modulos[fy][fx];
        }

        if (ansi)
            sb.Append("\u001b[30;47m");

        for (int y = 0; y < t; y += 2)
        {
            if (y > 0)
                sb.Append('\n');
            bool hayInferior = y + 1 < t;
            for (int x = 0; x < t; x++)
            {
                bool superior = Oscuro(y, x);
                bool inferior = hayInferior && Oscuro(y + 1, x);
                char c;
                if (!invertido)
                {
                    c = superior
                        ? (inferior ? BloqueCompleto : MitadSuperior)
                        : (inferior ? MitadInferior : Vacio);
                }
                else
                {
                    c = superior
                        ? (inferior ? Vacio : MitadInferior)
                        : (inferior ? MitadSuperior : BloqueCompleto);
                }
                sb.Append(c);
            }
        }

        if (ansi)
            sb.Append("\u001b[0m");
        return sb.ToString();
    }
}
