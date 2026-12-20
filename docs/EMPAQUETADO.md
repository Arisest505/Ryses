# Preparar el candidato de Windows

Desde una copia de trabajo limpia, ejecuta `.\scripts\verificar.ps1` con PowerShell, SDK .NET 10 y el runtime Python incluido. El script compila, prueba, actualiza los artefactos de publicar en esa copia y verifica dist/Ryses-0.2.6.zip. No sube nada.

## Paquete inicial

La instalación inicial requiere Windows x64, .NET Desktop Runtime 10, publicar, el motor con runtime completo, bin/scrcpy, recursos, lanzador, notas y avisos de terceros. Falta certificar el paquete inicial en una máquina limpia. No distribuir la carpeta de desarrollo ni el parche interno.

## Actualización incremental

El script paquete.py usa una lista explícita de archivos. Se excluyen documentación interna, pruebas, registros, perfiles, símbolos, HTML, runtime y bin. Cambios en dependencias exigen preparar una distribución completa. La actualización espera el tag vX.Y.Z y Ryses-X.Y.Z.zip con digest SHA-256 de GitHub. El digest comprueba integridad contra los metadatos de la misma fuente. Quedan pendientes firma de editor y verificación independiente de procedencia.

El instalador comprueba el contenido y guarda los archivos a sustituir en %LOCALAPPDATA%\Ryses\respaldos por instalación. Conserva el respaldo anterior hasta verificar la nueva copia. Solo puede volver a estados capturados por este mecanismo. No cubre cambios en datos del usuario ni garantiza recuperación tras un corte eléctrico. No aplicar sobre un repositorio de trabajo.

Antes de liberar, revisar VALIDACION.md, licencia, fuentes correspondientes, avisos y firma de los binarios. Verificar actualización y regreso en una instalación descartable usando dos versiones diferentes.
