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
