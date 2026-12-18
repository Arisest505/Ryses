# ORIGEN.md — Linaje técnico de Ryses

## 1. Identidad

Ryses es el nombre nuevo del proyecto que antes se denominó **LyXel** (antes *MobiladorSteX*). La interfaz y la marca son propias; el análisis técnico siguiente documenta de dónde viene la arquitectura y qué obligaciones legales tiene.

## 2. Fuentes analizadas

| Fuente | Ubicación | Uso en Ryses |
|---|---|---|
| Web original | `github.com/sudoNks/Lyxel` @ `b6c1ba8` | Referencia de análisis. **No se copiaron archivos.** |
| App instalada | `C:\Users\logan\AppData\Local\Programs\LyXel\` | Análisis forense y de arquitectura. No se redistribuye. |
| Motor Python | `bin\iphone\*.py` (5 archivos) | Referencia técnica. **No se incluye** en este repo (GPL-3.0). |

## 3. Arquitectura del sistema original (referencia)

```
LyXel.exe (.NET 8, WPF + Wpf.Ui, MVVM)
├─ Control: JSON por stdin/stdout (emitir / Entrada)
├─ Datos: TCP loopback, canales V/C/M/A
├─ Android: adb.exe + scrcpy.exe (Apache-2.0)
└─ iPhone: puente_iphone.py (GPL-3.0)
   ├─ pymobiledevice3 11.72.0 (GPL-3.0): lockdown, DDI, túnel RSD
   ├─ video_qt.py: protocolo QuickTime (qvh, MIT) reimplementado
   └─ winusb_qt.py: WinUSB vía ctypes + transferencia 0x52
```

## 4. Licencias que condicionan una versión propia

| Componente | Licencia | Consecuencia |
|---|---|---|
| `puente_iphone.py`, `video_iphone.py`, `video_qt.py`, `video_legado.py`, `winusb_qt.py` | **GPL-3.0** | Si se distribuyen, todo el producto debe publicarse bajo GPL-3.0 |
| `pymobiledevice3`, `ipsw-parser`, `opack2`, `pytun-pmd3`, paquetes `pmd-*` | **GPL-3.0** | Igual restricción |
| `pylzss` | LGPL-3.0-only | Enlace dinámico con condiciones |
| Protocolo `quicktime_video_hack` | MIT | Reutilizable citando copyright de Daniel Paulus |
| `scrcpy`, ADB | Apache-2.0 | Reutilizables con aviso |
| FFmpeg / SDL3 | LGPL / zlib | Reutilizables |
| Python 3.13, `pywin32` | PSF | Reutilizables |

### Vías posibles

1. **Abierta (GPL-3.0):** reutilizar el motor y publicar el código completo. Simple, pero obliga a liberar todo.
2. **Cerrada (clean-room):** no reutilizar los 5 `.py` ni `pymobiledevice3`; reimplementar con MIT/Apache/BSD. Más costosa.
3. **Ryses actual (elegida):** interfaces y documentación propias, sin motor incluido. Sin obligaciones GPL.

## 5. Hallazgo que motiva el rediseño (historial)

El 17/12/2026 se documentó un bucle de conexión/desconexión del iPhone:

- El modo **Legacy** enviaba `0x52` cada ~30 s (`winusb_qt.py:433`) sin WinUSB en MI_02.
- Cada envío reenumeraba el USB y bloqueaba `WUDFRd` → evento **10116/10120** del Visor de eventos.
- El bucle de reconexión no tenía backoff (`puente_iphone.py:962-981`).
- Al cambiar a modo **New** a las 19:15:36, la conexión quedó estable.

**Lección aplicada a Ryses:** cualquier implementación futura del motor debe incluir *circuit breaker*, backoff exponencial, un solo dueño del dispositivo y apagado ordenado (sin `os._exit`). Ver `ARQUITECTURA.md`.

## 6. Assets de identidad

| Asset | Origen | Uso |
|---|---|---|
| `assets/img/zorro-ryes.png` | Perfil Arisest505 (`zorro-avaricia.png`) | Logotipo / favicon |
| `assets/img/perfil-ryes.png` | Perfil Arisest505 (`personaje-tinta.png`) | Avatar de perfil |
| `assets/img/banner.svg` | Perfil Arisest505 | Banner heredado |

> Nota: el personaje disponible en disco es la versión manga en blanco y negro, coherente con la paleta negra/dorada de Ryses.

---

**Ryses · linaje documentado · 2026-12-17**
