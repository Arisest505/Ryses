<p align="center">
  <img src="assets/img/zorro-ryes.png" width="120" alt="Zorro de Ryses">
</p>

<h1 align="center">Ryses</h1>

<p align="center">Muestra y controla tu teléfono desde la PC. Consola de control con identidad negra y dorada.</p>

Ryses es una **aplicación de escritorio para Windows** (.NET 10 + WPF) que muestra y controla tu iPhone desde la PC. Incluye el motor real de conexión con el teléfono (en `engine/`) y un orquestador propio que evita el ciclo de desconexión del proyecto original del que parte, LyXel. La web y la consola sirven de interfaz embebida. Ver [`docs/APP.md`](docs/APP.md), [`docs/ORIGEN.md`](docs/ORIGEN.md) y [`docs/INTEGRACION.md`](docs/INTEGRACION.md).

## Cómo ejecutar

Doble clic en **`Ryses.bat`** (o en el acceso directo *Ryses* del escritorio). La app arranca el motor y abre la consola dentro de una ventana propia.

También puedes abrir `index.html` directamente para ver solo la interfaz "Management".

## Estructura

```
Ryses/
├─ Ryses.bat                  Lanzador de la aplicación
├─ src/Ryses.App/             Código fuente WPF (C#/XAML)
├─ publicar/Ryses.exe         Ejecutable compilado
├─ index.html                 Consola "Management" (sidebar + paneles)
├─ consola.html               Consola de conexión en tiempo real (SSE)
├─ engine/                    Motor iPhone + orquestador + puente HTTP
├─ assets/
│  ├─ css/styles.css          Sistema visual: negro, blanco, dorado + blur
│  ├─ js/main.js              Navegación, periodos, búsqueda, fecha
│  └─ img/
│     ├─ zorro-ryes.png       Logotipo (zorro)
│     ├─ perfil-ryes.png      Personaje de perfil
│     └─ banner.svg           Banner heredado
├─ docs/
│  ├─ ORIGEN.md               Linaje del proyecto y licencias del motor
│  ├─ ARQUITECTURA.md         Arquitectura de la interfaz
│  ├─ DISENO.md               Sistema visual, tokens y reglas
│  ├─ CAMBIOS.md              Registro cronológico de cambios
│  └─ AUDIT.md                Trazabilidad y auditoría detallada
├─ AUDIT.md                   Auditoría raíz (índice)
└─ LICENSE                    Licencia del repositorio
```

## Sistema visual

| Token | Valor | Uso |
|---|---|---|
| `--oro` | `#c8a24b` | Acento único: bordes, líneas, progresos, iconos activos |
| `--oro-claro` | `#e7c978` | Realces sobre fondo negro |
| `--negro` | `#0d0d0f` | Paneles de alto contraste, nav activo, tarjetas oscuras |
| `--blanco` | `#fbfbfc` | Superficies de las tarjetas |
| `--radio` | `22px` | Tarjetas (los controles son `999px`) |
| Fondo | gris difuminado | Tres manchas con `filter: blur(70px)` |

Regla de oro: **un solo acento**. No se introducen azules, morados ni degradados nuevos.

## Funcionalidad de la consola

- Menú lateral con 7 vistas que filtran las tarjetas visibles.
- Selector `Day / Week / Month / Year` con estado `aria-pressed`.
- Buscador que filtra la lista de archivos.
- Botón de fecha que avanza día/mes.
- Respeta `prefers-reduced-motion`.
- Breakpoints: 1180, 960 y 640 px.

## Probar el motor

```powershell
cd engine
python ryes_bridge.py --puerto 8765
```

Abre `http://127.0.0.1:8765`, pulsa **Iniciar motor** y conecta el iPhone por USB. Verás los eventos reales (`IOS-*`, `listo`, `video`) y podrás enviar toques desde el panel. El orquestador detecta el Python embebido instalado; si no, define `RYSES_PYTHON` o instala `engine/requirements.txt`.

## Créditos y licencias

**Todo el repositorio es GPL-3.0** porque incluye el motor original bajo esa licencia. La identidad (zorro y personaje) proviene de los assets del perfil `Arisest505`. El linaje técnico está en [`docs/ORIGEN.md`](docs/ORIGEN.md), la integración en [`docs/INTEGRACION.md`](docs/INTEGRACION.md) y la auditoría en [`AUDIT.md`](AUDIT.md).

---

**Ryses · @Arisest505**
