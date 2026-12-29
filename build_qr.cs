#!/usr/bin/env dotnet
// Empaquetador multiplataforma de Latino.Plugin.Qr (file-based app .NET 10).
// Uso: dotnet run build_qr.cs [-- --core-path <ruta/Latino.Core.dll>]
//      o bien: LATINO_CORE_PATH=<ruta> dotnet run build_qr.cs
//
// Genera en dist/: qr.dll, qr-v<version>.zip (timestamps fijos 2026-01-01T00:00:00Z,
// permisos Unix 0644/0755) y SHA256SUMS.txt (UTF-8 sin BOM, LF estricto).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

static int Ejecutar(string fileName, IReadOnlyList<string> argumentos, string directorio)
{
    var psi = new ProcessStartInfo
    {
        FileName = fileName,
        WorkingDirectory = directorio,
        UseShellExecute = false,
        RedirectStandardOutput = false,
        RedirectStandardError = false
    };
    foreach (string arg in argumentos)
        psi.ArgumentList.Add(arg);

    using var proceso = Process.Start(psi);
    if (proceso is null)
    {
        Console.Error.WriteLine("No se pudo iniciar: " + fileName);
        return 1;
    }
    proceso.WaitForExit();
    return proceso.ExitCode;
}

static string EncontrarRaiz()
{
    var dir = new DirectoryInfo(Environment.CurrentDirectory);
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Latino.Plugin.Qr.slnx")))
            return dir.FullName;
        dir = dir.Parent;
    }
    throw new DirectoryNotFoundException("No se encontró Latino.Plugin.Qr.slnx en el árbol de directorios.");
}

static string? ParsearCorePath(string[] args)
{
    string? resultado = Environment.GetEnvironmentVariable("LATINO_CORE_PATH");
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i] == "--core-path" && i + 1 < args.Length)
            resultado = args[++i];
        else if (args[i].StartsWith("--core-path=", StringComparison.Ordinal))
            resultado = args[i]["--core-path=".Length..];
    }
    return string.IsNullOrWhiteSpace(resultado) ? null : resultado;
}

static bool EsEntradaProhibida(string nombreNormalizado)
{
    string archivo = Path.GetFileName(nombreNormalizado);
    string extension = Path.GetExtension(nombreNormalizado);
    return archivo.Equals("Latino.Core.dll", StringComparison.OrdinalIgnoreCase) ||
           extension.Equals(".pdb", StringComparison.OrdinalIgnoreCase) ||
           archivo.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
           (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) &&
            !archivo.Equals("qr.dll", StringComparison.OrdinalIgnoreCase));
}

try
{
    string raiz = EncontrarRaiz();
    string? corePath = ParsearCorePath(args);
    string rutaProyecto = Path.Combine(raiz, "src", "Latino.Plugin.Qr", "Latino.Plugin.Qr.csproj");
    string rutaTests = Path.Combine(raiz, "tests", "Latino.Plugin.Qr.Tests", "Latino.Plugin.Qr.Tests.csproj");
    string dist = Path.Combine(raiz, "dist");

    var xml = XDocument.Load(rutaProyecto);
    string version = xml.Root?.Element("PropertyGroup")?.Element("Version")?.Value?.Trim()
        ?? throw new InvalidOperationException("No se encontró <Version> en " + rutaProyecto);
    Console.WriteLine("=== Empaquetado Latino.Plugin.Qr v" + version + " ===");
    if (corePath is not null)
        Console.WriteLine("Latino.Core: " + corePath);

    string[] propiedadCore = corePath is null
        ? Array.Empty<string>()
        : new[] { "-p:LatinoCorePath=" + corePath };

    // 1. Limpiar dist/
    if (Directory.Exists(dist))
        Directory.Delete(dist, recursive: true);
    Directory.CreateDirectory(dist);

    // 2. Compilar Release
    var argsBuild = new List<string> { "build", rutaProyecto, "-c", "Release", "--nologo" };
    argsBuild.AddRange(propiedadCore);
    Console.WriteLine("[1/6] dotnet build (Release)...");
    if (Ejecutar("dotnet", argsBuild, raiz) != 0)
        return 1;

    // 3. Ejecutar pruebas xUnit en Release
    var argsTest = new List<string> { "test", rutaTests, "-c", "Release", "--nologo" };
    argsTest.AddRange(propiedadCore);
    Console.WriteLine("[2/6] dotnet test (Release)...");
    if (Ejecutar("dotnet", argsTest, raiz) != 0)
        return 1;

    // 4. Copiar qr.dll a dist/ con aserción de higiene
    string dllFuente = Path.Combine(raiz, "src", "Latino.Plugin.Qr", "bin", "Release", "net10.0", "qr.dll");
    if (!File.Exists(dllFuente))
        throw new FileNotFoundException("No se encontró el DLL compilado: " + dllFuente);
    string dllDestino = Path.Combine(dist, "qr.dll");
    File.Copy(dllFuente, dllDestino, overwrite: true);
    Console.WriteLine("[3/6] Copiado qr.dll a dist/.");

    // 5. ZIP con entradas normalizadas, timestamps fijos y permisos Unix 0644/0755
    string nombreZip = "qr-v" + version + ".zip";
    string rutaZip = Path.Combine(dist, nombreZip);
    var fechaFija = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    const int permisoArchivo = unchecked((int)(0x81A4U << 16)); // 0644 regular
    const int permisoCarpeta = unchecked((int)(0x81EDU << 16)); // 0755 directorio

    var archivos = new List<(string Nombre, string Ruta)>
    {
        ("qr.dll", dllDestino),
        ("README.md", Path.Combine(raiz, "README.md")),
        ("LICENSE", Path.Combine(raiz, "LICENSE")),
        ("THIRD-PARTY-NOTICES.txt", Path.Combine(raiz, "THIRD-PARTY-NOTICES.txt"))
    };
    string carpetaEjemplos = Path.Combine(raiz, "ejemplos");
    if (Directory.Exists(carpetaEjemplos))
    {
        foreach (string archivo in Directory.GetFiles(carpetaEjemplos, "*", SearchOption.AllDirectories)
                     .OrderBy(p => p.Replace('\\', '/'), StringComparer.Ordinal))
        {
            string relativa = Path.GetRelativePath(raiz, archivo).Replace('\\', '/');
            if (relativa.Split('/').Any(parte => parte.StartsWith('_') || parte.Equals("bin", StringComparison.OrdinalIgnoreCase) || parte.Equals("obj", StringComparison.OrdinalIgnoreCase)))
                continue;
            archivos.Add((relativa, archivo));
        }
    }

    var nombresEsperados = new List<string>();
    if (Directory.Exists(carpetaEjemplos))
        nombresEsperados.Add("ejemplos/");

    using (var stream = new FileStream(rutaZip, FileMode.Create, FileAccess.Write, FileShare.None))
    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
    {
        if (Directory.Exists(carpetaEjemplos))
        {
            var entradaDir = zip.CreateEntry("ejemplos/", CompressionLevel.Optimal);
            entradaDir.LastWriteTime = fechaFija;
            entradaDir.ExternalAttributes = permisoCarpeta;
        }
        foreach (var (nombre, ruta) in archivos)
        {
            string normalizado = nombre.Replace('\\', '/');
            if (normalizado.Contains("..", StringComparison.Ordinal) || normalizado.StartsWith('/'))
                throw new InvalidOperationException("Ruta insegura en el ZIP: " + normalizado);
            if (EsEntradaProhibida(normalizado))
                throw new InvalidOperationException("Higiene del ZIP: se rechaza incluir '" + normalizado + "'.");
            if (!File.Exists(ruta))
                throw new FileNotFoundException("Falta el archivo requerido para el ZIP: " + ruta);

            var entrada = zip.CreateEntry(normalizado, CompressionLevel.Optimal);
            entrada.LastWriteTime = fechaFija;
            entrada.ExternalAttributes = permisoArchivo;
            using var origen = File.OpenRead(ruta);
            using var destino = entrada.Open();
            origen.CopyTo(destino);
            nombresEsperados.Add(normalizado);
        }
    }

    // Verificación posterior del ZIP: conjunto exacto de entradas, timestamps fijos y sin archivos prohibidos.
    using (var lectura = ZipFile.OpenRead(rutaZip))
    {
        var nombresReales = lectura.Entries.Select(e => e.FullName).ToList();
        if (!nombresReales.SequenceEqual(nombresEsperados))
            throw new InvalidOperationException("El contenido del ZIP no coincide con el esperado: " + string.Join(", ", nombresReales));
        foreach (var entrada in lectura.Entries)
        {
            // El ZIP almacena la fecha DOS en hora local sin desplazamiento: se compara el reloj de pared.
            if (entrada.LastWriteTime.DateTime != fechaFija.DateTime)
                throw new InvalidOperationException("Timestamp no fijo en la entrada del ZIP: " + entrada.FullName);
            if (EsEntradaProhibida(entrada.FullName))
                throw new InvalidOperationException("Higiene del ZIP: entrada prohibida '" + entrada.FullName + "'.");
            if (entrada.FullName.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) ||
                entrada.FullName.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) ||
                entrada.FullName.Contains("Latino.Core.dll", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Higiene del ZIP: entrada prohibida '" + entrada.FullName + "'.");
        }
    }
    Console.WriteLine("[4/6] ZIP creado: " + nombreZip + " (" + nombresEsperados.Count + " entradas).");

    // Aserción de higiene sobre dist/: solo qr.dll, el ZIP y SHA256SUMS.txt (sin Core/PDB/deps.json).
    foreach (string rutaDist in Directory.GetFiles(dist))
    {
        string nombre = Path.GetFileName(rutaDist);
        if (EsEntradaProhibida(nombre))
            throw new InvalidOperationException("Higiene de dist/: archivo prohibido '" + nombre + "'.");
    }
    Console.WriteLine("[5/6] Higiene verificada: sin Latino.Core.dll, *.pdb ni *.deps.json.");

    // 6. SHA256SUMS.txt (minúsculas, dos espacios, LF estricto, UTF-8 sin BOM)
    string[] artefactos = { "qr.dll", nombreZip };
    var sb = new StringBuilder();
    foreach (string nombre in artefactos)
    {
        byte[] hash = SHA256.HashData(File.ReadAllBytes(Path.Combine(dist, nombre)));
        sb.Append(Convert.ToHexStringLower(hash)).Append("  ").Append(nombre).Append('\n');
    }
    byte[] bytesSums = new UTF8Encoding(false).GetBytes(sb.ToString());
    File.WriteAllBytes(Path.Combine(dist, "SHA256SUMS.txt"), bytesSums);

    var permitidos = new HashSet<string>(StringComparer.Ordinal) { "qr.dll", nombreZip, "SHA256SUMS.txt" };
    var sobrantes = Directory.GetFiles(dist).Select(Path.GetFileName).Where(n => n is null || !permitidos.Contains(n)).ToList();
    if (sobrantes.Count > 0)
        throw new InvalidOperationException("Archivos inesperados en dist/: " + string.Join(", ", sobrantes));
    if (bytesSums.Length >= 3 && bytesSums[0] == 0xEF && bytesSums[1] == 0xBB && bytesSums[2] == 0xBF)
        throw new InvalidOperationException("SHA256SUMS.txt no debe llevar BOM.");
    if (Encoding.UTF8.GetString(bytesSums).Contains('\r'))
        throw new InvalidOperationException("SHA256SUMS.txt debe usar LF estricto.");
    Console.WriteLine("[6/6] SHA256SUMS.txt generado (LF, sin BOM).");

    Console.WriteLine("=== Artefactos en dist/ ===");
    foreach (string nombre in artefactos.Concat(new[] { "SHA256SUMS.txt" }))
    {
        var info = new FileInfo(Path.Combine(dist, nombre));
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(info.FullName)));
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "  {0,-20} {1,9} bytes  sha256={2}", nombre, info.Length, hash));
    }
    Console.WriteLine("=== SHA256SUMS.txt ===");
    Console.Write(sb.ToString());
    Console.WriteLine("=== ZIP: entradas ===");
    using (var lectura = ZipFile.OpenRead(rutaZip))
    {
        foreach (var entrada in lectura.Entries)
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  {0,-34} {1,9} bytes  {2:yyyy-MM-ddTHH:mm:ssZ}  modo={3:x4}",
                entrada.FullName, entrada.Length, entrada.LastWriteTime.DateTime, (entrada.ExternalAttributes >> 16) & 0xFFFF));
    }
    Console.WriteLine("OK: empaquetado completado.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR: " + ex.Message);
    return 1;
}
