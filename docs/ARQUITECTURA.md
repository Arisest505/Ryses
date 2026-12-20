# Arquitectura de escritorio · 0.2.6

- App y MainWindow cargan recursos WPF y coordinan el cierre. Controlador enlaza configuración, suscripción, estado de conexión y vistas.
- MotorIphone inicia engine/runtime/python.exe con puente_iphone.py. El proceso recibe órdenes por stdin y envía eventos JSON por stdout. Al recibir q o fin de entrada cancela la conexión y ejecuta el cierre. El supervisor tiene un límite de 8,5 segundos para procesos bloqueados.
- Main usa video_iphone.py. Legacy usa video_legado.py, video_qt.py y winusb_qt.py. El ayudante de Windows prepara WinUSB mediante una tarea autorizada. El motor no solicita reinicios USB automáticos. Los tiempos experimentales RYSES_REUSO_MS y RYSES_TOQUE_MS admiten de 0 a 200 ms. Se mantienen 50 y 30 ms por defecto.
- Transmision usa el scrcpy incluido. CanalMapeador envía los controles. Almacen guarda configuración y perfiles en la carpeta local del usuario.
- Actualizador descarga el ZIP, verifica su huella y abre el instalador. Respaldo verifica la copia y gestiona el retorno. Consulta EMPAQUETADO.md.
- index.html, consola.html, assets/js y assets/css son referencias históricas. Android sigue fuera del alcance de esta validación.
