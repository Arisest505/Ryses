$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet build tests/Ryses.Tests.csproj -m:1 -c Release --nologo
    if ($LASTEXITCODE) { throw 'Error de compilación' }
    & .\engine\runtime\python.exe -B -X utf8 tests/test_motor.py
    if ($LASTEXITCODE) { throw 'Fallo en el motor' }
    dotnet tests/bin/Release/net10.0-windows/Ryses.Tests.dll
    if ($LASTEXITCODE) { throw 'Fallo en las pruebas locales' }
    foreach ($proyecto in 'Ryses.App','Ryses.Driver') {
        dotnet publish "src/$proyecto" -c Release --no-restore --no-build -p:DebugType=None -p:DebugSymbols=false -o publicar
        if ($LASTEXITCODE) { throw "Error en $proyecto" }
    }
    & .\engine\runtime\python.exe -B -X utf8 scripts/paquete.py
    if ($LASTEXITCODE) { throw 'Fallo al empaquetar' }
    $v = ([xml](Get-Content src/Ryses.App/Ryses.App.csproj -Raw)).Project.PropertyGroup.Version
    dotnet tests/bin/Release/net10.0-windows/Ryses.Tests.dll "dist/Ryses-$v.zip"
    if ($LASTEXITCODE) { throw 'ZIP inválido' }
} finally { Pop-Location }
