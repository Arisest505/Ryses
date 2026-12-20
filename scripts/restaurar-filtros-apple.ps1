# Restaura los filtros UMDF que appleusb.inf exige en la interfaz usbmux (MI_01).
# El preparador antiguo de Ryses los quitaba y Apple Devices dejaba de ver el iPhone.
# Ejecutar como Administrador.
$ErrorActionPreference = 'Stop'
$log = Join-Path $env:TEMP 'restaurar_filtros_log.txt'
function Escribir([string]$texto) {
    Write-Host $texto
    Add-Content -Path $log -Value $texto -ErrorAction SilentlyContinue
}
Set-Content -Path $log -Value 'Inicio' -ErrorAction SilentlyContinue

$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) {
    Escribir 'ERROR: ejecuta este script como Administrador.'
    throw 'Ejecuta este script como Administrador.'
}

$raiz = 'HKLM:\SYSTEM\CurrentControlSet\Enum\USB\VID_05AC&PID_12A8&MI_01'
$instancias = @(Get-ChildItem $raiz -ErrorAction SilentlyContinue)
if ($instancias.Count -eq 0) {
    Escribir 'ERROR: no se encontró MI_01. Conecta el iPhone con cable de datos.'
    throw 'No se encontró la interfaz usbmux del iPhone (MI_01). Conecta el iPhone con cable de datos.'
}

# Igual que appleusb.inf -> [AppleUsbMux_AddReg.HW]
$filtros = @('WUDFRd', 'AppleKmdfFilter')
foreach ($instancia in $instancias) {
    Set-ItemProperty -Path $instancia.PSPath -Name 'UpperFilters' -Value $filtros -Type MultiString
    Escribir "Filtros restaurados en $($instancia.PSChildName): $($filtros -join ',')"
}

Escribir 'Listo. Desconecta y vuelve a conectar el cable del iPhone.'
