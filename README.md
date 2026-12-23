<p align="center">
  <img src="assets/img/zorro-ryes.png" width="120" alt="Zorro de Ryses">
</p>

<h1 align="center">Ryses</h1>

<p align="center">Muestra y controla tu teléfono desde la PC con teclado y mouse.</p>

Ryses es una **aplicación de escritorio para Windows** (.NET 10 + WPF). Muestra la pantalla del iPhone en una ventana propia y lo controla con teclado y mouse mediante un mapeador de teclas editable sobre la imagen (importa configuraciones de BlueStacks). Incluye su propio runtime de Python (`engine/runtime`), su propio `scrcpy` (`bin/scrcpy`) y guarda sus datos en `%LOCALAPPDATA%\Ryses`.

**0.2.7 candidata de actualización.** Main está orientado a iOS 27 en adelante. Legacy requiere preparar la PC y se ofrece con Plus desde iOS 27. El motor comprueba una versión mínima de iOS 17.4. Consulta [las pruebas pendientes](docs/VALIDACION.md) antes de distribuir. **Android está en desarrollo** → guía en [`docs/ANDROID.md`](docs/ANDROID.md).

## Cómo ejecutar

1. Conecta el iPhone por USB, desbloquéalo y toca **Confiar**.
2. Doble clic en **`Ryses.bat`** (arranca `publicar\Ryses.exe`).
3. Pulsa **VER MI IPHONE**. En la ventana de juego, **F1** activa el mapeador y el lápiz de la barra dorada abre el editor.

## Cómo compilar

```powershell
.\scripts\verificar.ps1
```

## Estructura

```
Ryses/
├─ Ryses.bat              Lanzador
├─ src/Ryses.App/         Código fuente WPF (C#/XAML)
│  ├─ Modelo/             Config, perfiles de sesión y de mapeo
│  ├─ Servicios/          Motor iPhone, video, mapeador, Android (adb/scrcpy)
│  ├─ Ventanas/           Barra de juego, capa de marcas, editor y panel del mapeador
│  ├─ Vistas/             Secciones de la ventana principal
│  └─ Tema/               Colores, controles e iconos
├─ publicar/              Ejecutable compilado
├─ engine/                Puente del iPhone (Python, GPL-3.0) + runtime
├─ bin/scrcpy, bin/adb    Motor de video y adb
├─ assets/                Logotipo, iconos e imágenes
├─ versiones.json         Notas de versión (línea de tiempo en Información)
└─ docs/                  ANDROID, ARQUITECTURA, DISENO, APP, CAMBIOS,
                          EMPAQUETADO, REGLAS_VERSIONADO
```

## Diseño

El tema inicial usa acento rojo y fondo oscuro. Los valores vigentes se definen en `Servicios/Tema.cs`. El diseño web anterior se mantiene como referencia.

## Distribución y actualizaciones

Consulta [empaquetado](docs/EMPAQUETADO.md) y [versionado](docs/REGLAS_VERSIONADO.md). El ZIP incremental necesita una instalación previa.

## Licencia

**GPL-3.0** (ver [`LICENSE`](LICENSE) y [`NOTICE.md`](NOTICE.md) para las atribuciones de terceros).

---

**Ryses · @Arisest505**
