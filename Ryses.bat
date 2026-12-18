@echo off
chcp 65001 >nul
title Ryses
cd /d "%~dp0publicar"
rem Si hay una version nueva esperando (archivos .nuevo), se instala antes de abrir
if exist "Ryses.dll.nuevo" (
  move /Y "Ryses.dll.nuevo" "Ryses.dll" >nul 2>&1 || goto :abierta
  if exist "Ryses.exe.nuevo" move /Y "Ryses.exe.nuevo" "Ryses.exe" >nul 2>&1
)
start "" "Ryses.exe"
exit /b
:abierta
echo.
echo  Ryses sigue abierto. Cierralo (tambien desde la bandeja) y vuelve a abrir Ryses.bat
echo  para instalar la version nueva.
echo.
pause
