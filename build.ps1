# Gera o instalador MSI: testes -> publish self-contained -> WiX.
# Uso: .\build.ps1 [-Version 1.4.0]
param([string]$Version = "1.4.0")
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$publish = Join-Path $root "artifacts\publish"
$msi = Join-Path $root "artifacts\GeraFPS-Setup-$Version-x64.msi"

dotnet test "$root\tests\GeraFps.Tests" -c Release --nologo
if ($LASTEXITCODE) { throw "Testes falharam" }

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish "$root\src\GeraFps" -c Release -o $publish -p:Version=$Version -p:DebugType=none --nologo
if ($LASTEXITCODE) { throw "Publish falhou" }

# Extensões do WiX na mesma versão da ferramenta instalada (dotnet tool install --global wix).
$wixVersion = (wix --version).Split('+')[0]
foreach ($ext in "WixToolset.UI.wixext", "WixToolset.Util.wixext") { wix extension add -g "$ext/$wixVersion" | Out-Null }

Push-Location "$root\installer"
try {
    wix build Package.wxs -arch x64 -culture pt-BR -d Version=$Version -bindpath "publish=$publish" `
        -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -o $msi
    if ($LASTEXITCODE) { throw "WiX falhou" }
} finally { Pop-Location }

Write-Host "MSI gerado: $msi"
