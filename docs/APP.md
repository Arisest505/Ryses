# APP.md — Aplicación de escritorio Ryses

Ryses **no es una página web**: es un ejecutable de Windows (`Ryses.exe`) construido con .NET 10 + WPF, interfaz 100 % nativa y un proceso Python que corre el motor. No usa WebView2 ni navegador.

**Fondo:** `WindowStyle="None"` + `AllowsTransparency="True"` + `Background="Transparent"`. Detrás de los controles hay cuatro elipsas con `BlurEffect Radius=70` y una capa blanca semitransparente: no hay color sólido. Las tarjetas y barras también son translúcidas. La barra superior se arrastra con el mouse y tiene botones propios de minimizar / maximizar / cerrar.

## Estructura

```
src/Ryses.App/        código fuente WPF (C# / XAML)
publicar/Ryses.exe    ejecutable listo para usar
Ryses.bat             lanzador desde la raíz del repo
assets/img/ryes.ico   icono de la app (zorro)
```

`Ryses.exe`:

1. Busca la raíz del repositorio (donde esté `engine\ryes_bridge.py`).
2. Detecta el Python (variable `RYSES_PYTHON`, runtime local o el embebido de LyXel).
3. Arranca `engine\ryes_bridge.py` en segundo plano.
4. Espera a que `http://127.0.0.1:8765/estado` responda.
5. Carga la consola dentro de WebView2.
6. Al cerrar, envía `/detener` y mata el árbol de procesos del puente.

La barra superior nativa muestra el estado del motor y tiene **Reiniciar** y **Salir**.

## Cómo usarla

1. Conecta el iPhone por USB, desbloquéalo y toca **Confiar**.
2. Cierra la app original **LyXel** si está abierta: su proceso `python` también usa usbmux.
3. Doble clic en `Ryses.bat` o en el acceso directo **Ryses** del escritorio.
4. La barra dirá *Motor en línea* y la consola mostrará:
   `hola → IOS-AMDS ok → IOS-USB ok → IOS-LOCK ok → IOS-TRUST ok → IOS-DEVMODE ok → IOS-DDI ok → IOS-BRIDGE ok → listo → video`.
5. Para jugar, usa el panel táctil (hasta 5 dedos) o los botones de comandos.

## Prueba verificada (17/12/2026)

```
Ryses.exe activo: True
GET /estado → fase "conectado"
modelo "iPhone16,2" · ios "27.3" · 1290×2796 · puerto_video 49672
desconexiones 0 · circuito_abierto false
```

## Compilar de nuevo

```powershell
cd src\Ryses.App
dotnet publish -c Release -o ..\..\publicar
```

Requiere .NET 10 SDK y paquete NuGet `Microsoft.Web.WebView2`.

## Limitaciones

- La consola muestra video/audio como **stream TCP**; el decode en pantalla requiere un reproductor nativo (trabajo futuro).
- No se integró el editor del Mapeador ni la optimización Android del ejecutable WPF original (cerrado).

---

**Ryses · aplicación de escritorio · 2026-12-17**
