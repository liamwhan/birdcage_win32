param(
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$installDir = Join-Path $env:LOCALAPPDATA 'Birdcage\app'
$appProj = Join-Path $repoRoot 'src\Birdcage.App\Birdcage.App.csproj'
$helperProj = Join-Path $repoRoot 'src\Birdcage.Helper\Birdcage.Helper.csproj'

Write-Host "Stopping any running Birdcage instance..."
Get-Process -Name 'Birdcage' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

Write-Host "Building Birdcage.Helper (Release)..."
dotnet publish $helperProj -c Release -o $installDir --nologo | Out-Host

Write-Host "Building Birdcage.App (Release)..."
dotnet publish $appProj -c Release -o $installDir --nologo | Out-Host

# Create Start Menu shortcut
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$shortcutPath = Join-Path $startMenuDir 'Birdcage.lnk'
$exePath = Join-Path $installDir 'Birdcage.exe'

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = 'Birdcage — Cage X/Twitter with an unskippable Walk of Shame'
$shortcut.Save()

Write-Host "Installed Birdcage to $installDir"
Write-Host "Start Menu shortcut created at $shortcutPath"

if (-not $NoLaunch) {
    Write-Host "Launching Birdcage..."
    Start-Process -FilePath $exePath
}
