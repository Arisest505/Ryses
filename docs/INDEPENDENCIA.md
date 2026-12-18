# INDEPENDENCIA.md — Ryses funciona sin LyXel

## 1. Antes vs ahora

| Componente | Antes | Ahora |
|---|---|---|
| Python + `pymobiledevice3` | `LyXel\bin\iphone\python\` | **`Ryses\engine\runtime\python.exe`** |
| `scrcpy` (video + D3D11VA) | `LyXel\bin\scrcpy\x86_64\` | **`Ryses\bin\scrcpy\scrcpy.exe`** |
| `adb` (Android) | `LyXel\bin\adb\` | **`Ryses\bin\scrcpy\adb.exe`** y `Ryses\bin\adb\` |
| Logs del iPhone | `%LOCALAPPDATA%\LyXel\logs\iphone` | **`%LOCALAPPDATA%\Ryses\logs\iphone`** |
| Mapeos iPhone | `%LOCALAPPDATA%\LyXel\mapper_profiles_iphone` | **`%LOCALAPPDATA%\Ryses\mapper_profiles_iphone`** |
| Mapeo activo | `%LOCALAPPDATA%\LyXel\mapper_profile_iphone.json` | **`%LOCALAPPDATA%\Ryses\mapper_profile_iphone.json`** |

Las rutas de LyXel se conservan **solo como fallback de importación** (`Rutas.ArchivoMapeo`, `MapeoActivoLyxel`). Si LyXel se desinstala, Ryses sigue funcionando con sus propios archivos.

## 2. Verificación ejecutada (18/12/2026)

Con Ryses abierto, los procesos hijos son:

```
python.exe  → C:\Users\logan\Documents\Ryses\engine\runtime\python.exe
              -X utf8 -u "...\Ryses\engine\puente_iphone.py"

scrcpy.exe  → C:\Users\logan\Documents\Ryses\bin\scrcpy\scrcpy.exe
              --iphone-video=49353 --window-title="Ryses iPhone"
              --print-fps --iphone-audio --fullscreen
```

**Ninguna ruta apunta a `AppData\Local\Programs\LyXel`.**

## 3. Qué pasa si desinstalas LyXel

- ✅ Motor iPhone: funciona (runtime propio).
- ✅ Video HD y audio: funcionan (scrcpy propio).
- ✅ Android: funciona (adb propio).
- ✅ Mapeos y registros: están en `%LOCALAPPDATA%\Ryses`.
- ⚠️ Si tenías un mapeo guardado **solo** en LyXel y no se importó, se puede copiar manualmente desde `%LOCALAPPDATA%\LyXel\mapper_profiles_iphone` a `%LOCALAPPDATA%\Ryses\mapper_profiles_iphone`.

## 4. Tamaño añadido

| Directorio | Archivos | Tamaño |
|---|---:|---:|
| `engine/runtime/` | 10 723 | 132,6 MB |
| `bin/scrcpy/` + `bin/adb/` | 23 | ~26 MB |

## 5. Licencias incluidas

- Python 3.13.17 · PSF → `engine/LICENCIAS/Python-LICENSE.txt`
- `pymobiledevice3` y dependencias · GPL-3.0 / MIT / Apache → `engine/LICENCIAS/PAQUETES.txt` y `engine/requirements.txt`
- scrcpy 5.1 modificado · Apache-2.0 → `bin/scrcpy/LICENSE.txt`, `bin/scrcpy/MODIFICACIONES.txt`
- FFmpeg · LGPL-2.1 → `Licencias/LGPL-2.1.txt` (si aplica en el repo)
- SDL3 · zlib → `Licencias/TERCEROS.txt` (si aplica en el repo)

---

**Ryses · independencia completa · 2026-12-18**
