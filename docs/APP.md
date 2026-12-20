# Ryses para Windows · 0.2.6 en validación

La aplicación usa WPF y .NET Desktop Runtime 10 en Windows x64. Para compilar se necesita el SDK 10. La interfaz se construye con XAML. Los HTML de la raíz pertenecen al prototipo.

1. Abre Ryses desde la carpeta completa. Desbloquea un único iPhone y acepta la confianza del equipo. Comprueba primero su detección en Dispositivos Apple.
2. Usa Main para iOS 27 o posterior. Para Legacy, necesitas Plus desde iOS 27. En iOS 17.4 a 26 se permite Legacy sin Plus. Si aún se desconoce la versión, conecta el equipo para identificarlo.
3. En Conexión, pulsa **Preparar esta PC** y revisa la solicitud de Windows. Si el ayudante instalado es diferente se requiere una nueva preparación. Selecciona Legacy después de prepararlo.
4. Pulsa **Ver mi iPhone**. F1 alterna el mapeador. Si falta imagen, desbloquea el iPhone y pulsa Reintentar. Un fallo de imagen conserva el modo. Perder la elegibilidad de Plus en iOS 27 o posterior devuelve la conexión a Main.
5. Para terminar, pausa o cierra Ryses. El motor intenta desactivar QuickTime. Si falla la detección, reconecta el cable. **Restaurar Apple** detiene el motor y solicita a Windows volver a enumerar interfaces que esta versión identifica como suyas. No reconstruye filtros de versiones antiguas. Verifica después con Dispositivos Apple.

Información permite buscar una actualización y volver al respaldo de una actualización realizada por el nuevo instalador. La vuelta conserva los ajustes actuales y puede requerir preparar de nuevo el ayudante. Los registros detallados se inician desactivados en configuraciones nuevas. No compartas config.json, claves, correo, códigos de equipo ni registros sin revisar.
