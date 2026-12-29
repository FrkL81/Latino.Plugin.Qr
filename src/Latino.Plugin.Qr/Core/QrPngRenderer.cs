using System.IO.Compression;

namespace Latino.Plugin.Qr.Core;

/// <summary>Renderizador PNG 8-bit puro (sin dependencias): ZLibStream + CRC-32 manual.</summary>
public static class QrPngRenderer
{
    private static readonly byte[] FirmaPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly uint[] TablaCrc32 = ConstruirTablaCrc32();

    /// <summary>Genera los bytes de un PNG válido (RGB si todo es opaco; RGBA si hay transparencia).</summary>
    public static byte[] Renderizar(ResultadoQr qr, int escala, int margen, QrColor colorOscuro, QrColor colorClaro, bool fondoTransparente)
    {
        int n = qr.ModulosPorLado;
        int modulosPorLado = n + 2 * margen;
        int ancho = modulosPorLado * escala;
        int alto = modulosPorLado * escala;

        bool conAlfa = fondoTransparente || !colorOscuro.EsOpaco || !colorClaro.EsOpaco;
        int canales = conAlfa ? 4 : 3;
        byte tipoColor = conAlfa ? (byte)6 : (byte)2;

        byte[] pixelOscuro = conAlfa
            ? new[] { colorOscuro.R, colorOscuro.G, colorOscuro.B, colorOscuro.A }
            : new[] { colorOscuro.R, colorOscuro.G, colorOscuro.B };
        byte[] pixelClaro = fondoTransparente
            ? new byte[] { 0, 0, 0, 0 }
            : (conAlfa
                ? new[] { colorClaro.R, colorClaro.G, colorClaro.B, colorClaro.A }
                : new[] { colorClaro.R, colorClaro.G, colorClaro.B });

        byte[] datosFiltrados;
        using (var memoria = new MemoryStream())
        {
            using (var zlib = new ZLibStream(memoria, CompressionLevel.Optimal, leaveOpen: true))
            {
                var fila = new byte[1 + ancho * canales];
                fila[0] = 0; // filtro None
                for (int py = 0; py < alto; py++)
                {
                    int moduloFila = py / escala - margen;
                    bool[]? modulos = moduloFila >= 0 && moduloFila < n ? qr.Modulos[moduloFila] : null;
                    int pos = 1;
                    for (int moduloCol = -margen; moduloCol < n + margen; moduloCol++)
                    {
                        bool oscuro = modulos is not null && moduloCol >= 0 && moduloCol < n && modulos[moduloCol];
                        byte[] pixel = oscuro ? pixelOscuro : pixelClaro;
                        for (int k = 0; k < escala; k++)
                        {
                            Buffer.BlockCopy(pixel, 0, fila, pos, canales);
                            pos += canales;
                        }
                    }
                    zlib.Write(fila, 0, fila.Length);
                }
            }
            datosFiltrados = memoria.ToArray();
        }

        using var png = new MemoryStream();
        png.Write(FirmaPng, 0, FirmaPng.Length);

        var ihdr = new byte[13];
        EscribirEnteroBigEndian(ihdr, 0, ancho);
        EscribirEnteroBigEndian(ihdr, 4, alto);
        ihdr[8] = 8;          // profundidad de bit
        ihdr[9] = tipoColor;  // tipo de color: 2 = RGB, 6 = RGBA
        ihdr[10] = 0;         // compresión deflate
        ihdr[11] = 0;         // método de filtrado
        ihdr[12] = 0;         // sin entrelazado
        EscribirChunk(png, "IHDR", ihdr);
        EscribirChunk(png, "IDAT", datosFiltrados);
        EscribirChunk(png, "IEND", Array.Empty<byte>());
        return png.ToArray();
    }

    private static void EscribirChunk(Stream salida, string tipo, byte[] datos)
    {
        var longitud = new byte[4];
        EscribirEnteroBigEndian(longitud, 0, datos.Length);
        salida.Write(longitud, 0, 4);
        byte[] tipoBytes = System.Text.Encoding.ASCII.GetBytes(tipo);
        salida.Write(tipoBytes, 0, 4);
        salida.Write(datos, 0, datos.Length);
        uint crc = Crc32(tipoBytes, datos);
        var crcBytes = new byte[4];
        EscribirEnteroBigEndian(crcBytes, 0, unchecked((int)crc));
        salida.Write(crcBytes, 0, 4);
    }

    private static void EscribirEnteroBigEndian(byte[] destino, int offset, int valor)
    {
        destino[offset] = (byte)(valor >> 24);
        destino[offset + 1] = (byte)(valor >> 16);
        destino[offset + 2] = (byte)(valor >> 8);
        destino[offset + 3] = (byte)valor;
    }

    /// <summary>CRC-32 (polinomio 0xEDB88320 reflejado) manual sobre tipo + datos de un chunk.</summary>
    public static uint Crc32(byte[] tipo, byte[] datos)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < tipo.Length; i++)
            crc = TablaCrc32[(crc ^ tipo[i]) & 0xFF] ^ (crc >> 8);
        for (int i = 0; i < datos.Length; i++)
            crc = TablaCrc32[(crc ^ datos[i]) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] ConstruirTablaCrc32()
    {
        var tabla = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            tabla[n] = c;
        }
        return tabla;
    }
}
