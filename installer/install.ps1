param(
    [switch]$NoFirewall,
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"
$srcDir = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$installDir = Join-Path $env:LOCALAPPDATA "Programs\DharKeyboard"

Write-Host ""
Write-Host "  DHAR // HOLOGRAPHIC TOUCH KEYBOARD INSTALLER" -ForegroundColor Cyan
Write-Host "  Note: Works best on a Windows 11 touchscreen device." -ForegroundColor Gray
Write-Host "  Installing to: $installDir" -ForegroundColor Gray
Write-Host ""

if (-not (Test-Path $installDir)) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
}

$itemsToCopy = @(
    "DharKeyboard(Use this).bat",
    "DharKeyboard.ps1",
    "DharKeyboard.exe",
    "build.bat",
    "README.md",
    "host",
    "ui",
    "receivers",
    "hardware"
)

foreach ($item in $itemsToCopy) {
    $srcPath = Join-Path $srcDir $item
    if (Test-Path $srcPath) {
        $dstPath = Join-Path $installDir $item
        if (Test-Path $srcPath -PathType Container) {
            Copy-Item -Path $srcPath -Destination $dstPath -Recurse -Force
        } else {
            Copy-Item -Path $srcPath -Destination $dstPath -Force
        }
        Write-Host "  [+] Copied $item" -ForegroundColor DarkGray
    }
}

# Create Desktop and Start Menu shortcuts
$wsh = New-Object -ComObject WScript.Shell
$launcher = Join-Path $installDir "DharKeyboard(Use this).bat"
$desktopLnk = Join-Path ([Environment]::GetFolderPath("Desktop")) "DHAR Keyboard.lnk"
$startDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$startLnk = Join-Path $startDir "DHAR Keyboard.lnk"

foreach ($lnkPath in @($desktopLnk, $startLnk)) {
    $sc = $wsh.CreateShortcut($lnkPath)
    $sc.TargetPath = $launcher
    $sc.WorkingDirectory = $installDir
    $sc.Description = "DHAR Holographic Touch Keyboard (Best on Touchscreen)"
    $sc.Save()
}
Write-Host "  [+] Created Desktop & Start Menu shortcuts" -ForegroundColor Green

# Write clean Uninstall script inside install directory
$uninstallScript = @"
@echo off
echo Removing DHAR Keyboard...
del "%USERPROFILE%\Desktop\DHAR Keyboard.lnk" 2>nul
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\DHAR Keyboard.lnk" 2>nul
rmdir /s /q "$installDir"
echo Uninstalled DHAR Keyboard.
pause
"@
Set-Content -Path (Join-Path $installDir "Uninstall.bat") -Value $uninstallScript -Encoding ASCII

# Optional Windows Firewall rule for LAN WebSocket (port 47200)
if (-not $NoFirewall) {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if ($isAdmin) {
        try {
            $existing = Get-NetFirewallRule -DisplayName "DharKeyboard47200" -ErrorAction SilentlyContinue
            if (-not $existing) {
                New-NetFirewallRule -DisplayName "DharKeyboard47200" -Direction Inbound -Protocol TCP -LocalPort 47200 -Action Allow -Profile Any | Out-Null
            }
            Write-Host "  [+] Firewall rule DharKeyboard47200 ready (TCP 47200)" -ForegroundColor Green
        } catch {
            Write-Host "  [!] Skipped firewall rule: $($_.Exception.Message)" -ForegroundColor Yellow
        }
    } else {
        Write-Host "  [i] Tip: To use LAN WebSocket from other devices, run PowerShell as Admin:" -ForegroundColor Yellow
        Write-Host "      New-NetFirewallRule -DisplayName 'DharKeyboard47200' -Direction Inbound -Protocol TCP -LocalPort 47200 -Action Allow -Profile Any" -ForegroundColor DarkYellow
    }
}

Write-Host ""
Write-Host "  [OK] DHAR Keyboard installed successfully!" -ForegroundColor Cyan
if (-not $Quiet) {
    $ans = Read-Host "  Launch DHAR Keyboard now? (Y/n)"
    if ($ans -eq "" -or $ans -match "^[Yy]") {
        Start-Process -FilePath $launcher -WorkingDirectory $installDir
    }
}

