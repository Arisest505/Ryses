## Estado actual — 0.2.9 (23 de diciembre de 2026)

Se ejecutó `scripts/verificar.ps1` en el árbol de trabajo actual. La compilación Release de la app, el driver y las pruebas terminó con 0 advertencias y 0 errores. Pasaron 16 pruebas Python y 27 comprobaciones .NET, incluida la inspección del ZIP incremental real. Se generó `dist/Ryses-0.2.9.zip` (33 archivos), SHA-256 `542C3300687686663F24FA5C1C18F9CE9D6F98387E618BA8F4514032AA256720`.

También se ejecutó `scripts/instalador.ps1`: se generó `dist/Ryses-Setup-0.2.9.exe` (61,899,776 bytes), SHA-256 `1B188A2527A71C02490744EEE27C12CF4D386585183F67003F97E617331D6A75`. El archivo se generó sin certificado de firma, por lo que no se debe describir como firmado.

Esta evidencia acredita compilación, pruebas automatizadas disponibles y creación del instalador. No acredita la instalación y desinstalación en Windows limpio, la entrada de Configuración, el comportamiento de SmartScreen, la desaparición visual de todos los tooltips ni el funcionamiento con Android físico. Tampoco acredita publicación de una release. Mantener pendientes las pruebas físicas y de instalación descritas abajo.

---
# Ryses 0.2.6 · informe de validación local

20 de diciembre de 2026 · Base c70d2fb, rama feature/video-quality-v0.2.0 y binarios locales 0.2.4. Se trabajó en una copia aislada. No se aplicaron tareas de administrador, filtros USB ni cambios de licencia. No hubo publicación.

**Decisión técnica: mantener en pruebas.** Compilar y verificar una copia local no acredita la detección de Apple, el funcionamiento del vídeo ni el derecho a distribuir una edición cerrada.

## Contraste con OBSERVACIONES.md

| ID | Dictamen y acción |
|---|---|
| H1 | Confirmado el cambio persistente de filtros. El fallo exacto de la PC no se reprodujo. El código nuevo evita escribir UpperFilters y retira el reinicio automático. No se inventa la configuración anterior. |
| H2 | Parcial. Se enumeraban fotos y QuickTime de Apple, no todo WinUSB del sistema. El nuevo ayudante exige marca de instalación, servicio y GUID concordantes. Un GUID aislado puede haberse agregado a un controlador ajeno. |
| H3 | Parcial. El botón anterior no enviaba la orden, pero video_legado y winusb_qt ya implementaban 0x52 con valor cero. Se detiene el motor antes del mantenimiento. Sin sesión viva no se garantiza salir de un estado QuickTime heredado. |
| H4 | Requiere decisión. Cobrar y distribuir bajo GPL pueden coexistir. La confidencialidad de datos es distinta de impedir que los destinatarios accedan a fuentes cubiertas. No se verificó visibilidad remota, titularidad o procedencia completa del motor. No se modificó LICENSE. |
| H5 | Confirmado para la distribución completa. El runtime contiene pymobiledevice3 11.72.0. El ZIP incremental lo excluye. Se corrigieron NOTICE y LEEME. Revisar fuentes y licencias antes de distribuir. |
| H6 | Confirmado. Los respaldos nuevos se guardan por instalación fuera de TEMP y se rotan al verificar la copia. Información permite volver. No se migran respaldos históricos incompletos. |
| H7 | Confirmado. Se exige ZIP oficial y SHA-256, sin ejecución alternativa de EXE sin verificar. La huella no sustituye la firma del editor. |
| H8 | No había suite propia equivalente. Se añadieron pruebas .NET y Python. |
| H9 | El cierre inmediato era un temporizador de un segundo. Se sustituyó por cancelación, cierre y espera. El supervisor conserva terminación forzada a los 8,5 s si se bloquea el proceso. |
| H10 | Ya había registro y aviso por vencimiento. Se añadió explicación al comprobar iOS y al arrancar. Verificar visualmente sesiones y suscripción vigente, vencida y retirada. |
| H11 | Son dos tiempos de acciones concretas. No representan la latencia total. Se mantienen 50 y 30 ms ajustables hasta medir en hardware. |
| H12 | Se limita la adaptación de DisplayService a la versión comprobada del paquete. Sigue dependiendo de su API. |
| H13 | Confirmado. Se prioriza exclusivamente el conjunto local de Python, scrcpy y adb. |
| H14 | Confirmado. Se actualizaron guías WPF, empaquetado, notas y referencias históricas. |
| H15 | Orden incorrecto confirmado y corregido. JSON válido en UTF-8, sin evidencia suficiente para recodificar el contenido. |
| H16 | HTML y recursos web conservados como prototipo histórico, excluidos del ZIP. |

Otros cambios incluyen registros detallados apagados por defecto para nuevas configuraciones, exclusión de documentación interna del ZIP, identificación de procesos por ruta exacta y retirada del mecanismo antiguo de archivos .nuevo del lanzador.

## 0.2.7 candidata de actualización

El candidato 0.2.7 se publicó en `C:\workspace\RysesCandidate\publicar` y se empaquetó en `dist/Ryses-0.2.7.zip`, sin reemplazar los ejecutables de `publicar`. La compilación de ambos proyectos terminó correctamente. SHA-256 del ZIP: `2879ce13c9ef46b848f556af117a40d61bd4ae9a0dfe24e08fbeedd7372880ee`. Falta crear/publicar el release de GitHub para que el actualizador lo ofrezca y confirmar el icono en una instalación actualizada.

## Evidencia reproducible

En la copia de trabajo, scripts/verificar.ps1 compila en Release, ejecuta 16 pruebas del motor con USB simulado y 27 comprobaciones .NET incluido el ZIP. Las primeras 26 se repiten antes de empaquetar. No sumarlas dos veces.

Para las dos pruebas adicionales, pasar la raíz de una instalación 0.2.4 como segundo argumento. El programa solo lee sus archivos y trabaja en un directorio temporal.

~~~powershell
dotnet tests/bin/Release/net10.0-windows/Ryses.Tests.dll dist/Ryses-0.2.6.zip "C:\Users\logan\Documents\Ryses"
~~~

Resultado local con SDK 10.0.403: compilación sin advertencias ni errores. 29 comprobaciones .NET y 16 Python satisfactorias. Comparación binaria de los 30 archivos al actualizar y volver, fallo de copia simulado y rechazo de respaldo alterado. Se probó la lógica de archivos, no la ejecución del instalador con la interfaz abierta.

## Diagnóstico de Legacy · 0.2.6

En 0.2.4 el registro de las 14:28:11 muestra un error 31 en lectura WinUSB antes del cierre del túnel y cero cuadros. Tras la nueva enumeración se conectaron los clientes locales y permanecieron a cero los contadores de vídeo y audio. El cierre dio error 121 al escribir. Los registros antiguos no miden el primer PING, por lo que no se puede atribuir la causa a una fase concreta del intercambio.

La candidata separa la apertura de la interfaz, primera lectura USB, PING, primera imagen clave H.264 y FPS de scrcpy. Se eliminan los abortos y reinicios de canales al abrir. Se espera la primera imagen válida antes de iniciar el control. Ante un inicio fallido se libera la sesión y se espera una orden explícita. Se desactiva la preparación automática de Legacy al abrir la ventana y se desactiva el reinicio del proceso por falta de FPS en este modo. La cola inicial guarda como máximo 90 cuadros o 4 MiB de datos de imagen por sesión en espera del cliente. No se vuelcan píxeles ni audio para diagnosticar.

Pruebas añadidas con dobles de USB y cliente local: PING fragmentado, lector silencioso, error 31 acotado, cierre sin intercambio y entrega de la primera imagen al cliente tardío. El entorno de ejecución detecta la interfaz MI_00, pero deniega el acceso de lectura/escritura (error 5). La reproducción con dispositivo físico requiere ejecutar la copia en Windows fuera de ese entorno.

### Comparación en Windows con el iPhone físico

- 14:38. La interfaz de QuickTime abre correctamente al sustituir Netaapl por WinUSB. No se recibe ningún byte. El primer prototipo hace un reintento que se eliminó del motor 0.9.7.
- 14:41. El teléfono confirma el modo 2 por la interfaz de fotos. Sin PING entrante, una escritura de diagnóstico devuelve error 121. El teléfono confirma el modo 0. Windows tarda más de 4 s en retirar la interfaz. El motor 0.9.8 espera hasta 8 s y retira el PING de diagnóstico.
- 14:46. Prueba desde la ventana de Ryses con winusb_qt.py y video_qt.py del commit 94dc295 (0.2.0) y el ayudante actual. Tampoco se recibió una imagen clave y apareció el error 121 al cerrar. No es una prueba de toda la versión histórica.
- 14:47. Después de volver del modo Legacy, Main encontró el servicio de Apple sin el iPhone aunque Windows mostraba el dispositivo. El equipo se dejó en pausa para efectuar una reconexión física.

## Criterios de salida pendientes

| Prioridad | Ensayo | Resultado requerido |
|---|---|---|
| Bloqueante | Windows limpio y una PC con ayudante antiguo | Instalar y abrir, cancelar UAC sin cambios, preparar explícitamente y comprobar que la tarea apunta al ayudante correcto. Verificar que Dispositivos Apple reconoce el iPhone antes y después. |
| Bloqueante | Un iPhone de iOS 17.4–26 y otro de iOS 27 o posterior | Probar elegibilidad con Plus y sin Plus. Repetir diez veces inicio, pausa, cambio de modo, cierre y reconexión. Verificar ausencia de procesos huérfanos, filtros alterados y pérdida de reconocimiento. |
| Bloqueante | Fallos físicos | Desconectar durante preparación y transmisión. Verificar recuperación, cierre de QuickTime, cancelación y mantenimiento desde Restaurar Apple. No quitar interfaces históricas sin comprobar su procedencia. |
| Bloqueante | Actualización completa desde una instalación descartable | Probar con ventana en uso, ZIP válido, descarga interrumpida, espacio insuficiente, reinicio, vuelta y persistencia de perfiles. Revisar recuperación ante pérdida de energía. |
| Bloqueante | Distribución | Validar fuentes correspondientes y avisos, titularidad de cada componente, licencia comercial elegida, firma de editor y procedencia de binarios. Revisar que no salgan registros, claves, datos de clientes ni documentos internos. |
| Alta | Experiencia de uso | Ensayar vídeo, audio, giro, F1, editor, perfiles y controles durante 30 minutos. Medir FPS, latencia y toques perdidos antes de ajustar tiempos. Validar escalas 100 %, 125 % y 150 %. |

Si el dispositivo ya no aparece en Dispositivos Apple con Ryses cerrado, detener la prueba y registrar la situación inicial. No usar la preparación de Legacy como reparación automática de filtros anteriores.
