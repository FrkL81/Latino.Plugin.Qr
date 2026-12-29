using System.Text;

namespace Latino.Plugin.Qr.Core;

/// <summary>Escritura atómica de archivos: temporal en la misma carpeta + File.Move con sobrescritura.</summary>
public static class EscrituraAtomica
{
    public static void EscribirTextoUtf8(string ruta, string contenido)
    {
        EscribirBytes(ruta, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(contenido));
    }

    public static void EscribirBytes(string ruta, byte[] contenido)
    {
        if (string.IsNullOrWhiteSpace(ruta))
            throw new QrError("La ruta de destino no puede estar vacía.");

        string completa;
        try
        {
            completa = Path.GetFullPath(ruta);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            throw new QrError($"Ruta de destino no válida '{ruta}': {ex.Message}");
        }

        string? directorio = Path.GetDirectoryName(completa);
        if (string.IsNullOrEmpty(directorio) || !Directory.Exists(directorio))
            throw new QrError($"No se pudo escribir '{ruta}': el directorio de destino no existe.");

        string temporal = Path.Combine(directorio, "." + Path.GetFileName(completa) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporal, contenido);
            File.Move(temporal, completa, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            try
            {
                if (File.Exists(temporal))
                    File.Delete(temporal);
            }
            catch (Exception limpieza) when (limpieza is IOException or UnauthorizedAccessException)
            {
                // Limpieza best-effort del temporal; se informa el error original.
            }
            throw new QrError($"No se pudo escribir '{ruta}': {ex.Message}");
        }
    }
}
