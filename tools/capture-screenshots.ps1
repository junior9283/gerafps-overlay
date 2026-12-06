# Roda elevado: abre a cena de demonstração, inicia o GeraFPS com configurações de exemplo e captura prints.
# Uso (em um PowerShell como administrador): .\tools\capture-screenshots.ps1 -Exe artifacts\publish\GeraFPS.exe
param(
    [Parameter(Mandatory)][string]$Exe,
    [string]$OutDir = "$PSScriptRoot\..\docs\images",
    [string]$Log = "$PSScriptRoot\..\artifacts\capture.log"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -Namespace W -Name U -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, string title);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
public struct RECT { public int Left, Top, Right, Bottom; }
'@
[void][W.U]::SetProcessDPIAware()
New-Item -ItemType Directory -Force $OutDir, (Split-Path $Log) | Out-Null
"inicio $(Get-Date -Format s)" | Set-Content $Log

$settingsPath = Join-Path $env:APPDATA 'GeraFPS\settings.json'
New-Item -ItemType Directory -Force (Split-Path $settingsPath) | Out-Null
$backup = if (Test-Path $settingsPath) { Get-Content $settingsPath -Raw } else { $null }

function Save-Screen([string]$name, [System.Drawing.Rectangle]$rect) {
    $bmp = New-Object System.Drawing.Bitmap $rect.Width, $rect.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($rect.Location, [System.Drawing.Point]::Empty, $rect.Size, [System.Drawing.CopyPixelOperation]::SourceCopy)
    $g.Dispose(); $bmp.Save((Join-Path $OutDir $name), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "print $name" | Add-Content $Log
}
function Stop-App { Get-Process GeraFPS -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 800 }
function Start-App([hashtable]$settings) {
    Stop-App
    if ($settings) { $settings | ConvertTo-Json | Set-Content $settingsPath -Encoding UTF8 } else { Remove-Item $settingsPath -ErrorAction SilentlyContinue }
    if ($settings) { Start-Process $Exe -ArgumentList '--tray' } else { Start-Process $Exe }
}
function Focus-Demo { $h = [W.U]::FindWindow([NullString]::Value, 'GeraFPS Demo Scene'); if ($h -ne [IntPtr]::Zero) { [W.U]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [void][W.U]::SetForegroundWindow($h); [W.U]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero) } }

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$all = @('Fps','Low1','FrameTime','CpuLoad','CpuTemp','CpuClock','CpuPower','GpuLoad','GpuTemp','GpuHotSpot','GpuPower','Vram','Ram','ProcessName','Clock')
try {
    $demo = Start-Process powershell -ArgumentList '-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',"`"$PSScriptRoot\demo-scene.ps1`"",'-Seconds','70' -PassThru
    Start-Sleep 3

    Start-App @{ Metrics = $all; ShowFpsGraph = $true; FontSize = 16; Position = 'TopLeft' }
    Start-Sleep 2; Focus-Demo; Start-Sleep 10
    Save-Screen 'overlay-vertical.png' $screen

    Start-App @{ Metrics = @('Fps','Low1','FrameTime','CpuLoad','CpuTemp','GpuLoad','GpuTemp','Vram','Ram'); Horizontal = $true; FontSize = 15; Position = 'TopRight'; BackgroundOpacity = 0.4 }
    Start-Sleep 2; Focus-Demo; Start-Sleep 10
    Save-Screen 'overlay-horizontal.png' $screen

    Start-App @{ Metrics = @('Fps','CpuTemp','GpuTemp'); FontSize = 22; Position = 'BottomLeft'; LabelColor = '#FFD166'; BackgroundOpacity = 0.25 }
    Start-Sleep 2; Focus-Demo; Start-Sleep 8
    Save-Screen 'overlay-minimal.png' $screen

    # Primeiro uso: sem arquivo de configurações a janela de configurações abre sozinha.
    Start-App $null
    Start-Sleep 5
    $title = if ((Get-Culture).TwoLetterISOLanguageName -eq 'pt') { 'GeraFPS — Configurações' } else { 'GeraFPS — Settings' }
    $h = [W.U]::FindWindow([NullString]::Value, $title)
    if ($h -ne [IntPtr]::Zero) {
        $r = New-Object W.U+RECT; [void][W.U]::GetWindowRect($h, [ref]$r)
        Save-Screen 'settings.png' ([System.Drawing.Rectangle]::FromLTRB($r.Left, $r.Top, $r.Right, $r.Bottom))
    } else { "janela de configurações não encontrada" | Add-Content $Log }
}
catch { "ERRO: $_" | Add-Content $Log }
finally {
    Stop-App
    if ($demo -and -not $demo.HasExited) { $demo | Stop-Process -Force }
    if ($backup) { Set-Content $settingsPath $backup -Encoding UTF8 } else { Remove-Item $settingsPath -ErrorAction SilentlyContinue }
    "fim $(Get-Date -Format s)" | Add-Content $Log
}
