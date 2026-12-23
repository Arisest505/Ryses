# Android en Ryses

Desde 0.2.9 el selector de Inicio alterna iPhone y Android desde Windows. Android usa ADB para detección, USB, Wi-Fi y resolución; scrcpy para video, audio y control directo. El mapeador usa una segunda sesión de scrcpy exclusivamente de control, con coordenadas de la pantalla real y perfiles separados. Si el canal no abre, permanece el control directo. OTG y pantalla virtual no admiten este canal. Se requiere validar con equipos físicos, rotación, multitáctil, Wi-Fi y recuperación de desconexión antes de declarar paridad completa.


## Diseño previo de referencia

# ANDROID.md — Guía para construir la parte de Android

Esta guía es para quien va a implementar Android en Ryses. Hoy Ryses funciona **solo con iPhone**: la parte de Android existe a medias en el código y está apagada. Aquí está cómo funciona el lado del iPhone, qué ya hay hecho para Android y qué falta.

---

## 1. Qué es Ryses (resumen)

- App de escritorio **Windows**, **.NET 10 + WPF**, en `src/Ryses.App`. No se instala nada en el teléfono.
- Muestra la pantalla del teléfono en una ventana de **scrcpy** (`bin/scrcpy/scrcpy.exe`, versión 5.1 modificada) y la controla con teclado y mouse mediante un **mapeador** (perfiles de teclas sobre la imagen).
- Diseño obligatorio: fondo blur transparente, negro/blanco con un único acento dorado (`#c8a24b`), iconos con borde dorado sobre círculo negro, **nada con forma de pastilla**, todo componente interactivo animado. Ver `docs/DISENO.md`.

## 2. Cómo compilar

```powershell
# Windows
dotnet publish src/Ryses.App -c Release -r win-x64 --self-contained false -o publicar
```

En Linux/macOS también compila añadiendo `-p:EnableWindowsTargeting=true` (no se puede ejecutar, solo compilar). Se abre con `Ryses.bat` (instala `publicar\Ryses.*.nuevo` si existen y arranca `publicar\Ryses.exe`).

## 3. Mapa del código

| Archivo | Qué hace |
|---|---|
| `Controlador.cs` | Estado global de la app (MVVM simple). Arranca motor, sesión de juego, perfiles, Android. **Aquí está el interruptor**: `Config.Plataforma = "iphone";` en el constructor. |
| `Modelo/Config.cs` | Ajustes globales (`Plataforma`, `Serial`, `WifiIp`, `WifiPuerto`, `Otg`, mapeo activo, marcas, fondo…). Se guarda en `%LOCALAPPDATA%\Ryses\config.json`. |
| `Modelo/Perfil.cs` | Perfil de sesión: fps, bitrate, tamaño máx., códecs, audio, pantalla completa, pantalla virtual, etc. |
| `Modelo/PerfilMapeo.cs` | Perfil del mapeador (JSON v2, ver §6). Común a iPhone y Android. |
| `Servicios/Rutas.cs` | Busca `engine/`, Python, `bin/scrcpy/scrcpy.exe` y `adb.exe`. Carpetas de datos en `%LOCALAPPDATA%\Ryses`. `CarpetaMapeadorAndroid` ya existe (`mapper_profiles`). |
| `Servicios/Android.cs` | **Base de Android ya escrita**: `adb devices`, Wi‑Fi (`tcpip`/`connect`), resolución y DPI (`wm size/density`), batería, velocidad de cursor, lista de codificadores, arranque/parada de scrcpy con los argumentos del `Perfil`. |
| `Servicios/MotorIphone.cs` | Lanza `engine/puente_iphone.py` y traduce sus eventos JSON (stdout) a estado de la app. |
| `Servicios/Transmision.cs` | Abre la ventana de video del iPhone: `scrcpy.exe --iphone-video=PUERTO [--iphone-audio] --window-title="Ryses iPhone"`. |
| `Servicios/SesionJuego*.cs` | La "ventana de juego": sigue a la ventana de scrcpy, coloca la barra dorada (`Ventanas/BarraJuego`), la capa de marcas (`Ventanas/CapaMapeo`), el editor (`Ventanas/EditorMapeo` + `Ventanas/PanelMapeo`) y el motor de mapeo. Detecta orientación. |
| `Servicios/MotorMapeo.cs` | Ganchos globales de teclado y mouse (LL hooks). Convierte teclas en toques usando el `PerfilMapeo`. F1 activa/desactiva, Esc/Alt liberan el cursor. **No sabe nada del teléfono**: solo llama a `CanalMapeador.Tocar(...)`. |
| `Servicios/CanalMapeador.cs` | Envía los toques (mensajes inject‑touch de 32 bytes) por TCP. |
| `Servicios/ImportadorMapeo.cs` | Importa `.cfg` de BlueStacks (que ya son de Android) y `.json` de Ryses. |
| `Vistas/*` | Secciones de la ventana principal. `PantallaVista` y `ConexionVista` son de Android y **están fuera del menú** (ver `MainWindow.xaml.cs`, diccionario de vistas). |

## 4. Cómo funciona el iPhone (para copiar la idea)

```
Ryses.exe ──stdin/stdout JSON──> engine/puente_iphone.py (pymobiledevice3)
    │                                   │
    │                                   └─ escucha en 127.0.0.1:PUERTO
    │                                      1er byte de cada conexión = canal:
    │                                        'V' video H.264   'A' audio
    │                                        'C' control scrcpy 'M' mapeador
    ├─ scrcpy.exe --iphone-video=PUERTO  (canales V, A, C)
    └─ CanalMapeador  (canal M → responde 0x00 y recibe toques de 32 bytes)
```

Eventos del puente (una línea JSON por evento, campo `e`): `listo {ancho, alto, grados, …}`, `video {puerto}`, `orientacion {grados}` (0, 90, -90, 180, 270), más pasos `IOS-*` de diagnóstico. El puente se deja **precalentado** al abrir Ryses (`Config.ConectarAlAbrir`) para que la imagen salga en ~1 s.

## 5. Cómo debería funcionar Android

Android no necesita puente propio: **scrcpy ya habla con el teléfono por adb**. El plan recomendado:

1. **Video**: `Android.IniciarScrcpy(perfil, config)` ya lanza scrcpy con los argumentos del perfil. Añadir `--window-title="Ryses Android"` y reutilizar `SesionJuego` para seguir esa ventana (hoy busca la de `Transmision.Titulo`). Lo ideal es extraer una interfaz común, por ejemplo:

   ```csharp
   public interface ITransmision
   {
       bool Abierta { get; }
       IntPtr Ventana { get; }          // hwnd de scrcpy
       int Grados { get; }              // orientación actual
       event Action<int>? Orientacion;
       void Cerrar();
   }
   ```
   y que `Transmision` (iPhone) y una nueva `TransmisionAndroid` la implementen.

2. **Toques del mapeador**: en iPhone van por el canal `M` del puente. En Android hay dos caminos:
   - **Recomendado**: usar el socket de control de scrcpy. Los mensajes de control de scrcpy usan **el mismo formato inject‑touch de 32 bytes** que ya construye `CanalMapeador.Tocar`, así que `MotorMapeo` no cambia: solo hay que crear un canal que se conecte al control de Android (vía `adb forward`). En `bin/scrcpy` hay un `scrcpy-server-mapeador` (servidor modificado pensado para esto); **hay que verificar** qué canales y qué escala acepta antes de depender de él. Si no sirve, usar el `scrcpy-server` oficial con su socket de control.
   - Alternativa simple (más latencia): `adb shell input tap/swipe`. Sirve para probar, no para jugar.

3. **Orientación**: leer `adb shell dumpsys input | findstr SurfaceOrientation` o `dumpsys display`, o deducirla del tamaño de la ventana de scrcpy (ya hay heurística en `SesionJuego.ZonaImagen`).

4. **Interfaz**: volver a poner en el menú `PantallaVista` y `ConexionVista`, y un selector de plataforma en Inicio. Quitar la línea `Config.Plataforma = "iphone";` del constructor de `Controlador` cuando esté listo. `Controlador.EsIphone` ya se usa en varias partes para ramificar (FPS, capturas, botones del teléfono con `input keyevent`).

5. **Perfiles de mapeo**: guardarlos en `Rutas.CarpetaMapeadorAndroid` con el mismo formato JSON (§6). El importador de BlueStacks sirve tal cual, porque BlueStacks ya es Android.

### Formato inject‑touch (32 bytes, big‑endian)

| Offset | Tamaño | Campo |
|---|---|---|
| 0 | 1 | tipo = `2` (INJECT_TOUCH_EVENT) |
| 1 | 1 | acción: 0 bajar, 1 subir, 2 mover |
| 2 | 8 | id de puntero (uno distinto por tecla/dedo) |
| 10 | 4 | x (0…10000, normalizado sobre la imagen) |
| 14 | 4 | y (0…10000) |
| 18 | 2 | ancho de referencia = 10000 |
| 20 | 2 | alto de referencia = 10000 |
| 22 | 2 | presión (0xFFFF al tocar, 0 al soltar) |
| 24 | 8 | botones (0) |

> Ojo: el puente de iPhone acepta la escala fija 10000. El scrcpy oficial espera x/y en **píxeles** junto con el tamaño de pantalla actual (y descarta el toque si ese tamaño no coincide). Si se usa el servidor oficial, convertir con el tamaño real (`wm size`) teniendo en cuenta la rotación.

## 6. Perfil de mapeo (JSON v2)

Coordenadas normalizadas 0–1 sobre la imagen. Se guardan en `%LOCALAPPDATA%\Ryses\mapeos\<nombre>.json`.

```json
{
  "name": "Mi juego",
  "toggle_key": "F1",
  "exit_key": "Escape",
  "joystick": { "cx": 0.17, "cy": 0.75, "radius": 0.08,
                "keys": { "W": [0, -1], "S": [0, 1], "A": [-1, 0], "D": [1, 0] } },
  "camera":   { "cx": 0.6, "cy": 0.5, "sensitivity_x": 0.66, "sensitivity_y": 0.46,
                "free_mouse_key": "Alt", "zone_size": 0.18 },
  "buttons":  [ { "key": "Space", "x": 0.9, "y": 0.8, "label": "Saltar", "mode": "tap", "size": 30 } ],
  "ryses_vertical": { "joystick": {}, "camera": {}, "buttons": [] }
}
```

Los nombres exactos de los campos están en `Modelo/PerfilMapeo.cs` (es la fuente de verdad). Los campos desconocidos se conservan al guardar (`[JsonExtensionData]`).

## 7. Lista de tareas sugerida

- [ ] Interfaz `ITransmision` y `TransmisionAndroid` (scrcpy con `--window-title="Ryses Android"`).
- [ ] `SesionJuego` trabajando con `ITransmision` en vez de `Transmision`.
- [ ] Canal de toques para Android (`adb forward` + `scrcpy-server-mapeador`) reutilizando `CanalMapeador`.
- [ ] Orientación en Android.
- [ ] Volver a mostrar `PantallaVista` y `ConexionVista`; selector de plataforma.
- [ ] Probar con USB y con Wi‑Fi (`Android.ConectarWifiAsync`).
- [ ] Mantener el diseño (ver §1 y `docs/DISENO.md`).

## 8. Ramas y entregas

Trabaja en una rama `android/...` y abre un pull request contra `main`. No subas `bin/obj`, `registros/` ni logs (ya están en `.gitignore`).
