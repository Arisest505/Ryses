# OBSERVACIONES.md — Auditoría, análisis y decisiones del propietario

| Campo | Valor |
|---|---|
| Proyecto | **Ryses V 0.2.4** |
| Fecha | 2026-12-20 |
| Alcance | Revisión estática y dinámica de código, docs, licencias, flujo de conexión, actualizaciones y seguridad |
| Estado del análisis | ** Solo lectura** (original), más un ajuste de rutas pedido por el propietario al cierre (ver §8) |
| Metodología | Lectura de 66 archivos fuente, logs de Windows, logs del puente, pruebas controladas del motor y entrevista con el propietario |

> Nota: `git status` muestra `publicar/Ryses.dll` y `publicar/Ryses.exe` modificados por una publicación previa a esta revisión. **El análisis fue en solo lectura; el único cambio de código posterior es el de rutas de §8.**

---

## 1. Resumen ejecutivo

Ryses tiene una arquitectura **sana y bien separada**: la UI WPF no conoce USB, el motor Python es dueño del dispositivo, el video corre en `scrcpy` aparte y el mapeador usa su propio canal TCP. La firma de licencias Plus es criptográficamente correcta.

Pero hay **tres frentes abiertos** y uno de ellos es ahora **crítico por decisión de negocio**:

1. **Ciclo de vida del driver Apple**: quitar los filtros UMDF rompió la detección del iPhone. El propietario quiere que el botón existente **Preparar esta PC** sea la puerta de entrada a Legacy.
2. **Confidencialidad vs GPL-3**: el propietario quiere que la gente **use** el software, **pague por beneficios** (Legacy) y **no pueda ver/modificar** el código ni las rutas. Hoy `LICENSE` es GPL-3, que **da exactamente el derecho contrario**. Esto es una contradicción legal de fondo, no un detalle documental.
3. **Actualizaciones**: se decidió conservar el respaldo **hasta la siguiente actualización** para poder volver atrás. Hoy se borra a los 20 s.
4. **Calidad/documentación**: docs desactualizados, cero tests, apagado abrupto del motor y latencia fija de toques.

---

## 2. Decisiones confirmadas por el propietario

Estas respuestas **sobreescriben** mis observaciones anteriores y deben guiar cualquier cambio futuro.

### D1 — Plus vencido + Legacy seleccionado en iOS 27+
**Decisión: cambiar a Main.**

`Controlador.RevisarIos()` (`Controlador.cs:566-568`) ya lo hace. **No es un bug**. Mi objeción anterior quedó invalidada.

- Regla correcta: el modo se respeta **mientras la licencia lo permita**.
- Si Plus no está activo en iOS 27+, Legacy no es elegible y Ryses pasa a Main.
- Mejora pendiente: **avisar explícitamente** antes/después del cambio, para que no parezca un fallo.

### D2 — Filtros UMDF y preparación de Legacy
**Decisión del propietario:** existe el botón **Preparar esta PC**; debe usarse al entrar en modo Legacy (o un botón equivalente que cumpla esa función). No se quiere una magia silenciosa.

Flujo deseado:

```
Usuario elige Legacy
   ├─ ¿PC preparada? → no → mostrar/requerir "Preparar esta PC"
   ├─ Preparar → WinUSB en QT/fotos + filtros ajustados SOLO para Legacy
   ├─ Sesión Legacy → no reiniciar USB, no tocar filtros de Apple
   └─ Salir de Legacy → restaurar filtros Apple automáticamente + botón "Restaurar Apple" disponible
```

Hoy: `RysesDriver.Preparar()` quita filtros **en cada llamada y no los devuelve**; `Quitar()` elimina **todas** las interfaces WINUSB (incluida la de Apple); `RestaurarApple()` reinserta filtros pero **no saca el iPhone de QuickTime**. Por eso la app de Apple dejó de ver el teléfono.

### D3 — Respaldo de actualizaciones
**Decisión del propietario:** mantener el respaldo **hasta que haya otra actualización**, para poder regresar a la versión anterior si la nueva no gusta.

Hoy `MainWindow.xaml.cs:129` borra `%TEMP%\Ryses\respaldo-*` a los 20 s (`Actualizador.LimpiarTemporales`, `Actualizador.cs:199`). Hay que cambiar la política: conservar **el último respaldo**, borrar solo el anterior cuando se instale una versión nueva, y exponer una acción de **"Volver a la versión anterior"**.

Política de huella SHA-256: **quedó abierta** (el propietario respondió solo a la parte del respaldo). Recomendación: exigirla siempre; documentada como pendiente en §8.

### D4 — Licencias, negocio y confidencialidad
**Decisión del propietario (parafraseada):**
- Que la gente **use** el software está bien.
- Él **debe ganar beneficio** con algunas cosas; **Legacy es mejor y de ahí saca algo de beneficio**.
- **No quiere mostrar código, rutas ni licencias** al usuario final, por confidencialidad y para evitar queOthers tomen/modifiquen lo que él construyó.

Implicación sincera: **el modelo actual no cumple esto.**

- `LICENSE` es **GPL-3.0**: autoriza a cualquiera a leer, modificar y redistribuir el código.
- El repo es **público**: `https://github.com/Arisest505/Ryses`.
- `engine/runtime/Lib/site-packages` incluye `pymobiledevice3`, `ipsw_parser`, `opack2`, `pmd_*`, `pytun_pmd3`, todos **GPL-3**, pero `NOTICE.md:24` afirma lo contrario.
- Los 5 `.py` del motor están bajo GPL-3 (`NOTICE.md:7-13`) y son adaptación del motor GPL de LyXel: **jurídicamente son obra derivada**.

No se puede tener a la vez: código GPL-3 publicado + confidencialidad + modelo cerrado. Las salidas reales son:

| Opción | Qué implica |
|---|---|
| **A. Mantener GPL-3** | No hay confidencialidad posible. Plus puede seguir existiendo como cobro por soporte/beneficios, pero cualquiera puede tomar el código. |
| **B. Hacer privado el repo** | Reduce exposición, pero quien reciba el binario GPL sigue teniendo derecho a pedir el fuente. No resuelve del todo. |
| **C. Relicenciar el código propio** | Requiere **reescribir limpio** el motor (los 5 `.py` derivados) y sustituir las librerías GPL por alternativas MIT/Apache/BSD o licenciarlas comercialmente. Es la única vía coherente con confidencialidad + venta. |
| **D. Acuerdo comercial con el autor de pymobiledevice3** | Posible, pero no está en manos de Ryses y no cubre el motor adaptado de LyXel. |

**Recomendación:** decidir entre A y C antes de seguir invirtiendo. Si la prioridad es el beneficio y la confidencialidad, la C es el camino correcto aunque sea costoso.

---

## 3. Arquitectura actual (verificada)

```
MainWindow (WPF .NET 10, Mutex Local\Ryses.App.Unica)
 ├─ Controlador      estado, Plus, perfiles, registros, eventos
 ├─ MotorIphone      stdin/stdout JSON → engine/puente_iphone.py
 │                    ├─ usbmux/lockdown/RSD/DDI (pymobiledevice3)
 │                    ├─ Main: DisplayService, HEVC RTP ≈5,4 Mbps
 │                    └─ Legacy: WinUSB + qvh (H.264 ≈20 Mbps)
 ├─ Transmision      bin/scrcpy/scrcpy.exe --iphone-video=<puerto>, D3D11VA
 ├─ CanalMapeador    TCP NoDelay, 32 bytes por toque
 ├─ Ryses.Driver     tareas "Ryses\PrepararLegacy" y "Ryses\ReiniciarIphone"
 └─ Actualizador     GitHub releases → .zip + digest → Instalador --instalar
Datos: %LOCALAPPDATA%\Ryses
```

### Flujo que **debería** regir (según decisiones D1–D4)

```
1. Usuario elige modo.
2. Si Legacy y no hay Plus en iOS 27+ → Main + aviso (D1).
3. Si Legacy y PC no preparada → botón "Preparar esta PC" (D2).
4. Durante Legacy: sin reinicios USB, sin quitar filtros de Apple.
5. Al salir: 0x52=0 + restaurar filtros + liberar handles.
6. Actualizar: verificar huella, copiar con respaldo, conservar respaldo hasta la próxima (D3).
7. Distribución: definir licencia coherente con negocio (D4).
```

---

## 4. Hallazgos abiertos

### 🔴 Críticos

| ID | Hallazgo | Evidencia | Solución |
|---|---|---|---|
| H1 | Los filtros UMDF se quitan de forma permanente y rompen Apple | `Ryses.Driver/Program.cs` `Preparar()` → `QuitarFiltrosUmdf()`; evento 10116; `usbmux=[]` | Quitar solo durante Legacy y restaurar al salir (D2) |
| H2 | `Quitar()` elimina **todas** las interfaces WINUSB | `Program.cs:150-153` | Filtrar solo GUID propios `52595345-*` / `4C59584C-*` |
| H3 | `RestaurarApple()` no saca al iPhone de QuickTime | Solo reinserta filtros + reinicia USB | Enviar `0x52=0` antes de reiniciar |
| H4 | Licencia/negocio contradictorios | `LICENSE=GPL-3`, repo público, Plus de pago, deseo de confidencialidad | Decidir A o C (D4) |
| H5 | NOTICE falso | `NOTICE.md:24` dice que no se redistribuye pymobiledevice3; `engine/runtime/Lib/site-packages/pymobiledevice3` existe | Corregir o relicenciar (D4) |
| H6 | Respaldo se borra a los 20 s | `MainWindow.xaml.cs:129`, `Actualizador.cs:199` | Conservar hasta la próxima actualización + botón de rollback (D3) |

### 🟠 Altos

| ID | Hallazgo | Evidencia | Solución |
|---|---|---|---|
| H7 | Huella SHA-256 opcional | `Actualizador.cs:158`: `if (info.HuellaPaquete.Length > 0)` | Exigir `SHA256SUMS.txt` (pendiente de confirmar) |
| H8 | Cero tests automatizados | Sin proyecto `*.Tests` | Unit tests de Suscripción, Actualizador, Almacén, Notas |
| H9 | `os._exit(0)` en el motor | `puente_iphone.py:282` | Cierre ordenado: `q`, wait, join hilo USB, `CloseHandle` |
| H10 | Licencia cambia modo sin aviso claro | `Controlador.cs:566-568` (correcto por D1) | Mostrar mensaje antes de pasar a Main |

### 🟡 Medios

| ID | Hallazgo | Evidencia | Solución |
|---|---|---|---|
| H11 | Latencia fija de toques | `REUSO_DEDO=0.05`, `TOQUE_CORTO=0.03` (`puente_iphone.py:67-68`) | Variables de entorno, 0 por defecto para jugar |
| H12 | Monkeypatch frágil | `require_video_stream_support = lambda` (`puente_iphone.py:92`) | `try/except` + log de versión |
| H13 | Fallback silencioso al PATH | `Rutas.cs:56,66` | Error explícito si falta el bundle |
| H14 | Docs desactualizados | `APP.md` contradice WebView2; `ARQUITECTURA.md` describe `main.js`; `README` sin Plus/0.2.x; `EMPAQUETADO.md` habla de Inno Setup | Reescribir docs a la 0.2.4 |
| H15 | `versiones.json` desordenado y con mojibake | 0.1.5 antes de 0.1.4 | Ordenar y normalizar codificación |
| H16 | Web muerta | `index.html`, `consola.html` | Documentar como legacy o eliminar |

### 🔵 Bajos

- `Suscripcion.Hoy` usa registro HKCU: protección blanda contra reloj atrasado (`Suscripcion.cs:48-59`).
- Clave Plus en texto plano en `config.json`: es clave pública firmada, no secreto; documentarlo.
- `Instalador.RysesAbiertos()` trata procesos con ruta ilegible como propios (`Instalador.cs:175-177`).
- `Tema` por defecto rojo/cian mientras `DISENO.md` dice dorado.

---

## 5. Estado operativo al cerrar el análisis

- Windows ve el iPhone (`VID_05AC&PID_12A8`), pero en estado **Unknown** tras las pruebas.
- `pymobiledevice3.usbmux.list_devices()` → `[]`.
- No hay listener de usbmux; los procesos `AppleDevices`, `AppleMobileDeviceLauncher` y `AppleMobileDeviceProcess` están activos.
- Se restauraron los filtros `WUDFRd, AppleKmdfFilter` en `MI_01`, pero **el dispositivo necesita reconexión física** para volver a cargar sus controladores.

Este estado es consecuencia directa de H1–H3, no de un fallo del cable.

---

## 6. Plan priorizado propuesto

1. **Driver lifecycle (H1–H3, D2)** — unificar en el botón *Preparar esta PC*, restauración automática al salir de Legacy.
2. **Licencia y confidencialidad (H4–H5, D4)** — decidir entre GPL abierto o reescritura limpia propietaria. **Bloquea decisiones de distribución**.
3. **Respaldo y rollback (H6, D3)** — conservar último respaldo, botón "Volver a la versión anterior".
4. **Verificación de actualizaciones (H7)** — exigir SHA-256.
5. **Tests (H8)** — four piezas puras primero.
6. **Motor (H9, H11, H12)** — cierre ordenado y latencia configurable.
7. **Documentación (H14–H16)** — alinear con 0.2.4 y con la decisión de licencia.

---

## 7. Preguntas que siguen abiertas

1. ¿Se exige SHA-256 aunque GitHub no publique `digest`? (D3 no lo respondió).
2. ¿Opción A (GPL abierto + Plus) u opción C (reescritura propietaria)? (D4 la dejó planteada).
3. ¿El botón *Preparar esta PC* debe aparecer automáticamente al elegir Legacy, o solo estar disponible en Conexión?
4. ¿Se conserva el botón *Restaurar Apple* además de la restauración automática?

---

## 8. Ajuste ejecutado: datos y registros junto al proyecto

A petición del propietario, Ryses dejó de usar `%LOCALAPPDATA%\Ryses` como carpeta de datos. La ruta real es ahora `C:\Users\logan\Documents\Ryses`:

- `engine/puente_iphone.py`: `CARPETA_REGISTROS` = `RYSES_DATOS` o `Documents\Ryses`, con logs en `registros\iphone`.
- `Servicios/Rutas.cs`: `DatosRyses` = `Documents\Ryses`; `CarpetaRegistrosIphone` = `registros\iphone`; `CarpetaMapeosRyses` también bajo la raíz nueva.
- `Modelo/Almacen.cs`: `Carpeta` = `Rutas.DatosRyses` (config.json y perfiles.json).

Se movieron `config.json` (incluida la licencia Plus), `perfiles.json`, `capturas`, `fondos`, `mapeos`, `mapper_profiles_iphone`, `registros` y los respaldos; se eliminó `%LOCALAPPDATA%\Ryses`. **Verificado**: el motor escribe en `Documents\Ryses\registros\iphone` y no recrea la carpeta de AppData. Los mismos cambios se aplicaron a la copia de trabajo en `Documents\Codex\2026-12-20\...\Ryses`, que es la que corre la sesión Legacy.

> Nota de privacidad: `config.json`, `perfiles.json`, `fondos/`, `mapeos/` y `respaldos*` son datos personales (licencia y perfiles). Deben permanecer fuera de git: se añaden a `.gitignore` en lugar de subirse al repo público.

---

**Ryses · observaciones actualizadas con decisiones del propietario · 2026-12-20**
