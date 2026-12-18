# ARQUITECTURA.md — Interfaz de Ryses

## 1. Tipo de proyecto

Sitio estático sin build: HTML5 + CSS3 + JavaScript puro. Se sirve directamente con GitHub Pages o abriendo `index.html`.

## 2. Estructura de la consola

```
index.html
├─ .lienzo            fondo difuminado (3 manchas con blur)
└─ .app               contenedor glass (grid 216px + 1fr)
   ├─ aside.barra     marca (zorro) + menú (7 vistas) + perfil (personaje)
   └─ .cuerpo
      ├─ header.cabecera   chips, buscador, notificaciones, avatar
      └─ main.principal
         ├─ .titulo-fila  h1 + selector Day/Week/Month/Year
         ├─ .fecha        navegador de fecha
         ├─ .grid--arriba cronograma | ongoing projects | file preview
         └─ .grid--abajo  all files | team
```

## 3. Capas visuales (z-index implícito)

| Orden | Elemento | Tratamiento |
|---|---|---|
| 1 | `.lienzo` | `position:fixed; z-index:-1`, manchas con `blur(90px)` y alfas parciales |
| 2 | `.app` | fondo `rgba(255,255,255,.26)` + `backdrop-filter: blur(30px) saturate(1.25)` |
| 3 | `.barra` | `rgba(255,255,255,.34)` |
| 4 | `.tarjeta` | `rgba(255,255,255,.4)` + `blur(22px) saturate(1.2)` + sombra |

**Cristal real:** la transparencia no es solo un color claro: `backdrop-filter` desenfoca lo que hay detrás (las manchas del fondo), de modo que el fondo se ve *a través* de cada superficie.
| 5 | `.tarjeta--oscura` | `#0d0d0f` con borde dorado |

No se usan `z-index` arbitrarios; el orden es estructural.

## 4. Componentes

| Componente | Clase | Estado |
|---|---|---|
| Chip de cabecera | `.chip` | Cámara, clima, búsqueda |
| Botón de icono | `.icono-btn` | Campana, correo con badge |
| Navegación | `.menu-item` | `.activo` = fondo negro + icono dorado + `aria-current` |
| Selector de periodo | `.periodo-btn` | `.activo` + `aria-pressed` |
| Tarjeta clara | `.tarjeta--clara` | Superficie blanca con borde al hover |
| Tarjeta oscura | `.tarjeta--oscura` | Vista previa del archivo |
| Barra de progreso | `.progreso i`, `.barra i` | Relleno dorado |
| Cronograma | `.barra-tiempo` | Posición con variables `--col` y `--ancho` |

## 5. Comportamiento (`main.js`)

1. **Menú lateral:** cada botón tiene `data-panel`; `mostrar(panel)` filtra las tarjetas y actualiza título, bajada y `aria-current`.
2. **Selector de periodo:** alterna `.activo` y `aria-pressed`.
3. **Buscador:** oculta filas de `.lista-archivos` que no coinciden.
4. **Fecha:** avanza día y mes sobre `JUNE 1, 2023`.
5. **Accesibilidad:** `prefers-reduced-motion` desactiva todas las animaciones.

## 6. Decisiones de ingeniería

- **Sin frameworks:** evita dependencias y toolchain; el repositorio original ya era estático.
- **Un solo archivo CSS:** facilita la auditoría de tokens y reglas (sin cascadas dispersas).
- **Sprite SVG interno:** una familia de iconos con trazo 1.6, sin librerías externas.
- **Grid antes que flex-math:** los layouts usan `grid-template-columns`.
- **Viewport estable:** `min-height: 100dvh` en `.app`.

## 7. Extensión futura del motor (fuera de este repo)

Si se decide implementar la conexión con el teléfono, la arquitectura recomendada es:

```
UI (Ryses)  →  orquestador (un solo proceso dueño del dispositivo)
                 ├─ circuit breaker tras primer fallo
                 ├─ backoff exponencial (1s → 2s → 4s → 30s)
                 ├─ apagado ordenado (sin os._exit)
                 └─ túnel/WinUSB aislado en worker
```

Ver `ORIGEN.md` §5 para el hallazgo que justifica estas reglas.

---

**Ryses · arquitectura de interfaz · 2026-12-17**
