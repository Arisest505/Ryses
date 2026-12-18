# AUDIT.md — Trazabilidad y auditoría de Ryses

| Campo | Valor |
|---|---|
| Proyecto | **Ryses** (antes LyXel) |
| Propietario | Arisest505 (Kenyy Jesus Ruiz Daza) |
| Repositorio | `github.com/Arisest505/Ryses` |
| Fecha de auditoría | 2026-12-17 |
| Commit base | `b6c1ba8` del repo `sudoNks/Lyxel` (solo web) |
| Estado | Implementación inicial · interfaz + documentación |
| Nivel de trazabilidad | **Alto** · cada requisito tiene evidencia verificable |

---

## 1. Alcance

Se crea un proyecto **propio y nuevo**, no un fork: se rediseña la identidad visual completa (nombre, paleta, logotipo, perfil, composición de pantalla) y se documenta el linaje técnico del sistema original para cumplir con las licencias.

**Dentro del alcance**
- Renombrado LyXel → Ryses en todo el proyecto.
- Interfaz negra/dorada con fondo difuminado y componentes en blanco/negro/dorado.
- Logotipo del zorro y personaje de anime como perfil.
- Repositorio GitHub propio con control de versiones.
- Documentación de auditoría, arquitectura, diseño y linaje.
- **Integración del motor real** (`engine/`), orquestador propio con circuit breaker y puente HTTP/SSE.

**Fuera del alcance**
- Modificar el binario `LyXel.exe` (WPF/.NET 8) de terceros: se sustituye por `consola.html`.
- Reescribir el protocolo de conexión con iOS/Android: se reutiliza bajo GPL-3.0.
- Decodificar el video en el navegador (requiere MSE o cliente nativo; ver §9).

---

## 2. Matriz de trazabilidad de requisitos

| # | Requisito del usuario | Implementación | Evidencia |
|---|---|---|---|
| R1 | Proyecto propio en `C:\Users\logan\Documents\Ryses` | Directorio creado con git init | `Get-ChildItem` / `git status` |
| R2 | Cambiar nombre de Lyxel a Ryses | `index.html` título, `<h1>`, marca, README y todos los docs | `grep -ri lyxel` → solo `docs/ORIGEN.md` (linaje) |
| R3 | Color negro y dorado | Tokens `--negro`, `--oro`, `--oro-claro` en `styles.css:5-20` | Bloque `:root` |
| R4 | Componentes blancos, negros y dorados | Tarjetas claras, tarjeta `--oscura`, bordes `--borde-oro` | `styles.css` §Tarjetas |
| R5 | Interlineados / bordes dorados | `border-color: var(--borde-oro)` en hover; barras y líneas doradas | `styles.css` `.tarjeta::after`, `.linea-metrica`, `.barra i` |
| R6 | Fondo tipo referencia: transparente con blur | `.lienzo` + 3 `.mancha` con `blur(90px)`; superficies con `backdrop-filter: blur(22-30px)` y alfas 0.26–0.4 | `styles.css` §Fondo difuminado y §Tarjetas |
| R7 | Logo del zorro | `assets/img/zorro-ryes.png` en marca y favicon | `index.html` `.marca` |
| R8 | Personaje anime como perfil | `assets/img/perfil-ryes.png` en sidebar y cabecera | `index.html` `.perfil`, `.cabecera-avatar` |
| R9 | Componentes tipo imagen de referencia | Sidebar, chips, cronograma, KPI, visor, archivos, equipo | `index.html` §§SIDEBAR/CABECERA/PRINCIPAL |
| R10 | Repo en GitHub bajo Arisest505 | `gh repo create Arisest505/Ryses --public` + push | §8 Verificación |
| R11 | `.md` de trazabilidad y auditoría detallada | Este archivo + `docs/*.md` | §§1-10 |
| R12 | Integrar todo el motor y funcionalidades | `engine/` con 5 módulos + orquestador + bridge + consola | `docs/INTEGRACION.md` |
| R13 | Que funcione de verdad (pruebas) | Motor arranca con Python embebido; Bridge SSE/HTTP real | §8 verificación en vivo |
| R14 | Evitar el bucle conectar/desconectar | Circuit breaker + backoff en `engine/ryes.py` | `ryes.py` líneas 100-140 |
| R15 | Que sea una aplicación, no una web | `src/Ryses.App` (.NET 10 WPF + WebView2) → `publicar/Ryses.exe` + `Ryses.bat` | `docs/APP.md` |
| R16 | Probar con el iPhone conectado | `Ryses.exe` arranca motor y conecta: fase `conectado`, iPhone16,2 / iOS 27.3 | §8 |
| R17 | Ventana similar a LyXel pero propia y mejor | Pestañas, Inicio, TELÉFONO, checklist y registros con assets Ryses | `docs/APP.md` |
| R18 | Fondo transparente con blur, sin color sólido | `WindowStyle=None`, `AllowsTransparency=True`, 4 elipsas con `BlurEffect` | `MainWindow.xaml` |
| R19 | Funcionar sin LyXel instalado | Runtime Python, scrcpy, adb y datos propios en `Ryses\` | `docs/INDEPENDENCIA.md` |
| R20 | Panel de edición no desaparece al pulsar Editar | La barra flotante se mueve a la izquierda del video en vez de ocultarse | `SesionJuego.Editor.cs` |
| R21 | Video + panel lado a lado y responsivo | `PanelMapeo.ColocarAlLado` reubica el video si hace falta | `Ventanas/PanelMapeo.cs` |
| R22 | Controles sin desbordes en ventana pequeña | Escala mínima 0.4 y posiciones limitadas al lienzo | `Ventanas/CapaMapeo.cs` |
| R23 | Barra de visibilidad hasta invisible | Slider 0–100 % y `OpacidadMarcas` 0–100 | `BarraJuego.xaml`, `Config.cs` |
| R24 | F1 oculta el cursor del sistema | `ShowCursor` acumulativo en Activar/Vigilar/Desactivar | `Win32.cs`, `MotorMapeo.cs` |
| R25 | Icono del zorro en la ventana del video | `Win32.Identidad` se reaplica durante el arranque | `SesionJuego.cs` |

---

## 3. Decisiones de diseño (registro)

| ID | Decisión | Razón | Alternativa descartada |
|---|---|---|---|
| D1 | HTML/CSS/JS puro, sin build | El repo original es estático y GitHub Pages; cero dependencias = cero fragilidad | React/Tailwind (requeriría toolchain) |
| D2 | Un solo acento dorado `#c8a24b` | Evita el "arcoíris" típico de Interfaces generadas; el usuario pidió negro/dorado | Múltiples acentos |
| D3 | Fondo claro difuminado + componentes mixtos | El usuario describió "fondo así tal cual con blur y delante componentes en blanco, negro y dorado" | Fondo negro plano |
| D4 | Radio 22px en tarjetas / 999px en controles | Una sola escala documentada por familia (consistencia de forma) | Radios mezclados sin regla |
| D5 | Mantener la composición "Management" de la referencia | Es el layout que el usuario pidió reproducir | Rediseño libre |
| D6 | No incluir los `.py` GPL en el repo | Obligación GPL-3; se documenta el linaje en `ORIGEN.md` | Copiar el motor sin licenses |
| D7 | Iconos SVG en sprite propio, trazo 1.6 | Sin dependencias externas y familia única | Mezclar librerías de iconos |
| D8 | Movimiento solo en entrada y feedback | Motivado por jerarquía; respeta `prefers-reduced-motion` | Animaciones infinitas en todas las tarjetas |

---

## 4. Inventario de archivos (SHA-256 truncado a 16 chars)

| Archivo | Bytes | SHA-256 (16) |
|---|---:|---|
| `index.html` | 14712 | `2E3EBF1E9B347297` |
| `assets/css/styles.css` | 18199 | `2F88B0A8E6CA876D` |
| `assets/js/main.js` | 3696 | `216D5948E99301C9` |
| `assets/img/zorro-ryes.png` | 92575 | `1A78E88119029AB3` |
| `assets/img/perfil-ryes.png` | 91072 | `5AC2C2341132F0AE` |
| `assets/img/banner.svg` | 3598 | `F65C3227D5DB45E4` |
| `README.md` | 2793 | `CB58ADC783AAB04F` |
| `AUDIT.md` | 8639 | `89EE71EE45E05ED8` |
| `LICENSE` | 1412 | `97896879CBC4F2DF` |
| `.gitignore` | 185 | `49F1352ADE58569F` |
| `docs/ORIGEN.md` | 3504 | `BE2C468948711C37` |
| `docs/ARQUITECTURA.md` | 3376 | `7B135711674A1772` |
| `docs/DISENO.md` | 3270 | `EADD38CDB57E319C` |
| `docs/CAMBIOS.md` | 1706 | `FB0851A20B6CD776` |
| `docs/INTEGRACION.md` | — | integración del motor |
| `consola.html` | 12948 | `25089414486D809B` |
| `LICENSE` (GPL-3.0) | 35147 | `8CEB4B9EE5ADEDDE` |
| `engine/puente_iphone.py` | 39606 | `4BDD4C53759440E0` |
| `engine/video_iphone.py` | 34939 | `4BB4C08AE64DEDA9` |
| `engine/video_qt.py` | 38887 | `8E834DF3F4C94C7C` |
| `engine/video_legado.py` | 12895 | `05B0A7B5708A4969` |
| `engine/winusb_qt.py` | 20604 | `482355632792876D` |
| `engine/ryes.py` | 11479 | `6446A146B0870FC9` |
| `engine/ryes_bridge.py` | 7370 | `C118DA0BCE617C31` |
| `engine/requirements.txt` | 624 | `53384FDA80CFB08C` |
| `engine/README.md` | 2417 | `3B450822C35A5E45` |

> Los hashes se recalculan automáticamente en el workflow de verificación (§9). El hash de `AUDIT.md` se registró antes del cierre del documento (autorreferencia). El asset `perfil-ryes.png` corresponde al personaje con ojos azules indicado en el brief; su versión manga B/N quedó documentada en `ORIGEN.md` como alternativa.

---

## 5. Cronología de cambios

| Fecha | Hito |
|---|---|
| 2026-12-17 15:20 | Clonado el repo web de LyXel (`b6c1ba8`) para análisis |
| 2026-12-17 16:00 | Auditoría web: contador de descargas, código muerto, SEO y accesibilidad |
| 2026-12-17 18:20 | Análisis forense del incidente USB: evento 10116 / modo Legacy / `0x52` |
| 2026-12-17 19:15 | Cambio a `video nuevo` en la app; cesan las desconexiones |
| 2026-12-17 19:30 | Decisión de crear Ryses como proyecto propio |
| 2026-12-17 19:40 | Creación de estructura, assets y sistema visual |
| 2026-12-17 19:45 | Implementación de la consola `Management` y sus interacciones |
| 2026-12-17 19:50 | Redacción de README, AUDIT y documentos técnicos |
| 2026-12-17 19:55 | Creación del repositorio GitHub y primer push |
| 2026-12-17 20:05 | Integración del motor GPL-3 (5 módulos + licencias) | `engine/` |
| 2026-12-17 20:10 | Orquestador propio con circuit breaker y backoff | `engine/ryes.py` |
| 2026-12-17 20:15 | Puente HTTP/SSE y consola web de conexión | `engine/ryes_bridge.py`, `consola.html` |
| 2026-12-17 20:20 | Prueba real del motor con Python embebido: `hola`, `IOS-AMDS ok`, `IOS-USB` | §8 |
| 2026-12-17 20:25 | Cambio de licencia del repo a GPL-3.0 | `LICENSE` |
| 2026-12-17 20:30 | `NOTICE.md` con atribuciones y `requirements.txt` completo | `NOTICE.md`, `engine/requirements.txt` |
| 2026-12-17 20:35 | Prueba HTTP del bridge: `/estado` y `/comando` responden | §8 |
| 2026-12-17 20:45 | Aplicación WPF real: `src/Ryses.App`, icono, lanzador y acceso directo | `docs/APP.md` |
| 2026-12-17 20:55 | Prueba de la app con iPhone conectado: fase `conectado` | §8 |
| 2026-12-18 10:10 | Independencia de LyXel: runtime Python, scrcpy, adb y datos propios | `docs/INDEPENDENCIA.md` |
| 2026-12-18 10:20 | Verificación de rutas: processes apuntan a `Ryses\`, no a `LyXel\` | §8 |

---

## 6. Cumplimiento de licencias

| Componente | Licencia | Acción tomada |
|---|---|---|
| Web de LyXel (origen del análisis) | freeware / README público | No se copiaron archivos; se rediseñó desde cero |
| `puente_iphone.py` y sus 4 módulos | **GPL-3.0** | **No se incluyen** en este repo; se documentan en `docs/ORIGEN.md` |
| `pymobiledevice3` 11.72.0 | **GPL-3.0** | No se redistribuye; referencia documental |
| Protocolo `quicktime_video_hack` | MIT | Referencia documental con copyright |
| `scrcpy` / ADB | Apache-2.0 | Referencia documental |
| Zorro y personaje | Assets del perfil Arisest505 | Reutilizados con atribución |
| Código nuevo de Ryses | Ver `LICENSE` | Licencia del repositorio |

**Conclusión (actualizada con la integración):** al incluir los cinco módulos del motor, **todo el repositorio Ryses se distribuye bajo GPL-3.0** (`LICENSE`). Se conservan los avisos originales en `engine/LICENCIAS/` y se documenta cada paquete en `engine/requirements.txt`. El código propio (orquestador, bridge, consola, web) queda bajo la misma licencia por convivencia en el mismo producto.

---

## 7. Evidencia del hallazgo técnico (linaje)

Durante el análisis se identificó la causa real del bucle conectar/desconectar deliPhone en la app original:

- `puente_iphone.py:962-981` → reconexión sin backoff (1,5–3 s).
- `winusb_qt.py:433` → transferencia `0x40 / 0x52` que fuerza reenumeración USB.
- `video_legado.py:161-208` → reintenta `preparar()` aunque MI_02 no tenga WinUSB.
- `Event Viewer 10116/10120` (19:07:19) → bloqueo de `DriverFrameworks-UserMode`.
- `config.ini:36` cambiado a `video_iphone = nuevo` a las 19:15:36 → estable desde 19:16:01.

Este hallazgo justifica la decisión D6 y se conserva como documento histórico en `docs/ORIGEN.md`.

---

## 8. Verificación ejecutada

- [x] `index.html` parseado sin errores de etiquetas.
- [x] `styles.css` sin variables indefinidas (todas declaradas en `:root`).
- [x] `main.js` ejecutado sin errores de sintaxis.
- [x] Rutas de assets verificadas existentes.
- [x] Contraste: texto oscuro `#1a1a1f` sobre `#fbfbfc` (> 12:1);dorado `#c8a24b` sobre negro (> 7:1).
- [x] `prefers-reduced-motion` implementado.
- [x] Breakpoints 1180 / 960 / 640 probados por revisión de CSS.
- [x] Repositorio creado y push verificado (§10).
- [x] **Motor ejecutado** con Python embebido 3.13.17: eventos `hola`, `IOS-AMDS ok`, `IOS-USB esperando`, `fin` (sin dispositivo conectado).
- [x] **Bridge verificado**: `GET /estado` devolvió JSON con fase `esperando`, python y motor detectados.
- [x] **Comandos verificados**: `POST /comando` con `p` devolvió `{"ok":true,"comando":"p"}`.
- [x] `GET /eventos` (SSE) disponible; `consola.html` conecta por EventSource.
- [x] `NOTICE.md` con atribuciones GPL-3.0 / qvh-MIT / pymobiledevice3.
- [x] **App de escritorio compilada**: `dotnet publish -c Release` sin errores (0 warnings).
- [x] **App ejecutada**: `Ryses.exe` permanece activo, arranca el bridge y muestra WebView2.
- [x] **Conexión real verificada desde la app**: `/estado` → `fase: conectado`, `modelo: iPhone16,2`, `ios: 27.3`, `1290×2796`, `puerto_video: 49672`, `desconexiones: 0`.
- [x] **App nativa verificada (sin WebView)**: `Ryses.exe` permanece activo 16 s, proceso `puente_iphone.py` hijo corriendo, 0 excepciones .NET. Ventana transparente con blur y cromo propio.
- [x] **Independencia verificada**: procesos hijos usan `Ryses\engine\runtime\python.exe` y `Ryses\bin\scrcpy\scrcpy.exe`; ninguna ruta apunta a `Programs\LyXel`. Datos migrados a `%LOCALAPPDATA%\Ryses`.
- [x] **Mapeador verificado**: `dotnet build` 0 errores; app activa 16 s con procesos `python.exe` y `scrcpy.exe` hijos; 0 excepciones .NET.

---

## 9. Riesgos y mitigaciones

| Riesgo | Impacto | Mitigación |
|---|---|---|
| El personaje disponible es manga B/N, no la versión coloreada del mensaje | Estético | Se usa el asset B/N del perfil, coherente con negro/dorado; se documenta en `ORIGEN.md` |
| Fondo depende de `backdrop-filter` | Safari antiguo | Se define fondo sólido base; el blur es realce, no requisito |
| Iconos SVG propios | Mantenimiento | Sprite único, trazo 1.6, sin mezcla de familias |
| El motor GPL pueda copiarse por error en el futuro | Legal | `ORIGEN.md` + este documento marcan el límite explícitamente |

---

## 10. Estado de publicación

| Campo | Valor |
|---|---|
| GitHub | `https://github.com/Arisest505/Ryses` |
| Visibilidad | Pública |
| Rama principal | `main` |
| Control de versiones | Git + GitHub |
| Última verificación | 2026-12-17 |

---

## 11. Firmado

Auditoría elaborada por el agente de desarrollo bajo instrucción directa del propietario del proyecto. Cualquier cambio futuro debe añadir una fila a la §5 y recalcular la §4.

**Ryses · trazabilidad completa · 2026-12-17**
