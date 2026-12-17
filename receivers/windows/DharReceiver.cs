using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace DharReceiverWin
{
    public static class Program
    {
        private static readonly Guid SppUuid = new Guid("00001101-0000-1000-8000-00805F9B34FB");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static void Main(string[] args)
        {
            Console.Title = "DHAR RECEIVER // WINDOWS TARGET";
            string wsUrl = null;
            string btFilter = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--ws" && i + 1 < args.Length) wsUrl = args[++i];
                else if (args[i] == "--bt" && i + 1 < args.Length) btFilter = args[++i];
            }

            if (!string.IsNullOrEmpty(wsUrl))
            {
                RunWebSocket(wsUrl);
            }
            else
            {
                RunBluetooth(btFilter);
            }
        }

        private static T AwaitOp<T>(IAsyncOperation<T> op)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            op.Completed = delegate { done.Set(); };
            done.WaitOne();
            done.Dispose();
            return op.GetResults();
        }

        private static void AwaitAct(IAsyncAction act)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            act.Completed = delegate { done.Set(); };
            done.WaitOne();
            done.Dispose();
            act.GetResults();
        }

        private static void RunBluetooth(string btFilter)
        {
            Console.WriteLine("[DHAR-RX] Scanning paired Bluetooth SPP services...");
            string selector = RfcommDeviceService.GetDeviceSelector(RfcommServiceId.FromUuid(SppUuid));
            DeviceInformationCollection devices = AwaitOp(DeviceInformation.FindAllAsync(selector));

            if (devices.Count == 0)
            {
                Console.WriteLine("[DHAR-RX] No paired Bluetooth SPP devices found.");
                Console.WriteLine("[DHAR-RX] Pair with your ThinkPad in Windows Bluetooth Settings first, or use --ws ws://<IP>:47200/remote");
                return;
            }

            DeviceInformation chosen = null;
            for (int i = 0; i < devices.Count; i++)
            {
                DeviceInformation d = devices[i];
                Console.WriteLine(string.Format("  [{0}] {1} ({2})", i, d.Name, d.Id));
                if (!string.IsNullOrEmpty(btFilter) &&
                    (d.Name.IndexOf(btFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     d.Id.IndexOf(btFilter, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    chosen = d;
                }
            }

            if (chosen == null)
            {
                if (devices.Count == 1)
                {
                    chosen = devices[0];
                }
                else
                {
                    Console.Write("Select device index [0]: ");
                    string line = Console.ReadLine();
                    int idx = 0;
                    int.TryParse(line, out idx);
                    if (idx < 0 || idx >= devices.Count) idx = 0;
                    chosen = devices[idx];
                }
            }

            RfcommDeviceService service = AwaitOp(RfcommDeviceService.FromIdAsync(chosen.Id));
            if (service == null)
            {
                Console.WriteLine("[DHAR-RX] Could not open RFCOMM service. Ensure device is paired.");
                return;
            }

            StreamSocket socket = new StreamSocket();
            AwaitAct(socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName, SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication));

            DataWriter writer = new DataWriter(socket.OutputStream);
            string hello = Json.Serialize(new Dictionary<string, object> {
                { "t", "hello" },
                { "name", Environment.MachineName },
                { "os", "win" }
            });
            writer.WriteString(hello + "\n");
            AwaitOp<uint>((IAsyncOperation<uint>)writer.StoreAsync());

            Console.WriteLine("[DHAR-RX] Connected over Bluetooth to " + chosen.Name + "! Receiving Dhar keystrokes...");

            DataReader reader = new DataReader(socket.InputStream);
            reader.InputStreamOptions = InputStreamOptions.Partial;
            StringBuilder buf = new StringBuilder();
            while (true)
            {
                uint n = AwaitOp<uint>((IAsyncOperation<uint>)reader.LoadAsync(1024));
                if (n == 0) break;
                buf.Append(reader.ReadString(n));
                while (true)
                {
                    string s = buf.ToString();
                    int nl = s.IndexOf('\n');
                    if (nl < 0) break;
                    string line = s.Substring(0, nl).Trim();
                    buf.Remove(0, nl + 1);
                    if (line.Length > 0) HandlePacket(line);
                }
            }
        }

        private static void RunWebSocket(string wsUrl)
        {
            Console.WriteLine("[DHAR-RX] Connecting via LAN WebSocket: " + wsUrl);
            ClientWebSocket ws = new ClientWebSocket();
            ws.ConnectAsync(new Uri(wsUrl), CancellationToken.None).Wait();

            string hello = Json.Serialize(new Dictionary<string, object> {
                { "t", "hello" },
                { "name", Environment.MachineName },
                { "os", "win" }
            });
            byte[] hb = Encoding.UTF8.GetBytes(hello);
            ws.SendAsync(new ArraySegment<byte>(hb), WebSocketMessageType.Text, true, CancellationToken.None).Wait();
            Console.WriteLine("[DHAR-RX] Connected via LAN! Receiving Dhar keystrokes...");

            byte[] rx = new byte[16384];
            while (ws.State == WebSocketState.Open)
            {
                WebSocketReceiveResult res = ws.ReceiveAsync(new ArraySegment<byte>(rx), CancellationToken.None).Result;
                if (res.MessageType == WebSocketMessageType.Close) break;
                string msg = Encoding.UTF8.GetString(rx, 0, res.Count);
                HandlePacket(msg);
            }
        }

        private static void HandlePacket(string jsonLine)
        {
            try
            {
                Dictionary<string, object> msg = Json.Deserialize<Dictionary<string, object>>(jsonLine);
                if (msg != null && msg.ContainsKey("t")) InputInjector.Inject(msg);
            }
            catch { }
        }
    }

    internal static class InputInjector
    {
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public InputUnion U; }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        private static readonly Dictionary<string, ushort> VkMap = BuildVkMap();

        private static Dictionary<string, ushort> BuildVkMap()
        {
            Dictionary<string, ushort> m = new Dictionary<string, ushort>();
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

        public static void Inject(Dictionary<string, object> msg)
        {
            string t = Convert.ToString(msg["t"]);
            if (t == "key")
            {
                string code = msg.ContainsKey("code") ? Convert.ToString(msg["code"]) : "";
                string action = msg.ContainsKey("action") ? Convert.ToString(msg["action"]) : "tap";
                ushort vk;
                if (!VkMap.TryGetValue(code, out vk)) return;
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

        private static void SendKey(ushort vk, bool up)
        {
            INPUT[] i = new INPUT[1];
            i[0].type = 1;
            i[0].U.ki.wVk = vk;
            i[0].U.ki.dwFlags = up ? 0x0002u : 0u;
            SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendMouse(uint flags, int dx, int dy, uint data)
        {
            INPUT[] i = new INPUT[1];
            i[0].type = 0;
            i[0].U.mi.dx = dx; i[0].U.mi.dy = dy; i[0].U.mi.mouseData = data; i[0].U.mi.dwFlags = flags;
            SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
