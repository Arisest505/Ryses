param([string]$CertificateThumbprint = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$version = ([xml](Get-Content (Join-Path $root 'src\Ryses.App\Ryses.App.csproj') -Raw)).Project.PropertyGroup.Version
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist ('build-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$publish = Join-Path $stage 'publicar'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$icon = Join-Path $root 'assets\img\ryses-app.ico'
$source = Join-Path $PSScriptRoot 'setup\Setup.cs'
$versionFile = Join-Path $stage 'Version.cs'
'[assembly: System.Reflection.AssemblyVersion("' + $version + '.0")]' | Set-Content $versionFile
function Sign-Artifact($file) {
    if (!$CertificateThumbprint) { return }
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint"
    $signature = Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
    if ($signature.Status -ne 'Valid') { throw "Firma no válida: $file" }
}
try {
    foreach ($project in @('Ryses.App','Ryses.Driver')) {
        & dotnet publish (Join-Path $root "src\$project\$project.csproj") -c Release --no-restore -p:DebugType=None -p:DebugSymbols=false -o $publish
        if ($LASTEXITCODE -ne 0) { throw "No se pudo publicar $project" }
    }
    foreach ($file in Get-ChildItem $publish -File -Filter *.exe) { Sign-Artifact $file.FullName }
    & python (Join-Path $PSScriptRoot 'paquete.py') (Join-Path $dist "Ryses-$version.zip") $publish
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear actualización.' }
    $payload = Join-Path $stage 'payload.zip'
    & python (Join-Path $PSScriptRoot 'setup\payload.py') $root $publish $payload
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear contenido.' }
    $uninstall = Join-Path $stage 'uninstall.exe'
    $options = @('/nologo','/target:winexe','/platform:x64','/optimize+',"/win32icon:$icon",'/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
    & $compiler @options "/out:$uninstall" $source $versionFile
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar desinstalador.' }
    Sign-Artifact $uninstall
    $output = Join-Path $dist "Ryses-Setup-$version.exe"
    & $compiler @options "/out:$output" "/resource:$payload,payload.zip" "/resource:$uninstall,uninstall.exe" $source $versionFile
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar instalador.' }
    Sign-Artifact $output
    Get-FileHash -Algorithm SHA256 -LiteralPath $output
} finally {
    $resolved = (Resolve-Path -LiteralPath $stage).Path
    if ($resolved.StartsWith((Resolve-Path $dist).Path + '\build-', [StringComparison]::OrdinalIgnoreCase)) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
