# Ryses: propuestas para mejorar los controles

Rama: `feature/controls-improvements` · Fecha: 18-12-2026

Análisis hecho sobre `src/Ryses.App/Servicios/MotorMapeo.cs`, `CanalMapeador.cs` y `Modelo/PerfilMapeo.cs`, comparando con BlueStacks, MEmu/Gameloop y lo que piden los jugadores (SOCD/Snap Tap, Raw Input, sensibilidad por mira).

## Estado (V 0.0.7)
Hecho: Raw Input para la cámara (con respaldo al gancho), cola sin pérdidas que fusiona movimientos, recentrado de cámara sin perder el movimiento, F1 suelta todos los dedos, última tecla gana (A+D), tecla de caminar, rueda del mouse asignable, sensibilidad con mira (ADS), subir/bajar sensibilidad en vivo (RePág/AvPág) con aviso sobre la imagen, liberar cursor con una pulsada.
"Disparar y apuntar a la vez" ya funcionaba: el disparo es un dedo aparte y la cámara sigue apoyada.
Pendiente: asistente de sensibilidad, curva de respuesta, capas de control, combinaciones, mirada libre, plantillas, guía con Tab, indicador de latencia, mando, macros.

## Lo que ya tiene Ryses
Joystick por teclas (WASD), cámara con el mouse (sensibilidad X/Y, invertir, zona), botones tap / hold / repeat / swipe, mouse libre con Alt, F1 para activar, perfiles horizontal y vertical, importador de BlueStacks.

## Problemas encontrados en el código (arreglar primero)
1. **El mouse se lee con un gancho de bajo nivel (WH_MOUSE_LL)**: llega en píxeles enteros y con la aceleración de Windows ("Mejorar precisión del puntero"). Con Raw Input (WM_INPUT) se leen los conteos reales del sensor, sin aceleración y sin perder movimientos pequeños. Es lo que usan los shooters de PC.
2. **Cada movimiento del mouse manda un mensaje al iPhone**: un mouse de 1000 Hz manda 1000 mensajes por segundo. Conviene juntar el movimiento y mandarlo a un ritmo fijo (por ejemplo 240 Hz), menos carga y menos saltos.
3. **La cola descarta mensajes cuando se llena** (`TryAdd` con límite 512). Si se pierde un "soltar", el dedo queda pegado en la pantalla. Los mensajes de bajar/soltar no deben perderse nunca; los de mover se pueden fusionar.
4. **Al llegar al borde de la zona de la cámara** se levanta el dedo y se vuelve a apoyar: provoca un pequeño tirón al girar rápido. Se puede recentrar antes de llegar al borde y apoyar el dedo nuevo antes de soltar el viejo.
5. **A + D a la vez paran al personaje** (los vectores se anulan). Ver SOCD abajo.
6. **La rueda del mouse no se puede asignar** (no se procesa WM_MOUSEWHEEL).

## Lista de mejoras (por prioridad)

### Prioridad alta: ventaja real y directa
| # | Mejora | Qué gana el jugador | Referencia |
|---|---|---|---|
| 1 | **Raw Input para la cámara** | Puntería 1:1, igual en cualquier PC, sin aceleración de Windows | Microsoft, shooters de PC |
| 2 | **Sensibilidad por mira (ADS / mira 2x / 4x / francotirador)** | Al apuntar con clic derecho o cambiar de mira cambia la sensibilidad sola. Es lo más pedido en Free Fire | BlueStacks "Scope sensitivity" |
| 3 | **Botón de disparo con apuntado** (LMB = dispara y mueve la cámara desde el botón de disparo) | Disparar y corregir la mira a la vez, como en el móvil | BlueStacks/MEmu "Shooting mode" |
| 4 | **SOCD / última tecla gana** (A+D → manda la última) | Cambios de dirección instantáneos para esquivar (strafe) | Snap Tap de Razer, Wooting |
| 5 | **Tecla de caminar** (Shift = joystick a la mitad) | Moverse sin ruido / control fino | BlueStacks, todos los shooters de PC |
| 6 | **Rueda del mouse asignable** (arriba/abajo = cambiar arma) | Cambio de arma rápido | Todos los emuladores |
| 7 | **Cola sin pérdidas + mensajes fusionados** | Cero dedos pegados, menos latencia en picos | Problema del código |
| 8 | **Tecla de pánico "soltar todo" = F1 por defecto** (la misma que activa el mapeador, cambiable en el editor en "Iniciar / detener"). Hoy F1 ya suelta todo al apagar; falta asegurar que también limpie toques que se quedaron pegados por mensajes perdidos | Si algo se queda pegado, F1 lo arregla al instante | Costumbre de los emuladores |

### Prioridad media: comodidad y que sea intuitivo
| # | Mejora | Qué gana el jugador |
|---|---|---|
| 9 | **Ajuste de sensibilidad en vivo** desde la barra dorada (o con teclas tipo `[` `]`), con el valor en pantalla | Ajustar sin salir de la partida |
| 10 | **Asistente de sensibilidad**: "gira 360° y dime cuánto moviste el mouse" → calcula el valor. Guardar en cm/360 | Misma sensibilidad en cualquier mouse/DPI |
| 11 | **Curva de respuesta de la cámara** (lineal / suave / aceleración ligera, con zona muerta) | Movimientos finos lentos y giros rápidos amplios |
| 12 | **Mouse libre en modo alternar** (pulsar Alt una vez) además de mantener | Comprar/lootear sin tener la tecla apretada |
| 13 | **Capas o modos de control** (a pie / vehículo / paracaídas), cambiados con una tecla o al pulsar F | Las mismas teclas hacen cosas distintas según la situación |
| 14 | **Combinaciones de teclas** (Shift+1, Ctrl+Q) | Más acciones sin mover la mano |
| 15 | **Mirada libre (ojo)**: mantener una tecla y el mouse mueve el botón de mirar alrededor | Mirar atrás sin cambiar de dirección |
| 16 | **Plantillas listas por juego** (Free Fire, PUBG, CoD) con un clic | El usuario nuevo juega en un minuto |
| 17 | **Guía de teclas en pantalla** (mantener Tab muestra qué hace cada tecla) | Aprende sin abrir el editor |
| 18 | **Indicador de latencia** (ms del canal del mapeador y del video) | Saber si el lag es del PC, del cable o del juego |

### Prioridad baja: más adelante
| # | Mejora | Nota |
|---|---|---|
| 19 | **Mando / gamepad (XInput)**: stick izquierdo = joystick, derecho = cámara, gatillos = botones | Todos los emuladores lo tienen; útil para quien juega con mando |
| 20 | **Macros simples** (una tecla = secuencia corta de toques, por ejemplo cambiar a granada y lanzar) | Con cuidado, ver abajo |
| 21 | **Gestos MOBA** (habilidad dirigida con el mouse) | Solo si se apunta a juegos tipo MOBA |
| 22 | **Perfiles por juego automáticos** | Cuando haya más de un juego |

## Lo que NO conviene hacer
- **Compensación automática del retroceso, auto-disparo rápido o apuntado automático.** Se consideran trampa y Garena castiga eso. Además Garena separa a los jugadores de emulador y ha suspendido cuentas por uso de emulador; jugar en un iPhone con teclado y mouse puede verse igual. Las macros (punto 20) deberían limitarse a lo que una persona podría hacer con dos dedos.

## Orden recomendado para implementar
1. Base técnica: Raw Input + cola sin pérdidas + envío a ritmo fijo + recentrado de cámara sin tirón (1, 7, problemas 3-4).
2. Movimiento: SOCD, caminar, rueda, tecla de pánico (4, 5, 6, 8).
3. Puntería: sensibilidad por mira, botón de disparo con apuntado, ajuste en vivo y asistente (2, 3, 9, 10, 11).
4. Comodidad: capas, combinaciones, mirada libre, plantillas, guía en pantalla, latencia (12-18).
5. Mando y macros (19-22).

## Fuentes
- BlueStacks, modo disparo: https://www.bluestacks.com/features/shooting-mode.html
- BlueStacks, sensibilidad en shooters: https://support.bluestacks.com/hc/en-us/articles/4402544985997-How-to-change-mouse-sensitivity-in-shooting-games-on-BlueStacks-5
- BlueStacks, Smart controls en Free Fire: https://support.bluestacks.com/hc/en-us/articles/11055358500109
- MEmu, Smart keymapping 2.0 Free Fire: https://www.memuplay.com/blog/?p=4361
- Microsoft, movimiento de mouse de alta definición (Raw Input): https://docs.microsoft.com/windows/win32/dxtecharts/taking-advantage-of-high-dpi-mouse-movement
- Godot, ratones de alta frecuencia en Windows: https://godotengine.org/article/fixing-high-polling-rate-mice-on-windows/
- PC Gamer, qué es SOCD / Snap Tap: https://www.pcgamer.com/hardware/gaming-keyboards/what-is-socd-snap-tap
- Corsair, SOCD: https://www.corsair.com/eu/en/explorer/gamer/keyboards/socd-what-exactly-is-it/
- Garena, emuladores con emparejamiento aparte: https://www.sportskeeda.com/free-fire/news-free-fire-emulators-players-now-separate-matchmaking-confirms-garena
- Garena, política de abuso: https://ffsupport.garena.com/hc/en-us/articles/4412928339866-Abuse-Policy
