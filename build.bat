@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
set WINMD=C:\Windows\System32\WinMetadata

"%CSC%" /nologo /optimize+ /platform:x64 /target:exe /out:"%~dp0DharKeyboard.exe" ^
  /r:"%FX%\System.dll" ^
  /r:"%FX%\System.Core.dll" ^
  /r:"%FX%\System.Web.Extensions.dll" ^
  /r:"%FX%\System.Runtime.dll" ^
  /r:"%FX%\System.Threading.Tasks.dll" ^
  /r:"%FX%\System.Runtime.WindowsRuntime.dll" ^
  /r:"%FX%\System.Runtime.InteropServices.WindowsRuntime.dll" ^
  /r:"%WINMD%\Windows.Devices.winmd" ^
  /r:"%WINMD%\Windows.Foundation.winmd" ^
  /r:"%WINMD%\Windows.Networking.winmd" ^
  /r:"%WINMD%\Windows.Storage.winmd" ^
  "%~dp0host\DharHost.cs"

if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Compilation failed.
    exit /b %ERRORLEVEL%
)
echo [OK] Built DharKeyboard.exe
