param(
    [switch]$NoBrowser
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

# 0. If host is already running on 47200, just open the UI window and exit cleanly
try {
    $ping = Invoke-WebRequest -Uri "http://localhost:47200/api/status" -UseBasicParsing -TimeoutSec 1
    if ($ping.StatusCode -eq 200) {
        if (-not $NoBrowser) {
            Start-Process "msedge" "--new-window --app=http://localhost:47200/ --window-size=1360,780"
        }
        exit 0
    }
} catch {}

# 1. Load Pure .NET HTTP/WebSocket/SendInput Core In-Memory (Smart App Control friendly)
$coreSrc = Get-Content -Raw (Join-Path $root "host\DharCore.cs")
Add-Type -TypeDefinition $coreSrc -ReferencedAssemblies @("System.dll", "System.Core.dll", "System.Web.Extensions.dll")

# 2. Load WinRT Types for Bluetooth RFCOMM SPP
Add-Type -AssemblyName System.Runtime.WindowsRuntime
[Windows.Devices.Bluetooth.BluetoothAdapter, Windows.Devices.Bluetooth, ContentType=WindowsRuntime] | Out-Null
[Windows.Devices.Bluetooth.Rfcomm.RfcommServiceProvider, Windows.Devices.Bluetooth, ContentType=WindowsRuntime] | Out-Null
[Windows.Devices.Bluetooth.Rfcomm.RfcommServiceId, Windows.Devices.Bluetooth, ContentType=WindowsRuntime] | Out-Null
[Windows.Devices.Radios.Radio, Windows.Devices.Radios, ContentType=WindowsRuntime] | Out-Null
[Windows.Networking.Sockets.StreamSocketListener, Windows.Networking.Sockets, ContentType=WindowsRuntime] | Out-Null
[Windows.Storage.Streams.DataWriter, Windows.Storage.Streams, ContentType=WindowsRuntime] | Out-Null
[Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime] | Out-Null

$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
})[0]
$asTaskAction = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction'
})[0]

function Await-Op($WinRtTask, $ResultType) {
    $asTask = $asTaskGeneric.MakeGenericMethod($ResultType)
    $netTask = $asTask.Invoke($null, @($WinRtTask))
    $netTask.Wait(-1) | Out-Null
    $netTask.Result
}

function Await-Act($WinRtAct) {
    $netTask = $asTaskAction.Invoke($null, @($WinRtAct))
    $netTask.Wait(-1) | Out-Null
}

function Format-BtAddr([uint64]$addr) {
    $b = [BitConverter]::GetBytes($addr)
    return ("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}" -f $b[5], $b[4], $b[3], $b[2], $b[1], $b[0])
}

$script:BtWriters = [System.Collections.Concurrent.ConcurrentDictionary[string, object]]::new()
$script:RfcommProvider = $null
$script:RfcommListener = $null

function Start-BtRfcomm {
    try {
        $adapter = Await-Op ([Windows.Devices.Bluetooth.BluetoothAdapter]::GetDefaultAsync()) ([Windows.Devices.Bluetooth.BluetoothAdapter])
        if (-not $adapter) {
            [DharKeyboard.Core]::UpdateBtStatus("No Bluetooth Adapter", "", $false)
            return $false
        }
        $addr = Format-BtAddr $adapter.BluetoothAddress
        if (-not $adapter.IsClassicSupported) {
            [DharKeyboard.Core]::UpdateBtStatus("Classic BT Unsupported", $addr, $false)
            return $false
        }
        $radio = Await-Op ($adapter.GetRadioAsync()) ([Windows.Devices.Radios.Radio])
        if (-not $radio -or $radio.State -ne [Windows.Devices.Radios.RadioState]::On) {
            [DharKeyboard.Core]::UpdateBtStatus("Bluetooth Radio OFF (Turn ON in Settings)", $addr, $false)
            return $false
        }

        return [DharKeyboard.BtRfcommServer]::Start($addr)
    } catch {
        [DharKeyboard.Core]::UpdateBtStatus("BT Setup Error: $($_.Exception.Message)", "", $false)
        return $false
    }
}

[DharKeyboard.Core]::OnBtSendLine = [Action[string]]{
    param([string]$line)
    foreach ($kv in $script:BtWriters.ToArray()) {
        try {
            $w = $kv.Value
            $w.WriteString($line + "`n")
            $null = Await-Op ($w.StoreAsync()) ([uint32])
        } catch {}
    }
}

[DharKeyboard.Core]::OnBtRefreshRequest = [Action]{
    $null = Start-BtRfcomm
}

[DharKeyboard.Core]::OnBtEnableRequest = [Action]{
    try {
        $acc = Await-Op ([Windows.Devices.Radios.Radio]::RequestAccessAsync()) ([Windows.Devices.Radios.RadioAccessStatus])
        if ($acc -eq [Windows.Devices.Radios.RadioAccessStatus]::Allowed) {
            $ad = Await-Op ([Windows.Devices.Bluetooth.BluetoothAdapter]::GetDefaultAsync()) ([Windows.Devices.Bluetooth.BluetoothAdapter])
            if ($ad) {
                $r = Await-Op ($ad.GetRadioAsync()) ([Windows.Devices.Radios.Radio])
                if ($r) { $null = Await-Op ($r.SetStateAsync([Windows.Devices.Radios.RadioState]::On)) ([Windows.Devices.Radios.RadioAccessStatus]) }
            }
        }
    } catch {}
    $null = Start-BtRfcomm
}

$uiDir = Join-Path $root "ui"
Write-Host "[DHAR-HOST] Starting DHAR Holographic Keyboard on http://localhost:47200/"
[DharKeyboard.Core]::Start($uiDir, (-not $NoBrowser))
$btOk = Start-BtRfcomm

try {
    while ([DharKeyboard.Core]::Running) {
        if (-not $btOk) {
            $btOk = Start-BtRfcomm
        }
        if ([DharKeyboard.Core]::IsBrowserExited()) {
            break
        }
        Start-Sleep -Seconds 2
    }
} finally {
    [DharKeyboard.Core]::Stop()
    if ($script:RfcommProvider) { try { $script:RfcommProvider.StopAdvertising() } catch {} }
    if ($script:RfcommListener) { try { $script:RfcommListener.Dispose() } catch {} }
}
