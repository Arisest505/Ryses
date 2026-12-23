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

## 2026-12-18 · V 0.0.7 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 12:50 | `feat` | Cámara con Raw Input (sin aceleración de Windows), respaldo al gancho LL | `Servicios/MotorMapeo.cs`, `Servicios/Win32.cs` |
| 12:50 | `fix` | Cola del mapeador sin pérdidas: bajar/soltar nunca se descartan, movimientos fusionados, una escritura por lote | `Servicios/CanalMapeador.cs` |
| 12:50 | `fix` | Recentrado de cámara sin perder el movimiento del evento | `Servicios/MotorMapeo.cs` |
| 12:50 | `feat` | F1 suelta todos los dedos (tecla de pánico) | `Servicios/MotorMapeo.cs` |
| 12:50 | `feat` | Última tecla gana (A+D), tecla de caminar, rueda del mouse | `Servicios/MotorMapeo.cs`, `Modelo/PerfilMapeo.cs` |
| 12:50 | `feat` | Sensibilidad con mira (ADS), sensibilidad en vivo con RePág/AvPág y aviso sobre la imagen, liberar cursor con una pulsada | `Servicios/MotorMapeo.cs`, `Ventanas/CapaMapeo.cs`, `Ventanas/EditorMapeo.cs` |

## 2026-12-18 · V 0.0.8 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 17:10 | `fix` | Cámara: recorrido mínimo 12% del ancho y recentrado máx. cada 90 ms (antes una zona chica provocaba ráfagas de toques sobre los botones vecinos) | `Servicios/MotorMapeo.cs` |
| 17:10 | `fix` | Cursor oculto de verdad con F1: se cambian los cursores del sistema por uno transparente y se restauran al soltar/salir | `Servicios/Win32.cs`, `App.xaml.cs` |
| 17:10 | `feat` | Apuntar mientras disparas: con clic izquierdo el dedo de la cámara se apoya en el disparo y se arrastra desde ahí | `Servicios/MotorMapeo.cs` |
| 17:10 | `feat` | DPI del mouse en la cámara (base 800) | `Modelo/PerfilMapeo.cs`, `Ventanas/EditorMapeo.cs` |

## 2026-12-18 · V 0.0.9 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 17:25 | `fix` | Cámara como deslizamiento continuo: el dedo recorre toda la imagen y solo se reapoya al llegar al borde (antes un círculo chico lo obligaba a levantarse seguido) | `Servicios/MotorMapeo.cs` |
| 17:25 | `fix` | La tarjeta de propiedades del editor se desplaza con la rueda cuando no cabe | `Ventanas/EditorMapeo.cs` |

## 2026-12-19 · V 0.0.10 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 00:10 | `feat` | La barra flotante pasa a ser una barra lateral integrada: pegada al borde derecho de la imagen sin separación, de arriba abajo, y la sigue al instante al moverla | `Ventanas/BarraJuego.xaml`, `Ventanas/BarraJuego.xaml.cs` |
| 00:10 | `feat` | Barra compacta (solo iconos) o expandida (iconos + nombres + atajos, secciones Controles / iPhone / Ventana); se recuerda en `BarraExpandida` | `Ventanas/BarraJuego.*`, `Modelo/Config.cs` |
| 00:10 | `fix` | La barra nunca tapa la imagen: maximizada, la imagen ocupa todo menos la franja de la barra; al soltarla junto al borde derecho se corre; en pantalla completa la barra se aparta | `Ventanas/BarraJuego.xaml.cs` |
| 00:10 | `style` | Sin foco la barra queda justo encima de la imagen (no flota sobre otras apps); esquinas rectas en la ventana del iPhone para unirse sin hueco; panel del editor a continuación de la barra | `Servicios/SesionJuego.cs`, `Servicios/Win32.cs`, `Ventanas/PanelMapeo.cs` |

## 2026-12-19 · V 0.0.11 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 19:40 | `feat` | Cámara con ritmo fijo: la posición se manda cada 4 ms (temporizador de alta precisión) en vez de a saltos según llega el mouse | `Servicios/MotorMapeo.cs`, `Servicios/Win32.cs` |
| 19:40 | `feat` | Suavizado de la cámara (0–100, por defecto 30) sin cambiar la sensibilidad | `Modelo/PerfilMapeo.cs`, `Ventanas/EditorMapeo.cs` |

## 2026-12-19 · V 0.0.12 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 19:45 | `fix` | La 0.0.11 no leía perfiles con `smoothing` decimal (0.1) y el editor partía de un perfil vacío: ahora los enteros se leen aunque traigan decimales, y el suavizado 0–1 se entiende como porcentaje | `Modelo/PerfilMapeo.cs` |
| 19:45 | `fix` | Antes de sobrescribir un perfil se guarda copia en `mapeos\respaldos` (20 por perfil); si un perfil no se puede leer, se avisa | `Modelo/PerfilMapeo.cs`, `Servicios/SesionJuego.cs` |

## 2026-12-19 · V 0.0.13 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 19:58 | `fix` | El disparo ya no se corta al apuntar: si el dedo del disparo llega al borde se queda apretado y la puntería sigue con otro dedo desde el centro de la cámara | `Servicios/MotorMapeo.cs` |

## 2026-12-19 · V 0.0.14 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 05:40 | `feat` | El panel de controles (lápiz) se acopla entre la imagen y la barra lateral y empuja la imagen: la ventana del video se encoge o se corre para dejarle sitio y lo recupera al cerrarlo | `Ventanas/BarraJuego.xaml.cs`, `Ventanas/PanelMapeo.cs`, `Servicios/SesionJuego*.cs` |
| 05:40 | `feat` | Ventana principal adaptable: tamaño inicial según el monitor, escala en 4K al 100 %, menú solo con iconos en ventanas angostas, cabecera y título compactos en pantallas bajas, contenido centrado en pantallas muy anchas | `MainWindow.xaml(.cs)`, `Tema/Tokens.xaml`, `Tema/Controles.xaml` |
| 05:40 | `style` | Inicio rediseñado estilo iPhone: widget oscuro del iPhone, tarjetas de cristal, fondo con luces blanco/oro/negro | `Vistas/InicioVista.xaml`, `MainWindow.xaml` |
| 05:40 | `feat` | Estado de la conexión más claro: anillo de progreso, titular y consejo de qué hacer en cada paso, pasos como círculos (el que está en curso late) | `Vistas/InicioVista.xaml(.cs)` |
| 05:40 | `feat` | Controles rápidos de la imagen en Inicio: sonido, siempre encima, sin bordes, pantalla completa, fluidez (espera 0/30/80 ms) y modo de video | `Vistas/InicioVista.xaml(.cs)` |

## 2026-12-19 · V 0.0.15 (rama `feature/controls-improvements`)

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 05:50 | `feat` | La imagen del iPhone se abre donde la dejaste: posición y tamaño guardados aparte para horizontal y vertical (`VentanaVideoH/V`); si esa pantalla ya no está, se usa la posición normal | `Ventanas/BarraJuego.xaml.cs`, `Servicios/SesionJuego.cs`, `Modelo/Config.cs` |
| 05:50 | `feat` | Monitor en vivo en la barra lateral: curva de FPS del último minuto con referencia de 60, promedio y mínimo; el led y el texto avisan «Imagen lenta» (<30 FPS por 3 s) o «Control con retraso» (>40 ms por 3 s) | `Ventanas/BarraJuego.xaml(.cs)` |
| 05:50 | `feat` | Botón «Ajustar a la imagen»: la ventana toma la forma exacta de la imagen y desaparecen las franjas negras | `Ventanas/BarraJuego.*`, `Servicios/SesionJuego.cs`, `Tema/Iconos.xaml` |

## Convención para entradas futuras

```md
| YYYY-MM-DD HH:MM | `tipo` | Descripción corta | `archivo` |
```

Tipos permitidos: `feat`, `fix`, `style`, `docs`, `refactor`, `test`, `infra`, `audit`, `decision`, `release`, `revert`.

Toda entrada nueva se añade al final de esta tabla.

## 2026-12-18

| Hora | Tipo | Cambio | Archivo |
|---|---|---|---|
| 02:00 | `feat` | Ventana v2 con la estructura de la referencia: barra lateral con pastilla deslizante, cabecera con chips/buscador/notificaciones, título grande y tarjetas | `src/Ryses.App/MainWindow.xaml` |
| 02:00 | `style` | Sistema de componentes animado (botones, iconos con aro dorado, segmentos, interruptores, listas, enlaces) y fondo blur transparente Acrylic de Windows 11 sin `AllowsTransparency` | `src/Ryses.App/Tema/*` |
| 02:00 | `feat` | 9 secciones: Inicio, Video y audio, Pantalla, Conexión, Controles, Mapeador, Perfiles, Opciones extras, Información | `src/Ryses.App/Vistas/*` |
| 02:00 | `feat` | Android con scrcpy/adb (perfiles, Wi-Fi, resolución, DPI, cursor) | `src/Ryses.App/Servicios/Android.cs`, `Modelo/Almacen.cs` |
| 02:00 | `fix` | Motor iPhone con backoff 1→30 s real, circuit breaker, latencia medida por ping y cierre sin bloquear la ventana | `src/Ryses.App/Servicios/MotorIphone.cs` |

## 2026-12-19 · V 0.1.0 (PR #2)

| Tipo | Cambio | Archivo |
|---|---|---|
| `feat` | Icono oficial nuevo (alas en V, rojo sobre negro) en la app, la ventana del video, el menú y scrcpy | `assets/img/`, `bin/scrcpy/iconos/` |
| `feat` | Módulo **Apariencia**: fondo Oscuro (cristal oscuro tipo iPhone) o Claro, color de bordes/acentos, color de los negros, blur y opacidad, vista previa y «Aplicar y reiniciar» | `Vistas/AparienciaVista.*`, `Servicios/Tema.cs` |
| `style` | Colores de la app salen del tema: por defecto oscuro con bordes rojos | `Tema/Tokens.xaml`, `Tema/Controles.xaml`, ventanas |
| `refactor` | Se quita la sección Controles (los atajos pasan al Mapeador) | `MainWindow.*` |
| `feat` | Mapeador: sin vista previa; tarjetas «¿Qué hace cada control?» y atajos | `Vistas/MapeadorVista.*` |
| `feat` | Perfiles: nuevo diseño, (i) por perfil con cuándo usarlo y tarjeta «¿Qué es un perfil?» | `Vistas/PerfilesVista.xaml`, `Modelo/Perfil.cs` |
| `feat` | Opciones extras: notificaciones (activar/desactivar avisos), comportamiento y diagnóstico | `Vistas/ExtrasVista.xaml` |
| `release` | Paso a **V 0.1.0** y tarjeta «Novedades» en Información | `Ryses.App.csproj`, `Vistas/InfoVista.xaml` |

## 2026-12-19 · V 0.1.1 (PR #2)

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | El tema elegido ahora llega a todos los botones, buscador, selectores, campos, menú y títulos (los estilos se cargan después de aplicar los colores) | `App.xaml(.cs)`, `Tema/Controles.xaml`, `Servicios/Tema.cs` |

## 2026-12-19 · V 0.1.2 (PR #2)

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Letras según el fondo: blancas en oscuro, negras en claro (ventana, iconos sin color, cursor de texto, tarjeta del editor de controles) | `Servicios/Tema.cs`, `Tema/Icono.cs`, `MainWindow.xaml`, `Ventanas/EditorMapeo.cs` |
| `feat` | Texto sobre componentes oscuros y sobre el color de acento elegido por contraste (si eliges un acento o un «negro» claro, el texto pasa a oscuro) | `Tema/Tokens.xaml`, vistas |

## 2026-12-19 · V 0.1.3 (rama `feature/controls-improvements`, sobre PR #2)

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Cámara estable: el gancho bloqueaba el movimiento y con eso Windows no generaba Raw Input; la cámara usaba siempre el respaldo (píxeles con aceleración de Windows y recortados al borde = saltos y pegadas). Ahora el cursor se encierra en 1 píxel y el movimiento pasa, así llega Raw Input lineal. Si no llega, cambia solo al modo compatible | `Servicios/MotorMapeo.cs` |

## 2026-12-19 · V 0.1.4 (une la cámara de la 0.1.3 con el contador de FPS)

| Tipo | Cambio | Archivo |
|---|---|---|
| `feat` | El puente cuenta los cuadros que el iPhone manda de verdad (antes de decodificar) y los avisa cada segundo (`fps_iphone`, con paquetes perdidos) | `engine/puente_iphone.py`, `engine/video_iphone.py` |
| `feat` | La barra del juego muestra «PC X · iPhone Y fps»; el detalle (al pasar el ratón) dice cuadros saltados por la PC y paquetes perdidos | `Ventanas/BarraJuego.xaml.cs`, `Servicios/MotorIphone.cs`, `Servicios/Transmision.cs`, `Controlador.cs` |
| `release` | Paso a **V 0.1.4** | `Ryses.App.csproj`, `Vistas/InfoVista.xaml` |

## 2026-12-19 · V 0.1.5 (versión, actualizaciones y línea de tiempo)

| Tipo | Cambio | Archivo |
|---|---|---|
| `feat` | Tarjeta «Versión actual» en Inicio: muestra V 0.1.5 y abre Información al pulsarla | `Vistas/InicioVista.xaml/.cs`, `MainWindow.xaml.cs` |
| `feat` | Tarjeta «Actualizaciones»: busca en GitHub Releases, dice si ya estás al día y ofrece instalar con confirmación | `Servicios/Actualizador.cs`, `Vistas/InicioVista.xaml/.cs` |
| `feat` | Notas de versión como línea de tiempo en Información: línea con puntos, versión actual abierta y anteriores desplegables al pulsar (sin tooltip) | `Modelo/NotaVersion.cs`, `Controlador.cs`, `versiones.json`, `Vistas/InfoVista.xaml` |
| `docs` | Regla obligatoria de nota por versión y formato de `versiones.json` | `docs/REGLAS_VERSIONADO.md` |
| `docs` | Guía de empaquetado: publish self-contained, Inno Setup, firma de código, SHA256 y flujo de release | `docs/EMPAQUETADO.md` |
| `release` | Paso a **V 0.1.5** | `Ryses.App.csproj`, `versiones.json` |

## 2026-12-19 · Ajuste de información

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Módulo de versión y actualizaciones movido a Información; en Inicio queda solo el acceso | `Vistas/InicioVista.xaml/.cs`, `Vistas/InfoVista.xaml/.cs` |
| `style` | Línea de tiempo sin tooltip: línea vertical con puntos, versión actual abierta, anteriores desplegables al pulsar | `Modelo/NotaVersion.cs`, `Controlador.cs`, `Vistas/InfoVista.xaml/.cs` |

## 2026-12-19 · V 0.1.6 · Módulos ordenados, Video y Ryses Plus

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Sin cuadros celestes/blancos al pasar o pulsar: estilo `Boton.Texto` y estilo implícito para todo botón sin estilo; la línea de tiempo usa `Alterna.Texto` | `Tema/Controles.xaml`, `Vistas/InfoVista.xaml` |
| `feat` | Módulos reordenados: Inicio, Conexión (nuevo), Video (rehecho), Mapeador, Perfiles, Apariencia, Sistema (antes Opciones extras), Ryses Plus (nuevo), Información | `MainWindow.xaml/.cs`, `Vistas/EnlaceVista`, `Vistas/VideoVista`, `Vistas/ExtrasVista` |
| `feat` | Video junta FPS/latencia en vivo, Mostrar FPS, fluidez, renderizado, ventana de juego, «Olvidar posición» y el comando del motor (antes repartidos entre Transmisión y Extras) | `Vistas/VideoVista.xaml/.cs` |
| `style` | Iconos nuevos por módulo: iPhone con señal, monitor con play, teclado y mouse, deslizadores, pincel, engranaje, corona | `Tema/Iconos.xaml` |
| `feat` | Ryses Plus: clave de licencia firmada (ECDSA P-256) que se comprueba sin internet; solo la clave pública va en la app | `Servicios/Suscripcion.cs`, `Vistas/PlusVista.xaml/.cs`, `Modelo/Config.cs` |
| `feat` | Fondo con imagen (Plus): PNG sin fondo delante del blur, con posición, tamaño y opacidad | `Vistas/AparienciaVista.xaml/.cs`, `MainWindow.xaml/.cs` |
| `feat` | Línea de tiempo: solo versiones medianas y mayores; las micro se agrupan | `Controlador.cs`, `Modelo/NotaVersion.cs`, `docs/REGLAS_VERSIONADO.md` |
| `release` | Paso a **V 0.1.6** | `Ryses.App.csproj`, `versiones.json` |

## 2026-12-19 · V 0.1.7 · Más Ryses Plus y FPS siempre visibles

| Tipo | Cambio | Archivo |
|---|---|---|
| `feat` | FPS y ms siempre visibles abajo en la barra del juego (también compacta) y, en pantalla completa, contador flotante arriba a la izquierda que no recibe clics | `Ventanas/BarraJuego.xaml/.cs`, `Ventanas/ContadorFlotante.cs` |
| `feat` | Banner «Cámbiate a Ryses Plus» arriba de Inicio (solo sin Plus) con botón «Obtén tu código» | `Vistas/InicioVista.xaml` |
| `feat` | Plus: fondo degradado de hasta 3 colores encima del blur, con 6 combinaciones listas | `Vistas/AparienciaVista.xaml/.cs`, `MainWindow.xaml.cs`, `Modelo/Config.cs` |
| `feat` | Plus: colores de borde y negros propios; sin Plus solo los de la lista | `Servicios/Tema.cs`, `App.xaml.cs` |
| `feat` | Plus: perfiles Gama Alta, Modo Ligero y Máxima Calidad; Gama Alta y Máxima Calidad ponen el motor de video en prioridad alta | `Modelo/Perfil.cs`, `Controlador.cs`, `Servicios/Transmision.cs`, `Vistas/PerfilesVista.xaml` |
| `feat` | Actualizaciones: la versión más nueva es primero para Plus; el resto recibe la anterior | `Servicios/Actualizador.cs`, `Vistas/InfoVista.xaml/.cs` |
| `release` | Paso a **V 0.1.7** | `Ryses.App.csproj`, `versiones.json` |

## 2026-12-19 · V 0.1.8 · FPS bajo los ms y app más fluida

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Los FPS se ven siempre bajo los ms en el cuadro del estado, también con la barra compacta | `Ventanas/BarraJuego.xaml/.cs` |
| `fix` | La caja de FPS/ms de abajo medía lo mismo que la barra expandida y quedaba recortada en la compacta; ahora sigue el ancho visible | `Ventanas/BarraJuego.xaml/.cs` |
| `perf` | Las manchas difuminadas del fondo se pintan una vez como imagen (y otra solo si cambia el tamaño); el blur de radio 80 ya no se recalcula en cada cuadro de la ventana por capas | `MainWindow.xaml/.cs` |
| `perf` | Los módulos se crean en segundo plano cuando la app está libre, así abrir cada uno es inmediato | `MainWindow.xaml.cs` |
| `perf` | Animaciones sin fin (pulso y aro de conexión) a 30–40 cuadros: se ven igual y la ventana trabaja menos | `MainWindow.xaml.cs`, `Vistas/InicioVista.xaml/.cs` |
| `release` | Paso a **V 0.1.8** | `Ryses.App.csproj`, `versiones.json` |

## 2026-12-19 · V 0.1.9 · Ryses gratis y Ryses Plus

| Tipo | Cambio | Archivo |
|---|---|---|
| `feat` | Gratis: 1 perfil de mapeo (crear, importar y cambiar piden Plus) | `Controlador.cs`, `Servicios/SesionJuego.Editor.cs`, `Vistas/MapeadorVista.xaml.cs` |
| `feat` | Gratis: sesiones de 60 minutos con aviso a los 55 y marca «RYSES» en una esquina de la imagen | `Servicios/SesionJuego.cs`, `Ventanas/CapaMapeo.cs` |
| `feat` | Plus: suavizado de cámara a medida; gratis usa el básico fijo | `Servicios/MotorMapeo.cs`, `Ventanas/EditorMapeo.cs` |
| `change` | Información y Video sin nombres de tecnologías, rutas ni comando del motor; licencia en una línea; avisos del registro con términos genéricos | `Vistas/InfoVista.xaml`, `Vistas/VideoVista.xaml`, `Controlador.cs` |
| `feat` | Claves de Plus ligadas a la PC: Ryses Plus muestra el «Código de esta PC» (RYS-XXXX-…, sale del identificador de Windows resumido con SHA-256) y una clave con otro código no se activa | `Servicios/Suscripcion.cs`, `Vistas/PlusVista.xaml/.cs` |
| `release` | Paso a **V 0.1.9** | `Ryses.App.csproj`, `versiones.json` |
| `feat` | «Calidad recibida» en vivo (Mbps reales) y línea `calidad recibida` en el registro cada 10 s, en Main y Legacy | `engine/puente_iphone.py`, `Servicios/MotorIphone.cs` |
| `change` | El modo New ahora se llama Main | `Vistas/EnlaceVista.xaml`, `Vistas/InicioVista.xaml`, `Servicios/MotorIphone.cs` |
| `release` | Paso a **V 0.2.0** | `Ryses.App.csproj`, `versiones.json` |
| `fix` | Legacy sin driver de video ya no re-conecta el USB en bucle: el puente recuerda el fallo y Ryses pasa directo a Main | `engine/video_legado.py`, `Servicios/MotorIphone.cs` |
| `test` | Pruebas de calidad: variantes de la tabla de niveles (RYSES_IPHONE_NIVELES = todos / sin6) y tamaño de transmisión a medida (RYSES_IPHONE_TAM = anchoxalto, campos customVideoWidth/Height) | `engine/video_iphone.py` |
| `change` | Medido en iPhone16,2 iOS 27.3: Main ignora cualquier pedido de bitrate o tamaño (TXMaxBitrate 6000000, ~5,4 Mbps HEVC); Legacy con WinUSB da ~20 Mbps H.264 a 60 fps. Se quita el selector de Mbps; Legacy pasa a ser «alta calidad» y vale para iOS 17 o más nuevo. Las variables RYSES_IPHONE_BITRATE/NIVELES/TAM quedan solo para pruebas | `Vistas/VideoVista.xaml`, `Vistas/EnlaceVista.xaml`, `Vistas/InicioVista.xaml`, `Controlador.cs` |
| `feat` | Legacy (alta calidad) es de Ryses Plus en iOS 27 o más nuevo; en iOS 17–26 sigue gratis porque es el único modo con imagen. Ryses recuerda la versión de iOS del último iPhone (Config.IosMayor) y vuelve a Main si no corresponde. Nueva ventaja en Ryses Plus | `Controlador.cs`, `Modelo/Config.cs`, `Vistas/EnlaceVista.xaml/.cs`, `Vistas/InicioVista.xaml/.cs`, `Vistas/PlusVista.xaml.cs` |
| `feat` | Ayudante propio RysesDriver.exe (src/Ryses.Driver): pone el WinUSB de Windows (winusb.inf, firmado por Microsoft) en las interfaces de QuickTime y fotos del iPhone con SetupAPI/DiInstallDevice, con identificadores de interfaz propios. Se autoriza una vez desde Conexión → «Preparar esta PC»: se copia a Archivos de programa y crea la tarea «Ryses\PrepararLegacy»; el motor la corre sin avisos cuando falta el driver. «Quitar» borra la tarea y devuelve las interfaces a su driver | `src/Ryses.Driver/*`, `Servicios/PreparadorLegacy.cs`, `Controlador.cs`, `Vistas/EnlaceVista.xaml/.cs`, `engine/winusb_qt.py`, `engine/video_legado.py` |
| `fix` | Probado 3 veces seguidas en iOS 27.3: Legacy ~20 Mbps a 60 fps con el ayudante propio (driver puesto en ~1 s, sin avisos). Arreglos: las tareas se crean por XML y corren también con batería; nueva tarea «Ryses\ReiniciarIphone» (`RysesDriver.exe reiniciar`) y el puente la usa si Windows ve el iPhone pero el servicio de Apple no (pasaba al salir de Legacy hasta reconectar el cable) | `src/Ryses.Driver/Program.cs`, `engine/winusb_qt.py`, `engine/puente_iphone.py`, `Servicios/PreparadorLegacy.cs` |
| `feat` | Actualizar desde la app abierta: si la versión trae un paquete `Ryses-<versión>.zip`, Información → «Instalar» lo baja, revisa su huella sha256, cierra Ryses, copia los archivos nuevos y vuelve a abrirla (registro en `%LOCALAPPDATA%\Ryses\logs\actualizacion.log`). Textos de actualización sin nombres de servicios | `Servicios/Actualizador.cs`, `Vistas/InfoVista.xaml.cs`, `scripts/paquete.sh` |
| `feat` | Tras actualizar, Ryses avisa una vez «Ryses se actualizó de V x a V y» (Config.UltimaVersion) | `MainWindow.xaml.cs`, `Modelo/Config.cs` |
| `release` | Paso a **V 0.2.1**: primera versión publicada como paquete para probar la actualización desde la app | `Ryses.App.csproj`, `versiones.json` |
| `fix` | Actualizar desde la app fallaba con dos ventanas de Ryses abiertas (la segunda bloqueaba archivos y el script de cmd seguía y reabría la versión vieja). Ahora la versión nueva se instala sola: `Ryses.exe --instalar <origen> <destino> <versión> <pid>` abre una ventana con diseño Ryses que espera a todas las ventanas de Ryses de esa carpeta (ofrece «Cerrar Ryses»), copia con respaldo en %TEMP%\Ryses\respaldo-<versión>, devuelve todo si un archivo falla, comprueba la versión de Ryses.dll y abre Ryses | `Ventanas/Instalador.cs`, `App.xaml.cs`, `Servicios/Actualizador.cs` |
| `feat` | Una sola ventana de Ryses (mutex Local\Ryses.App.Unica); abrir otra trae la primera al frente. Reiniciar suelta el candado antes de abrir la nueva | `App.xaml.cs` |
| `feat` | Cuadros con diseño Ryses (Ventanas/Dialogo: preguntar, informar y ejecutar con progreso) para actualizar, eliminar perfil, fin de Plus y novedades tras actualizar | `Ventanas/Dialogo.cs`, `Vistas/InfoVista.xaml.cs`, `Vistas/PerfilesVista.xaml.cs`, `MainWindow.xaml.cs` |
| `fix` | Plus se revisa cada 5 min, al cambiar la hora y al volver de suspensión; al terminar quita al momento perfil Plus, Legacy en iOS 27+, colores propios (pide reiniciar), fondo degradado/imagen y empieza a contar la sesión gratis. La fecha nunca retrocede (registro UltimaFecha) y la prueba de 7 días no vuelve tras activar una clave (PruebaUsada). RYSES_PRUEBA_FECHA solo adelanta la fecha, para pruebas | `Servicios/Suscripcion.cs`, `Controlador.cs`, `Servicios/SesionJuego.cs`, `Modelo/Config.cs` |
| `release` | Paso a **V 0.2.2** | `Ryses.App.csproj`, `versiones.json` |
| `fix` | Probado en la PC: abrir Ryses una segunda vez no mostraba ventana pero dejaba el proceso vivo y oculto (Shutdown() dentro de OnStartup no terminaba). Ahora la segunda copia avisa a la primera y sale con Environment.Exit | `App.xaml.cs` |
| `release` | Paso a **V 0.2.3**: primera versión que se instala con el instalador nuevo (0.2.2 → 0.2.3 desde Información) | `Ryses.App.csproj`, `versiones.json` |
| `fix` | Probado en la PC: el instalador de la 0.2.3 se quedaba oculto al arrancar (StartupUri = null lanza ArgumentNullException en WPF). Se quita StartupUri de App.xaml: MainWindow se crea en OnStartup solo en el arranque normal. Si el modo --instalar falla al arrancar, se anota en actualizacion.log, se reabre la versión actual y el proceso sale. La release 0.2.3 se retira | `App.xaml`, `App.xaml.cs` |
| `release` | Paso a **V 0.2.4** | `Ryses.App.csproj`, `versiones.json` |

## 2026-12-20 · Investigación Legacy (video que no llega y ciclo conectar/desconectar)

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Causa 1: los filtros UMDF de Apple (WUDFRd + AppleKmdfFilter) reaparecieron en MI_01 (evento 10116) y bloqueaban usbmux. El ayudante los quita en cada `preparar` | `src/Ryses.Driver/Program.cs` |
| `fix` | Causa 2: al cerrarse usbmux, el motor pedía reiniciar el USB y destruía la sesión Legacy recién abierta (error 433). Ya no se reinicia mientras Legacy esté activo | `engine/puente_iphone.py` |
| `fix` | Causa 3: una interfaz QuickTime residual hacía creer que Legacy ya estaba encendido y se saltaba el `0x52`; ahora se cierra el handle y se fuerza la reenumeración cuando hace falta | `engine/winusb_qt.py` |
| `fix` | El circuito Legacy → Main實際amente no actualizaba la configuración, así que al reiniciar volvía a Legacy; ahora `ModoCambiado` sincroniza `Config.VideoIphone` | `Servicios/MotorIphone.cs`, `Controlador.cs` |
| `audit` | Verificación: con Main el motor entregó 549 paquetes/54 cuadros en 1 s; con Legacy, después de la limpieza, Windows sigue devolviendo error 433 en la interfaz WinUSB hasta reconectar el cable físicamente | `registros/` |

## 2026-12-20 · El modo elegido se respeta

| Tipo | Cambio | Archivo |
|---|---|---|
| `change` | Ryses **nunca cambia solo** de Legacy a Main: si Legacy falla, avisa y sigue reintentando con el modo seleccionado | `Servicios/MotorIphone.cs`, `engine/puente_iphone.py` |
| `feat` | Cuando Legacy no entrega cuadros, se emite `IOS-VIDEO-SIN-CUADROS` con instrucciones (desbloquear iPhone, cable, Reintentar) | `engine/puente_iphone.py` |
| `test` | Verificado: con `VideoIphone=legacy`, tras 26 s de errores la configuración sigue en `legacy` y la app permanece abierta | `registros/` |

## 2026-12-20 · Restaurar controladores de Apple

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Causa de "Apple no detecta el iPhone": el ayudante quitó los filtros UMDF de MI_01 y `quitar` dejó el iPhone en modo QuickTime. Se añade `RysesDriver.exe restaurar` que restaura los filtros y reinicia el USB | `src/Ryses.Driver/Program.cs` |
| `feat` | Botón **Restaurar Apple** en Conexión para volver a los controladores originales tras usar Legacy | `Vistas/EnlaceVista.xaml/.cs`, `Controlador.cs` |

## 2026-12-20 · Iconos distintos: app principal y ventana de video

| Tipo | Cambio | Archivo |
|---|---|---|
| `style` | La app principal usa el nuevo emblema blanco sobre negro (chev + diamante) en todos los tamaños: 16, 20, 24, 32, 40, 48, 64, 96, 128 y 256 | `assets/img/ryses-app.ico`, `assets/img/ryes.ico`, `assets/img/ryses-icono-512.png`, `assets/img/ryses-app.png` |
| `style` | La ventana de video (scrcpy) usa su propio icono: mismo emblema con **play** dentro del diamante | `assets/img/ryses-video.ico`, `assets/img/ryses-video.png`, `assets/img/ryses-video.svg`, `bin/scrcpy/iconos/scrcpy.png` |
| `fix` | `SesionJuego.AplicarIdentidad` aplica el icono de video en vez del de la app al crearse la ventana SDL | `Servicios/SesionJuego.cs` |
| `infra` | El paquete incluye los tres archivos nuevos del icono de video | `scripts/paquete.py` |

## 2026-12-20 · Restaurar filtros UMDF de Apple

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | `scripts/restaurar-filtros-apple.ps1` vuelve a poner `UpperFilters=WUDFRd,AppleKmdfFilter` en MI_01 (valor que `appleusb.inf` exige y que el preparador antiguo borraba). Sin él, usbmux no ve el iPhone y Apple Devices no lo detecta. Requiere Administrador | `scripts/restaurar-filtros-apple.ps1` |

## 2026-12-20 · 0.2.5 candidata local

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Preparación explícita, sin editar UpperFilters ni reiniciar el USB automáticamente | `Ryses.Driver`, `Controlador`, `puente_iphone.py` |
| `fix` | Verificación SHA-256, respaldo y retorno por instalación | `Actualizador`, `Instalador`, `Respaldo` |
| `test` | Pruebas locales sin hardware y ZIP incremental por lista de archivos | `tests`, `scripts/verificar.ps1` |

## 2026-12-20 · 0.2.6 candidata Legacy

| Tipo | Cambio | Archivo |
|---|---|---|
| `fix` | Comprobación del primer cuadro clave, reconexión manual y entrega de vídeo al conectar scrcpy | `engine` |
| `fix` | No anunciar transmisión hasta recibir FPS en la PC. Corrección del texto en pausa | `Controlador`, `InicioVista` |
| `test` | PING fragmentado, cliente tardío, silencio y lectura fallida | `tests/test_motor.py` |

## 2026-12-20 · 0.2.7 candidata de icono

| Tipo | Cambio | Archivo |
|---|---|---|
| `feat` | Planes mensual, anual y permanente con precios; enlaces editables para TikTok, YouTube, Discord y el sitio web | `PlusVista`, `RedesVista`, `Config` |
| `fix` | Icono nuevo explícito en la ventana principal; los ejecutables y la ventana de video usan sus iconos actuales | `Ryses.App.csproj`, `Ryses.Driver.csproj`, `MainWindow.xaml.cs`, `SesionJuego.cs` |
| `change` | La campana indica avisos y el acceso superior abre actividad y registros | `MainWindow.xaml` |
| `feat` | Estado PLUS/GRATIS visible en la cabecera y acceso rápido a Ryses Plus | `MainWindow.xaml/.cs` |

## 2026-12-20 · Datos y registros junto al proyecto (fin de `%LOCALAPPDATA%\Ryses`)

| Tipo | Cambio | Archivo |
|---|---|---|
| `change` | Los registros del puente y los datos de Ryses pasan de `%LOCALAPPDATA%\Ryses` a `C:\Users\logan\Documents\Ryses` (carpeta real del proyecto). Logs: `registros\iphone` | `engine/puente_iphone.py`, `Servicios/Rutas.cs`, `Modelo/Almacen.cs` |
| `feat` | `RYSES_DATOS` permite cambiar la raíz de datos del motor sin editar código | `engine/puente_iphone.py` |
| `migration` | Se movieron `config.json` (con la licencia Plus), `perfiles.json`, `capturas`, `fondos`, `mapeos`, `mapper_profiles_iphone`, `registros` y los respaldos a `Documents\Ryses`; se eliminó `%LOCALAPPDATA%\Ryses` | — |
| `test` | Verificado: el motor escribe `puente_20261220_162244.log` en `Documents\Ryses\registros\iphone` y **no** recrea `AppData\Ryses` | `registros/iphone/` |

## 2026-12-20 — 0.2.8 candidata de redes

| Tipo | Cambio | Archivo |
|---|---|---|
| `change` | Redes muestra solo TikTok y Discord con iconos y enlaces directos | `RedesVista.xaml/.cs`, `Iconos.xaml` |
| `change` | Se quitaron los enlaces editables de YouTube y del sitio web | `RedesVista`, `Config` |
