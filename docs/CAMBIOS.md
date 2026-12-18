# CAMBIOS.md — Registro cronológico

Formato: `fecha · tipo · descripción · archivo afectado`.

## 2026-12-17

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 15:20 | `infra` | Clon del repo web original para análisis forense | — |
| 16:00 | `audit` | Identificación de deuda técnica en la web original (contador, código muerto, SEO) | — |
| 18:20 | `audit` | Diagnóstico del bucle USB: evento 10116, modo Legacy, `0x52` | — |
| 19:15 | `fix` | Cambio a modo `video nuevo` en la app; fin de las desconexiones | — |
| 19:30 | `decision` | Crear Ryses como proyecto propio, no fork | — |
| 19:40 | `feat` | Estructura inicial del repositorio y copia de assets de identidad | `assets/img/` |
| 19:42 | `feat` | Maquetación de la consola: sidebar, cabecera, cronograma, KPI, visor, archivos, equipo | `index.html` |
| 19:44 | `style` | Sistema visual negro/dorado, fondo difuminado, glassmorphism, tokens | `assets/css/styles.css` |
| 19:46 | `feat` | Navegación por vistas, periodos, buscador y fecha | `assets/js/main.js` |
| 19:48 | `docs` | README del proyecto | `README.md` |
| 19:50 | `docs` | Auditoría y trazabilidad completa | `AUDIT.md` |
| 19:52 | `docs` | Linaje, arquitectura, diseño y registro de cambios | `docs/*.md` |
| 19:55 | `release` | Repositorio GitHub creado y primer push | — |

## Convención para entradas futuras

```md
| YYYY-MM-DD HH:MM | `tipo` | Descripción corta | `archivo` |
```

Tipos permitidos: `feat`, `fix`, `style`, `docs`, `refactor`, `test`, `infra`, `audit`, `decision`, `release`, `revert`.

Toda entrada nueva debe reflejarse también en la cronología de `AUDIT.md` §5 y, si cambian archivos, recalcular los hashes de la §4.

## 2026-12-18

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 02:00 | `feat` | Ventana v2 con la estructura de la referencia: barra lateral con pastilla deslizante, cabecera con chips/buscador/notificaciones, título grande y tarjetas | `src/Ryses.App/MainWindow.xaml` |
| 02:00 | `style` | Sistema de componentes animado (botones, iconos con aro dorado, segmentos, interruptores, listas, enlaces) y fondo blur transparente Acrylic de Windows 11 sin `AllowsTransparency` | `src/Ryses.App/Tema/*` |
| 02:00 | `feat` | 9 secciones de LyXel: Inicio, Video y audio, Pantalla, Conexión, Controles, Mapeador, Perfiles, Opciones extras, Información | `src/Ryses.App/Vistas/*` |
| 02:00 | `feat` | Android con scrcpy/adb (perfiles, Wi-Fi, resolución, DPI, cursor) e importación automática de perfiles de LyXel | `src/Ryses.App/Servicios/Android.cs`, `Modelo/Almacen.cs` |
| 02:00 | `fix` | Motor iPhone con backoff 1→30 s real, circuit breaker, latencia medida por ping y cierre sin bloquear la ventana | `src/Ryses.App/Servicios/MotorIphone.cs` |
