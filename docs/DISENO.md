> Referencia histórica del prototipo. En WPF prevalecen Tema.cs y los recursos XAML. El acento inicial es #E0313B y el oscuro #0D0D0F.

# DISENO.md — Sistema visual de Ryses

## 1. Design Read

> Consola de producto para jugadores y creadores, con lenguaje **negro + dorado + glassmorphism**, fondo gris difuminado tipo referencia, componentes en blanco/negro con bordes dorados, zorro como logotipo y personaje manga como perfil.

**Dials:** varianza 7 · movimiento 6 · densidad 6.

## 2. Paleta (bloqueada)

| Token | Hex | Uso |
|---|---|---|
| `--oro` | `#c8a24b` | Acento único: bordes, líneas, progresos, badge |
| `--oro-claro` | `#e7c978` | Realces sobre fondo negro |
| `--oro-suave` | `rgba(200,162,75,.16)` | Focus ring |
| `--negro` | `#0d0d0f` | Nav activo, tarjetas oscuras, barras |
| `--negro-2` | `#17171b` | Superficie secundaria |
| `--tinta` | `#1a1a1f` | Texto principal |
| `--gris` | `#6d6d76` | Texto secundario |
| `--blanco` | `#fbfbfc` | Superficie de tarjetas claras |

**Regla:** un solo acento. No se introducen otros colores de acento.

## 3. Forma

| Familia | Radio |
|---|---|
| Tarjetas y paneles | `22px` |
| Chips, botones, barras | `999px` |
| Iconos de extensión | `12px` |

Una sola escala por familia. No se mezclan esquinas agudas con píldoras dentro del mismo componente.

## 4. Fondo

Tres manchas circulares con `filter: blur(70px)` sobre un degradado gris:

- `.mancha--uno` — blanco, esquina superior izquierda.
- `.mancha--dos` — blanco roto, esquina superior derecha.
- `.mancha--tres` — gris oscuro, inferior central, opacidad .5.

El efecto es una abstracción 3D suave, equivalente a la referencia, sin archivos de imagen adicionales.

## 5. Componentes de la referencia reproducidos

| Referencia | Implementación |
|---|---|
| Sidebar blanca con logo y menú | `.barra` + `.marca` + `.menu-item` |
| Active item negro | `.menu-item.activo` con icono dorado |
| Chips superiores (cámara, clima, búsqueda) | `.chip`, `.buscar` |
| Notificación con badge | `.icono-btn--correo .badge` |
| "Management" grande con subrayado dorado | `h1::after` |
| Selector Day/Week/Month/Year | `.periodo` |
| Cronograma con barras y avatares | `.cronograma` + `.barra-tiempo` |
| Ongoing projects con onda | `.onda` SVG con gradiente dorado |
| File Preview oscuro con esfera | `.tarjeta--oscura` + `.esfera` |
| All files en píldoras | `.lista-archivos li` |
| Team con panel negro y barras | `.equipo-panel` |

## 6. Tipografía

Pila del sistema: `"Segoe UI", Inter, system-ui, sans-serif`. Sin fuentes remotas (evita peticiones externas y CLS). Display: 44px con `letter-spacing: -2.2px`.

## 7. Movimiento

Solo dos tipos, ambos motivados:

1. **Entrada** (`subir`): las tarjetas aparecen al cargar, con stagger de 70 ms — comunica jerarquía.
2. **Feedback** (`latido`): el badge de mensajes late cada 3,2 s — comunica actividad.

Todo se desactiva bajo `prefers-reduced-motion: reduce`.

## 8. Contraste verificado

- `#1a1a1f` sobre `#fbfbfc`: > 12:1 (AAA).
- `#c8a24b` sobre `#0d0d0f`: > 7:1 (AAA).
- Blanco sobre `#0d0d0f`: 19:1.

## 9. Anti-patrones evitados

- Sin degradado morado/neón.
- Sin gradiente de texto en titulares.
- Sin cursores personalizados.
- Sin sombras negras puras sobre fondos claros (se usan sombras grises).
- Sin animaciones infinitas en elementos informativos.

---

**Ryses · sistema visual · 2026-12-17**
