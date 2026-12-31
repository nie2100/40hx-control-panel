param(
    [string]$OutFile = ""
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) {
    throw "csc.exe not found. Install .NET Framework 4.x or build on Windows with the built-in compiler."
}
$src = Join-Path $root 'src\40hx-gui.cs'
$manifest = Join-Path $root 'src\40hx.manifest'
$icon = Join-Path $root 'src\40hx-app.ico'
if (-not (Test-Path $src)) { throw "Source not found: $src" }
if (-not (Test-Path $manifest)) { throw "Manifest not found: $manifest" }
if (-not (Test-Path $icon)) { throw "Icon not found: $icon" }
if ([string]::IsNullOrWhiteSpace($OutFile)) {
    $OutFile = Join-Path $root '40HX Control Panel.exe'
}

& $csc /nologo /target:winexe "/out:$OutFile" "/win32manifest:$manifest" `
    "/win32icon:$icon" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $src
if ($LASTEXITCODE -ne 0) {
    throw "csc failed with exit code $LASTEXITCODE"
}
Write-Host "Built: $OutFile"
