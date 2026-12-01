$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'Birdcage\app'
$shortcutPath = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Birdcage.lnk'
$programFilesHelper = Join-Path $env:ProgramFiles 'Birdcage\Helper\Birdcage.Helper.exe'

Write-Host "Stopping Birdcage..."
Get-Process -Name 'Birdcage' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

# Remove Launch-at-Startup registry entry if present
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Get-ItemProperty -Path $runKey -Name 'Birdcage' -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $runKey -Name 'Birdcage' -ErrorAction SilentlyContinue
    Write-Host "Removed Windows startup entry."
}

# Remove BirdcageHosts Windows Service and unblock hosts if helper is installed
if ((Get-Service -Name 'BirdcageHosts' -ErrorAction SilentlyContinue) -or (Test-Path $programFilesHelper)) {
    Write-Host "Removing BirdcageHosts Windows Service and unblocking hosts (UAC prompt)..."
    $helperToRun = if (Test-Path $programFilesHelper) { $programFilesHelper } else { Join-Path $installDir 'Birdcage.Helper.exe' }
    if (Test-Path $helperToRun) {
        Start-Process -FilePath $helperToRun -ArgumentList '--uninstall-service --unblock' -Verb RunAs -Wait
    }
}

if (Test-Path $shortcutPath) {
    Remove-Item -Force $shortcutPath
    Write-Host "Removed Start Menu shortcut."
}

if (Test-Path $installDir) {
    Remove-Item -Recurse -Force $installDir
    Write-Host "Removed $installDir."
}

Write-Host "Birdcage uninstalled."
