<p align="center"><img src="assets/banner.webp" alt="Latino.Plugin.Qr" width="100%"></p>

# Latino.Plugin.Qr (`qr.dll`)

<p align="center">
  <a href="https://github.com/FrkL81/Latino.Plugin.Qr/actions/workflows/ci.yml"><img src="https://github.com/FrkL81/Latino.Plugin.Qr/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/FrkL81/Latino.Plugin.Qr/releases/latest"><img src="https://img.shields.io/github/v/release/FrkL81/Latino.Plugin.Qr?label=release" alt="Release"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="Latino.NET v1.0.81+" src="https://img.shields.io/badge/Latino.NET-v1.0.81%2B-50FA7B">
  <img alt="0 NuGets" src="https://img.shields.io/badge/dependencias-0%20NuGets-2ea043">
  <img alt="ISO/IEC 18004" src="https://img.shields.io/badge/ISO%2FIEC-18004%3A2024-informational">
  <img alt="Licencia MIT" src="https://img.shields.io/badge/licencia-MIT-blue">
</p>

Generador de códigos QR **ISO/IEC 18004:2024 (Modelo 2, versiones 1–40)** para **Latino.NET v1.0.81**, escrito en **.NET 10** con **cero dependencias NuGet externas**. Se carga como plugin oficial mediante `incluir("qr")` y expone 10 funciones `[LatinoExtension]` bajo el espacio de nombres `qr.*`: matriz de módulos, SVG canónico, PNG 8-bit puro (`ZLibStream` + CRC-32 manual), `dataUri`, render para consola con medios bloques Unicode, `info`, `cabe`, `wifi` y `creditos`.

- **SDK mínimo:** Latino.NET `v1.0.81` (`Latino.Core.dll`)
- **Target:** `net10.0` · **SDK build:** `10.0.100` (`global.json`, `rollForward: latestMinor`)
- **Niveles de corrección:** `L`, `M` (por defecto), `Q`, `H`
- **Modos:** `numerico`, `alfanumerico`, `byte` (UTF-8 estricto) con ECI 26 (`auto` / `cierto` / `falso`)
- **Licencia:** MIT

## Instalación

Copiar `qr.dll` en la carpeta `lib/` junto al ejecutable `latino` (o en la carpeta donde residen los scripts `.lat`). `incluir("qr")` resuelve el plugin desde `lib/` o el directorio actual.

También puede descargar el ZIP del release (contiene `qr.dll`, `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.txt` y `ejemplos/`) y descomprimirlo en `runtime/lib/`.

Para compilar desde el código fuente, coloque `Latino.Core.dll` en `runtime/lib/` (o pase `-p:LatinoCorePath=<ruta>`):

```bash
dotnet build src/Latino.Plugin.Qr/Latino.Plugin.Qr.csproj -c Release
dotnet test tests/Latino.Plugin.Qr.Tests/Latino.Plugin.Qr.Tests.csproj -c Release
```

Empaquetado reproducible (`dist/qr.dll`, `dist/qr-v1.0.0.zip` con timestamps fijos y `dist/SHA256SUMS.txt` LF sin BOM):

```bash
dotnet run build_qr.cs
# o indicando la ruta de Latino.Core.dll
dotnet run build_qr.cs -- --core-path /ruta/a/Latino.Core.dll
```

## Inicio rápido

```latino
incluir("qr")

# SVG canónico como cadena
svg = qr.generar("https://ejemplo.com/ñandú", "M", 256, {"titulo": "Mi QR"})

# Guardar SVG (UTF-8 sin BOM, escritura atómica) y PNG 8-bit
qr.guardarSvg("salida/qr.svg", "https://ejemplo.com", "M", 320)
qr.guardarPng("salida/qr.png", "https://ejemplo.com", "M", 8, {"margen": 4})

# QR en la consola con medios bloques Unicode
escribir(qr.consola("Latino.NET", "M", falso, 1))
```

Ejemplo completo en [`ejemplos/ejemplo_basico.lat`](ejemplos/ejemplo_basico.lat):

```latino
incluir("qr")

# WiFi para escanear y conectar (escapa \, ;, ,, " y :)
wifi = qr.wifi("Mi Red", "clave;secreta", "WPA", cierto)
qr.guardarPng("_salida/wifi.png", wifi, "M", 8, {
    "margen": 4,
    "colorOscuro": "#0D47A1",
    "titulo": "WiFi Mi Red"
})

# Código QR en la consola con colores ANSI
escribir(qr.consola(wifi, "M", falso, 2, {"ansi": cierto}))

# Metadatos del símbolo generado
info = qr.info("https://ejemplo.com/ñandú?x=1&y=2#café", "M")
escribir("Versión " .. info["version"] .. " | modo " .. info["modo"] .. " | máscara " .. info["mascara"])
```

## Funciones

| Función | Firma | Devuelve | Descripción |
| --- | --- | --- | --- |
| `qr.matriz` | `texto, [nivel = "M"], [opciones]` | lista | Matriz de módulos (`0`/`1`) sin margen, origen arriba-izquierda. |
| `qr.generar` | `texto, [nivel = "M"], [tamano = 256], [opciones]` | cadena | SVG canónico UTF-8 (`xmlns`, `viewBox`, `shape-rendering="crispEdges"`, `<path>` único). |
| `qr.guardarSvg` | `ruta, texto, [nivel = "M"], [tamano = 256], [opciones]` | lógico | Guarda el SVG con escritura atómica, UTF-8 sin BOM y saltos LF. |
| `qr.guardarPng` | `ruta, texto, [nivel = "M"], [escala = 8], [opciones]` | lógico | Guarda un PNG 8-bit puro (RGB o RGBA) con `ZLibStream` + CRC-32 manual. |
| `qr.dataUri` | `texto, [nivel = "M"], [tamano = 256], [opciones]` | cadena | `"data:image/svg+xml;base64,..."` del SVG generado. |
| `qr.consola` | `texto, [nivel = "M"], [invertido = falso], [margen = 2], [opciones]` | cadena | Medios bloques Unicode (`█`, `▀`, `▄`, espacio); fila impar tratada como clara; `"ansi": cierto` añade colores. |
| `qr.info` | `texto, [nivel = "M"], [opciones]` | diccionario | `version`, `modulos`, `nivel`, `modo`, `bytesUtf8`, `caracteres`, `mascara`, `eci`. |
| `qr.cabe` | `texto, [nivel = "M"], [opciones]` | lógico | Indica si el texto cabe en la versión 40; nunca lanza error por capacidad. |
| `qr.wifi` | `ssid, clave, [seguridad = "WPA"], [oculta = falso]` | cadena | Cadena `WIFI:T:...;S:...;P:...;H:...;;` con escapado de `\`, `;`, `,`, `"` y `:`. `seguridad`: `WPA`, `WEP` o `nopass`. |
| `qr.creditos` | — | cadena | Aviso de implementación, licencia MIT de referencia y marca registrada de DENSO WAVE. |

### Opciones comunes (`[opciones]`)

Diccionario opcional compartido por `matriz`, `generar`, `guardarSvg`, `guardarPng`, `dataUri`, `consola`, `info` y `cabe`. Las claves desconocidas producen error.

| Clave | Tipo | Defecto | Rango / valores | Descripción |
| --- | --- | --- | --- | --- |
| `margen` | entero | `4` (SVG/PNG), `2` (consola) | `0..100` | Módulos de margen claro (zona silenciosa). |
| `colorOscuro` | cadena | `#000000` | `#RGB`, `#RRGGBB`, `#RRGGBBAA` | Color de los módulos oscuros. |
| `colorClaro` | cadena | `#FFFFFF` | `#RGB`, `#RRGGBB`, `#RRGGBBAA` | Color de los módulos claros y del fondo. |
| `fondoTransparente` | lógico | `falso` | `cierto`/`falso` | Omite el fondo (SVG) o usa alfa 0 (PNG RGBA). |
| `titulo` | cadena | — | XML 1.0 válido | `<title>` accesible en el SVG; se rechazan caracteres de control no válidos. |
| `eci` | cadena o lógico | `"auto"` | `"auto"`, `cierto`, `falso` | ECI 26 (UTF-8). En `"auto"` se emite solo en modo byte con bytes no ASCII. |
| `versionMinima` | entero | — | `1..40` | Fuerza una versión mínima (la capacidad puede requerir una mayor). |
| `mascara` | entero | automática | `0..7` | Fuerza la máscara; si se omite se elige la de menor penalización (desempate: menor índice). |
| `elevarNivel` | lógico | `falso` | `cierto`/`falso` | Permite subir el nivel de corrección cuando el texto no cabe en el nivel pedido. |
| `forzarByte` | lógico | `falso` | `cierto`/`falso` | Fuerza el modo `byte` aunque el texto sea numérico o alfanumérico. |
| `ansi` | lógico | `falso` | solo `qr.consola` | Envuelve la salida en colores ANSI (`ESC[30;47m` … `ESC[0m`). |

- `tamano` (SVG) admite `1..16384` px; `escala` (PNG) admite `1..64` px por módulo.
- Los colores idénticos o con contraste WCAG relativo inferior a `3.0:1` se rechazan (salvo que el fondo sea transparente).
- El nivel de corrección **nunca** se eleva si `elevarNivel` es `falso` (comportamiento por defecto).
- ECI 26 consume 12 bits adicionales (cabecera de segmento + asignación), por lo que reduce ligeramente la capacidad en modo byte cuando se emite.

### Ejemplo de `qr.info`

```latino
info = qr.info("https://ejemplo.com/ñandú", "M")
# {
#   "version": 3, "modulos": 29, "nivel": "M", "modo": "byte",
#   "bytesUtf8": 27, "caracteres": 25, "mascara": 6, "eci": cierto
# }
```

## Arquitectura

```
src/Latino.Plugin.Qr/
├── QrPlugin.cs                 # 10 funciones [LatinoExtension]
└── Core/
    ├── QrEncoder.cs            # Modelo 2 v1–40, RS GF(256), máscaras y penalización exacta
    ├── QrSvgRenderer.cs        # SVG canónico
    ├── QrPngRenderer.cs        # PNG 8-bit con ZLibStream + CRC-32 manual
    ├── QrConsoleRenderer.cs    # Medios bloques Unicode + ANSI
    ├── QrValidation.cs         # Validación de argumentos, colores, contraste y XML 1.0
    └── EscrituraAtomica.cs     # Escritura atómica (temporal + reemplazo)
```

El arnés de pruebas (`tests/Latino.Plugin.Qr.Tests/`) incluye un **decodificador QR estricto** (solo BCL) que valida formato BCH, desenmascarado, desintercalado, síndromes Reed-Solomon, segmentos, ECI 26, terminador y relleno, y comprueba las **160 combinaciones versión 1–40 × nivel L/M/Q/H**, los límites exactos de capacidad de la especificación, los saltos de indicador de conteo `9→10` y `26→27`, los vectores de referencia de `tests/vectors/` y el round-trip completo SVG/PNG/consola. En CI (Linux) las muestras `.pbm` y `.png` exportadas se validan además con **`zbarimg`**.

## Licencia y atribución

- **Licencia:** MIT — Copyright (c) 2026 Franklin A. Lara P. (ver [`LICENSE`](LICENSE)).
- **Implementación propia** en C# puro, sin código de terceros enlazado; el algoritmo sigue la norma ISO/IEC 18004 y se contrastó con la biblioteca MIT **Nayuki QR Code generator** (ver [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt)).
- **"QR Code"** es una marca registrada de **DENSO WAVE INCORPORATED**.
