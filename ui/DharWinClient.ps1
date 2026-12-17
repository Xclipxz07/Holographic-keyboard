param(
    [string]$Ws = "ws://100.87.29.34:47200/remote",
    [switch]$CompileOnly
)

$ErrorActionPreference = "Stop"

$src = @'
using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DharWinClient
{
    public static class Runner
    {
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion U; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        static readonly Dictionary<string, ushort> Vk = BuildVk();

        static Dictionary<string, ushort> BuildVk()
        {
            var m = new Dictionary<string, ushort>();
            for (char c = 'A'; c <= 'Z'; c++) m["Key" + c] = (ushort)c;
            for (char c = '0'; c <= '9'; c++) m["Digit" + c] = (ushort)c;
            for (int f = 1; f <= 12; f++) m["F" + f] = (ushort)(0x6F + f);
            m["Escape"] = 0x1B; m["Tab"] = 0x09; m["CapsLock"] = 0x14;
            m["ShiftLeft"] = 0xA0; m["ShiftRight"] = 0xA1;
            m["ControlLeft"] = 0xA2; m["ControlRight"] = 0xA3;
            m["AltLeft"] = 0xA4; m["AltRight"] = 0xA5;
            m["MetaLeft"] = 0x5B; m["MetaRight"] = 0x5C;
            m["Space"] = 0x20; m["Enter"] = 0x0D; m["Backspace"] = 0x08;
            m["Delete"] = 0x2E; m["Insert"] = 0x2D; m["Home"] = 0x24;
            m["End"] = 0x23; m["PageUp"] = 0x21; m["PageDown"] = 0x22;
            m["ArrowLeft"] = 0x25; m["ArrowUp"] = 0x26; m["ArrowRight"] = 0x27; m["ArrowDown"] = 0x28;
            m["Minus"] = 0xBD; m["Equal"] = 0xBB; m["BracketLeft"] = 0xDB; m["BracketRight"] = 0xDD;
            m["Backslash"] = 0xDC; m["Semicolon"] = 0xBA; m["Quote"] = 0xDE;
            m["Comma"] = 0xBC; m["Period"] = 0xBE; m["Slash"] = 0xBF; m["Backquote"] = 0xC0;
            return m;
        }

        static void SendKey(ushort vk, bool up)
        {
            INPUT[] i = new INPUT[1];
            i[0].type = 1; i[0].U.ki.wVk = vk; i[0].U.ki.dwFlags = up ? 0x0002u : 0u;
            SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
        }

        static void SendMouse(uint flags, int dx, int dy, uint data)
        {
            INPUT[] i = new INPUT[1];
            i[0].type = 0; i[0].U.mi.dx = dx; i[0].U.mi.dy = dy; i[0].U.mi.mouseData = data; i[0].U.mi.dwFlags = flags;
            SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
        }

        static void Handle(string raw)
        {
            var msg = Json.Deserialize<Dictionary<string, object>>(raw);
            if (msg == null || !msg.ContainsKey("t")) return;
            string t = Convert.ToString(msg["t"]);
            if (t == "key")
            {
                string code = msg.ContainsKey("code") ? Convert.ToString(msg["code"]) : "";
                string action = msg.ContainsKey("action") ? Convert.ToString(msg["action"]) : "tap";
                ushort vk;
                if (!Vk.TryGetValue(code, out vk)) return;
                if (action == "down") SendKey(vk, false);
                else if (action == "up") SendKey(vk, true);
                else { SendKey(vk, false); SendKey(vk, true); }
            }
            else if (t == "mouse")
            {
                string action = msg.ContainsKey("action") ? Convert.ToString(msg["action"]) : "";
                int dx = msg.ContainsKey("dx") ? Convert.ToInt32(msg["dx"]) : 0;
                int dy = msg.ContainsKey("dy") ? Convert.ToInt32(msg["dy"]) : 0;
                if (action == "move") SendMouse(0x0001, dx, dy, 0);
                else if (action == "click") { SendMouse(0x0002, 0, 0, 0); SendMouse(0x0004, 0, 0, 0); }
                else if (action == "rclick") { SendMouse(0x0008, 0, 0, 0); SendMouse(0x0010, 0, 0, 0); }
                else if (action == "scroll") SendMouse(0x0800, 0, 0, (uint)(-dy * 4));
            }
        }

        public static void Run(string wsUrl)
        {
            using (var ws = new ClientWebSocket())
            {
                ws.ConnectAsync(new Uri(wsUrl), CancellationToken.None).Wait();
                string hello = Json.Serialize(new Dictionary<string, object> {
                    { "t", "hello" }, { "name", Environment.MachineName }, { "os", "win" }
                });
                byte[] hb = Encoding.UTF8.GetBytes(hello);
                ws.SendAsync(new ArraySegment<byte>(hb), WebSocketMessageType.Text, true, CancellationToken.None).Wait();
                Console.WriteLine("[DHAR-WIN] Connected to " + wsUrl);

                byte[] buf = new byte[4096];
                var sb = new StringBuilder();
                while (ws.State == WebSocketState.Open)
                {
                    var res = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
                    if (res.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, res.Count));
                    if (res.EndOfMessage)
                    {
                        Handle(sb.ToString());
                        sb.Clear();
                    }
                }
            }
        }
    }
}
'@

Add-Type -TypeDefinition $src -ReferencedAssemblies @("System.dll", "System.Core.dll", "System.Web.Extensions.dll")
if ($CompileOnly) { Write-Output "COMPILE_OK"; exit 0 }
[DharWinClient.Runner]::Run($Ws)
