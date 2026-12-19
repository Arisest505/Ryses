# EMPAQUETADO.md — De proyecto a aplicación instalable

Ryses ya es un ejecutable (`publicar/Ryses.exe`), pero **eso no es un instalador**. Esta guía explica cómo distribuirlo con seguridad y cómo implementar las actualizaciones.

## 1. Estado actual

```
Ryses.bat                 → lanza publicar\Ryses.exe
publicar\Ryses.exe        → app WPF (requiere .NET 10 runtime instalado)
publicar\*.dll            → dependencias
bin\scrcpy\               → video/audio/adb (propio)
engine\runtime\           → Python 3.13 + pymobiledevice3 (propio)
```

Eso funciona **si el usuario tiene .NET 10**. Para que cualquiera lo instale, hay que empaquetar.

## 2. Publicación self-contained (sin pedir .NET)

```powershell
cd src\Ryses.App
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o ..\..\publicar-self
```

Produce un `Ryses.exe` que arranca solo en Windows 10/11 x64. El runtime, scrcpy y Python **no** entran en el exe: se copian al lado (por eso `Rutas.Raiz` busca la carpeta con `engine\puente_iphone.py`).

## 3. Instalador (elige uno)

| Opción | Ventaja | Para |
|---|---|---|
| **Inno Setup** (recomendado) | Gratis, script simple, desinstalador incluido | Distribución clásica `.exe` |
| WiX Toolset | MSI, políticas de empresa | Corporativo |
| MSIX | Tienda Microsoft, actualizaciones automáticas | Store |
| `winget` | Repositorio de paquetes de Windows | Difusión amplia |

Ejemplo mínimo Inno Setup (`instalador.iss`):

```ini
[Setup]
AppName=Ryses
AppVersion=0.1.4
DefaultDirName={autopf}\Ryses
OutputBaseFilename=Ryses_Setup_v0.1.4
Compression=lzma2
SolidCompression=yes

[Files]
Source: "publicar-self\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "engine\*"; DestDir: "{app}\engine"; Flags: ignoreversion recursesubdirs
Source: "bin\*"; DestDir: "{app}\bin"; Flags: ignoreversion recursesubdirs
Source: "versiones.json"; DestDir: "{app}"

[Icons]
Name: "{autoprograms}\Ryses"; Filename: "{app}\Ryses.exe"
Name: "{autodesktop}\Ryses"; Filename: "{app}\Ryses.exe"
```

## 4. Seguridad (imprescindible antes de publicar)

1. **Firma de código**: compra un certificado OV/EV y firma `Ryses.exe` y el instalador con `signtool sign /fd SHA256 /f cert.pfx /p PASS`. Sin firma, Windows SmartScreen mostrará *"aplicación desconocida"* y algunos antivirus la bloquearán.
2. **HTTPS**: el buscador de actualizaciones usa `api.github.com` sobre TLS. No lo cambies a HTTP.
3. **Verificación del archivo**: publica `SHA256SUMS.txt` en el release. Antes de ejecutar el instalador descargado, compara el hash (o verifica la firma digital).
4. **Permisos mínimos**: Ryses no necesita administrador. El instalador sí (para escribir en Program Files); pide elevación solo ahí.
5. **No ejecutar en silencio**: `Actualizador` siempre pregunta `¿Descargar e instalar?` antes de abrir el `.exe`. Mantén ese comportamiento.
6. **GPL-3.0**: al distribuir el motor, publica el fuente y los avisos (`NOTICE.md`, `engine/LICENCIAS/`). Inclúyelos en el instalador.

## 5. Actualizaciones (ya implementado)

`Servicios/Actualizador.cs`:

- `BuscarAsync(version)`: llama a `https://api.github.com/repos/Arisest505/Ryses/releases/latest`, compara `tag_name` (`vX.Y.Z`) con la versión del ensamblado.
- Si no hay releases: *"Aún no hay versiones publicadas en GitHub."*
- Si ya estás al día: *"Ya tienes la versión más reciente (V X.Y.Z)."*
- Si hay una nueva: muestra el título y habilita **Instalar**.
- `DescargarAsync`: baja el primer asset `.exe` a `%TEMP%\Ryses\`, con progreso; luego `Process.Start` para que el usuario confirme el UAC.

La UI está en **Inicio** → tarjeta *Versión y actualizaciones*. Al pulsar la versión se va a **Información**, donde están la línea de tiempo, *Repositorio*, *Carpeta de datos*, rutas y licencias.

## 6. Flujo de release

1. Cambiar versión en `Ryses.App.csproj`.
2. Añadir entrada en `versiones.json` (ver `REGLAS_VERSIONADO.md`).
3. `dotnet publish -c Release -r win-x64 --self-contained true ...`.
4. Firmar exe e instalador.
5. `gh release create vX.Y.Z publicar-self/Ryses.exe Ryses_Setup_vX.Y.Z.exe --title "..." --notes "..."`.
6. La app detectará el release en el próximo **Buscar actualización**.

---

**Ryses · empaquetado · 2026-12-19**
