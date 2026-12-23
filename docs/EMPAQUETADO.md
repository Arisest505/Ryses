# Preparar el candidato de Windows

Desde una copia de trabajo limpia, ejecuta `.\scripts\verificar.ps1` con PowerShell, SDK .NET 10 y el runtime Python incluido. El script compila, prueba, actualiza los artefactos de publicar en esa copia y verifica dist/Ryses-<versión>.zip. No sube nada.

## Paquete inicial

Genera el EXE propio con `.\scripts\instalador.ps1`. La interfaz del instalador usa .NET Framework 4.x incluido en Windows 10/11; el contenido de ejecución va en un ZIP embebido, no necesita 7-Zip. El programa principal usa .NET Desktop Runtime 10 x64: el instalador comprueba que exista y, si falta, abre la descarga oficial antes de instalar. Instala por usuario en %LOCALAPPDATA%\Programs\Ryses, registra el producto y el desinstalador, crea Inicio y opcionalmente Escritorio. La instalación completa prepara los archivos en una carpeta temporal y sustituye la carpeta anterior tras extraerlos, con respaldo si falla. Los perfiles y configuración personales quedan fuera de la instalación. Para migrar desde 7z SFX, ejecutar una vez el nuevo Setup. El actualizador ZIP sigue siendo compatible con versiones anteriores; una instalación registrada actualiza también su DisplayVersion.

Para firmar, usar `.\scripts\instalador.ps1 -CertificateThumbprint <huella>` con un certificado Authenticode válido instalado en CurrentUser/My. Sin certificado se genera un candidato sin firma.

Para la web, enlaza el asset `Ryses-Setup-<versión>.exe` adjunto al release. No uses el ZIP/TAR automático de "Source code" de GitHub. El archivo `Ryses-<versión>.zip` se conserva aparte para el actualizador incremental y no sustituye al instalador inicial. Falta certificar el instalador en una máquina limpia y verificar firma y procedencia de binarios antes de distribuirlo.

## Actualización incremental

El script paquete.py usa una lista explícita de archivos. Se excluyen documentación interna, pruebas, registros, perfiles, símbolos, HTML, runtime y bin. Admite una carpeta de publicación candidata como segundo argumento para generar el ZIP sin reemplazar los ejecutables locales. Cambios en dependencias exigen preparar una distribución completa. La actualización espera el tag vX.Y.Z y Ryses-X.Y.Z.zip con digest SHA-256 de GitHub. El digest comprueba integridad contra los metadatos de la misma fuente. Quedan pendientes firma de editor y verificación independiente de procedencia.

El instalador comprueba el contenido y guarda los archivos a sustituir en %LOCALAPPDATA%\Ryses\respaldos por instalación. Conserva el respaldo anterior hasta verificar la nueva copia. Solo puede volver a estados capturados por este mecanismo. No cubre cambios en datos del usuario ni garantiza recuperación tras un corte eléctrico. No aplicar sobre un repositorio de trabajo.

Antes de liberar, revisar VALIDACION.md, licencia, fuentes correspondientes, avisos y firma de los binarios. Verificar actualización y regreso en una instalación descartable usando dos versiones diferentes.

