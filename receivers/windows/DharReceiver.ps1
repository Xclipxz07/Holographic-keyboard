param(
    [string]$Ws = "",
    [string]$Bt = ""
)

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$cs = Join-Path $dir "DharReceiver.cs"
$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$winmd = "C:\Windows\System32\WinMetadata"

Add-Type -Path $cs -ReferencedAssemblies @(
    "System.dll",
    "System.Core.dll",
    "System.Runtime.dll",
    "System.Threading.Tasks.dll",
    "System.Web.Extensions.dll",
    "$winmd\Windows.Devices.winmd",
    "$winmd\Windows.Foundation.winmd",
    "$winmd\Windows.Networking.winmd",
    "$winmd\Windows.Storage.winmd"
)

$argList = @()
if ($Ws -ne "") { $argList += "--ws"; $argList += $Ws }
if ($Bt -ne "") { $argList += "--bt"; $argList += $Bt }

[DharReceiverWin.Program]::Main([string[]]$argList)
