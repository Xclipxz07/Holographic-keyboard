using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DharKeyboard
{
    public static class Core
    {
        private const int HttpPort = 47200;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        private static readonly ConcurrentDictionary<string, UiClient> UiClients = new ConcurrentDictionary<string, UiClient>();
        private static readonly ConcurrentDictionary<string, RemoteClient> RemoteClients = new ConcurrentDictionary<string, RemoteClient>();

        public static volatile bool Running = true;
        private static string _uiDir = "";
        private static string _activeTransport = "auto";
        private static string _targetOs = "mac";
        private static string _btState = "Initializing...";
        private static string _btAddress = "";
        private static bool _btAdvertising = false;
        private static string _serialPortName = "";
        private static SerialPort _serialPort;
        private static readonly object _serialLock = new object();

        public static Action<string> OnBtSendLine;
        public static Action OnBtRefreshRequest;
        public static Action OnBtEnableRequest;

        private static Process _uiBrowserProcess;
        private static DateTime _uiBrowserStartUtc;

        public static void Start(string uiDir, bool launchBrowser)
        {
            _uiDir = uiDir;
            Running = true;

            Thread httpThread = new Thread(RunHttpAndWebSocketServer);
            httpThread.IsBackground = true;
            httpThread.Start();

            if (launchBrowser)
            {
                Thread.Sleep(350);
                LaunchTouchUi();
            }
        }

        public static bool IsBrowserExited()
        {
            // Only treat browser exit as shutdown if it stayed alive >3.5s (i.e. didn't just hand off to an existing Edge instance)
            if (_uiBrowserProcess == null || !_uiBrowserProcess.HasExited) return false;
            try
            {
                return (_uiBrowserProcess.ExitTime.ToUniversalTime() - _uiBrowserStartUtc).TotalSeconds > 3.5;
            }
            catch { return false; }
        }

        public static void Stop()
        {
            Running = false;
            BtRfcommServer.Stop();
            try
            {
                if (_serialPort != null && _serialPort.IsOpen) _serialPort.Close();
            }
            catch { }
        }

        public static void UpdateBtStatus(string state, string address, bool advertising)
        {
            _btState = state ?? "";
            _btAddress = address ?? "";
            _btAdvertising = advertising;
            BroadcastStatusToUi();
        }

        public static void AddBtClient(string id, string name)
        {
            RemoteClient c = new RemoteClient(id, "bluetooth", name);
            RemoteClients[id] = c;
            BroadcastStatusToUi();
        }

        public static void RemoveBtClient(string id)
        {
            RemoteClient removed;
            RemoteClients.TryRemove(id, out removed);
            BroadcastStatusToUi();
        }

        public static void OnRemoteLine(string id, string line)
        {
            RemoteClient client;
            if (!RemoteClients.TryGetValue(id, out client)) return;
            HandleRemoteHandshakeMessage(client, line);
        }

        private static void LaunchTouchUi()
        {
            string url = "http://localhost:" + HttpPort + "/";
            string edgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
            if (!File.Exists(edgePath)) edgePath = @"C:\Program Files\Microsoft\Edge\Application\msedge.exe";
            string chromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

            string browserExe = File.Exists(edgePath) ? edgePath : (File.Exists(chromePath) ? chromePath : null);

            if (browserExe != null)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = browserExe;
                    psi.Arguments = string.Format(
                        "--new-window --app=\"{0}\" --window-size=1360,780 --disable-features=TranslateUI --no-first-run --touch-events=enabled",
                        url);
                    psi.UseShellExecute = false;
                    _uiBrowserStartUtc = DateTime.UtcNow;
                    _uiBrowserProcess = Process.Start(psi);
                    return;
                }
                catch { }
            }

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }

        private static void HandleRemoteHandshakeMessage(RemoteClient client, string jsonLine)
        {
            try
            {
                Dictionary<string, object> msg = Json.Deserialize<Dictionary<string, object>>(jsonLine);
                if (msg == null) return;
                object tObj;
                if (msg.TryGetValue("t", out tObj) && string.Equals(Convert.ToString(tObj), "hello", StringComparison.OrdinalIgnoreCase))
                {
                    if (msg.ContainsKey("name")) client.Name = Convert.ToString(msg["name"]);
                    if (msg.ContainsKey("os")) client.Os = Convert.ToString(msg["os"]);
                    BroadcastStatusToUi();
                }
            }
            catch { }
        }

        private static void RunHttpAndWebSocketServer()
        {
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Any, HttpPort);
                listener.Start();
            }
            catch (Exception exAny)
            {
                Console.WriteLine("[DHAR-HTTP] Bind 0.0.0.0 failed (" + exAny.Message + "), using 127.0.0.1");
                try
                {
                    listener = new TcpListener(IPAddress.Loopback, HttpPort);
                    listener.Start();
                }
                catch (Exception exLoop)
                {
                    Console.WriteLine("[DHAR-HTTP] Fatal bind failure: " + exLoop.Message);
                    return;
                }
            }

            while (Running)
            {
                try
                {
                    TcpClient tcp = listener.AcceptTcpClient();
                    Thread t = new Thread(delegate() { HandleTcpConnection(tcp); });
                    t.IsBackground = true;
                    t.Start();
                }
                catch
                {
                    if (!Running) break;
                }
            }
        }

        private static void HandleTcpConnection(TcpClient tcp)
        {
            NetworkStream stream = tcp.GetStream();
            try
            {
                byte[] buffer = new byte[16384];
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0) { tcp.Close(); return; }

                string headerText = Encoding.UTF8.GetString(buffer, 0, read);
                string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) { tcp.Close(); return; }

                string[] reqParts = lines[0].Split(' ');
                if (reqParts.Length < 2) { tcp.Close(); return; }
                string path = reqParts[1];
                int qIdx = path.IndexOf('?');
                if (qIdx >= 0) path = path.Substring(0, qIdx);

                string wsKey = null;
                for (int i = 1; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                    {
                        wsKey = lines[i].Substring("Sec-WebSocket-Key:".Length).Trim();
                    }
                }

                if (wsKey != null)
                {
                    CompleteWebSocketHandshake(stream, wsKey);
                    if (string.Equals(path, "/remote", StringComparison.OrdinalIgnoreCase))
                    {
                        HandleRemoteWebSocket(tcp, stream);
                    }
                    else
                    {
                        HandleUiWebSocket(tcp, stream);
                    }
                    return;
                }

                ServeHttpAsset(stream, path);
                tcp.Close();
            }
            catch
            {
                try { tcp.Close(); } catch { }
            }
        }

        private static void CompleteWebSocketHandshake(NetworkStream stream, string wsKey)
        {
            string acceptSeed = wsKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
            byte[] sha = SHA1.Create().ComputeHash(Encoding.UTF8.GetBytes(acceptSeed));
            string accept = Convert.ToBase64String(sha);
            string resp =
                "HTTP/1.1 101 Switching Protocols\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                "Sec-WebSocket-Accept: " + accept + "\r\n\r\n";
            byte[] respBytes = Encoding.UTF8.GetBytes(resp);
            stream.Write(respBytes, 0, respBytes.Length);
        }

        private static void ServeHttpAsset(NetworkStream stream, string path)
        {
            if (path == "/" || string.IsNullOrEmpty(path)) path = "/index.html";
            if (path == "/api/status")
            {
                byte[] jsonBytes = Encoding.UTF8.GetBytes(BuildStatusJson());
                SendHttpResponse(stream, 200, "OK", "application/json; charset=utf-8", jsonBytes);
                return;
            }

            string rel = path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            if (rel.Contains(".."))
            {
                SendHttpResponse(stream, 403, "Forbidden", "text/plain", Encoding.UTF8.GetBytes("Forbidden"));
                return;
            }

            string filePath = Path.Combine(_uiDir, rel);
            if (!File.Exists(filePath))
            {
                SendHttpResponse(stream, 404, "Not Found", "text/plain", Encoding.UTF8.GetBytes("Not found: " + rel));
                return;
            }

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string mime = "application/octet-stream";
            if (ext == ".html") mime = "text/html; charset=utf-8";
            else if (ext == ".css") mime = "text/css; charset=utf-8";
            else if (ext == ".js") mime = "application/javascript; charset=utf-8";
            else if (ext == ".svg") mime = "image/svg+xml";
            else if (ext == ".png") mime = "image/png";

            byte[] content = File.ReadAllBytes(filePath);
            SendHttpResponse(stream, 200, "OK", mime, content);
        }

        private static void SendHttpResponse(NetworkStream stream, int code, string status, string contentType, byte[] body)
        {
            string headers = string.Format(
                "HTTP/1.1 {0} {1}\r\nContent-Type: {2}\r\nContent-Length: {3}\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n",
                code, status, contentType, body.Length);
            byte[] hBytes = Encoding.UTF8.GetBytes(headers);
            stream.Write(hBytes, 0, hBytes.Length);
            stream.Write(body, 0, body.Length);
        }

        private static void HandleUiWebSocket(TcpClient tcp, NetworkStream stream)
        {
            string id = Guid.NewGuid().ToString("N");
            UiClient client = new UiClient(id, tcp, stream);
            UiClients[id] = client;
            SendWsText(client.Stream, client.WriteLock, BuildStatusJson());

            try
            {
                while (Running)
                {
                    string msg = ReadWsFrame(stream);
                    if (msg == null) break;
                    ProcessUiCommand(msg);
                }
            }
            catch { }
            finally
            {
                UiClient removed;
                UiClients.TryRemove(id, out removed);
                try { tcp.Close(); } catch { }
            }
        }

        private static void HandleRemoteWebSocket(TcpClient tcp, NetworkStream stream)
        {
            string remoteIp = tcp.Client.RemoteEndPoint != null ? tcp.Client.RemoteEndPoint.ToString() : "lan";
            string id = "lan-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            RemoteClient client = new RemoteClient(id, "lan", remoteIp);
            client.WsTcp = tcp;
            client.WsStream = stream;
            RemoteClients[id] = client;
            Console.WriteLine("[DHAR-LAN] Remote connected: " + remoteIp);
            BroadcastStatusToUi();

            try
            {
                while (Running)
                {
                    string msg = ReadWsFrame(stream);
                    if (msg == null) break;
                    HandleRemoteHandshakeMessage(client, msg);
                }
            }
            catch { }
            finally
            {
                RemoteClient removed;
                RemoteClients.TryRemove(id, out removed);
                try { tcp.Close(); } catch { }
                Console.WriteLine("[DHAR-LAN] Remote disconnected: " + remoteIp);
                BroadcastStatusToUi();
            }
        }

        private static void ProcessUiCommand(string rawJson)
        {
            try
            {
                Dictionary<string, object> msg = Json.Deserialize<Dictionary<string, object>>(rawJson);
                if (msg == null || !msg.ContainsKey("t")) return;
                string type = Convert.ToString(msg["t"]);

                if (type == "config")
                {
                    if (msg.ContainsKey("transport")) _activeTransport = Convert.ToString(msg["transport"]);
                    if (msg.ContainsKey("os")) _targetOs = Convert.ToString(msg["os"]);
                    if (msg.ContainsKey("serialPort")) ConfigureSerialPort(Convert.ToString(msg["serialPort"]));
                    WindowFocusHelper.SetLocalMode(_activeTransport == "local" || _targetOs == "local");
                    BroadcastStatusToUi();
                    return;
                }

                if (type == "refreshBt")
                {
                    if (OnBtRefreshRequest != null) OnBtRefreshRequest();
                    return;
                }

                if (type == "enableBt")
                {
                    if (OnBtEnableRequest != null) OnBtEnableRequest();
                    return;
                }

                if (type == "key" || type == "text" || type == "mouse")
                {
                    if (_activeTransport == "local" || _targetOs == "local")
                    {
                        LocalInputInjector.Inject(msg);
                    }
                    else if (_activeTransport == "serial")
                    {
                        SendToSerialBridge(rawJson);
                    }
                    else
                    {
                        ForwardToRemoteClients(rawJson);
                    }
                }
            }
            catch { }
        }

        private static void ConfigureSerialPort(string portName)
        {
            lock (_serialLock)
            {
                try
                {
                    if (_serialPort != null)
                    {
                        if (_serialPort.IsOpen) _serialPort.Close();
                        _serialPort.Dispose();
                        _serialPort = null;
                    }
                    _serialPortName = portName;
                    if (!string.IsNullOrEmpty(portName))
                    {
                        _serialPort = new SerialPort(portName, 115200);
                        _serialPort.NewLine = "\n";
                        _serialPort.Open();
                    }
                }
                catch { }
            }
        }

        private static void SendToSerialBridge(string rawJson)
        {
            lock (_serialLock)
            {
                try
                {
                    if (_serialPort != null && _serialPort.IsOpen) _serialPort.WriteLine(rawJson);
                }
                catch { }
            }
        }

        private static void ForwardToRemoteClients(string rawJson)
        {
            if (_activeTransport != "lan")
            {
                BtRfcommServer.SendLine(rawJson);
                if (OnBtSendLine != null)
                {
                    try { OnBtSendLine(rawJson); } catch { }
                }
            }

            if (_activeTransport == "bluetooth") return;

            foreach (KeyValuePair<string, RemoteClient> kv in RemoteClients)
            {
                RemoteClient rc = kv.Value;
                if (rc.Transport == "lan" && rc.WsStream != null)
                {
                    SendWsText(rc.WsStream, rc.WriteLock, rawJson);
                }
            }
        }

        private static void BroadcastStatusToUi()
        {
            string json = BuildStatusJson();
            foreach (KeyValuePair<string, UiClient> kv in UiClients)
            {
                SendWsText(kv.Value.Stream, kv.Value.WriteLock, json);
            }
        }

        private static string BuildStatusJson()
        {
            List<object> clients = new List<object>();
            foreach (KeyValuePair<string, RemoteClient> kv in RemoteClients)
            {
                clients.Add(new Dictionary<string, object>
                {
                    { "id", kv.Value.Id },
                    { "name", kv.Value.Name },
                    { "os", kv.Value.Os },
                    { "transport", kv.Value.Transport }
                });
            }

            List<string> lanIps = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties ipProps = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation uni in ipProps.UnicastAddresses)
                    {
                        if (uni.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            lanIps.Add(uni.Address.ToString());
                        }
                    }
                }
            }
            catch { }

            string[] comPorts = new string[0];
            try { comPorts = SerialPort.GetPortNames(); } catch { }

            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { "t", "status" },
                { "btState", _btState },
                { "btAddress", _btAddress },
                { "btAdvertising", _btAdvertising },
                { "transport", _activeTransport },
                { "targetOs", _targetOs },
                { "httpPort", HttpPort },
                { "lanIps", lanIps },
                { "comPorts", comPorts },
                { "serialPort", _serialPortName },
                { "clients", clients }
            };
            return Json.Serialize(payload);
        }

        private static string ReadWsFrame(NetworkStream stream)
        {
            int b1 = stream.ReadByte();
            if (b1 < 0) return null;
            int b2 = stream.ReadByte();
            if (b2 < 0) return null;

            int opcode = b1 & 0x0F;
            if (opcode == 0x8) return null;

            bool masked = (b2 & 0x80) != 0;
            long len = b2 & 0x7F;
            if (len == 126)
            {
                byte[] ext = ReadExact(stream, 2);
                if (ext == null) return null;
                len = (ext[0] << 8) | ext[1];
            }
            else if (len == 127)
            {
                byte[] ext = ReadExact(stream, 8);
                if (ext == null) return null;
                len = 0;
                for (int i = 0; i < 8; i++) len = (len << 8) | ext[i];
            }

            byte[] mask = masked ? ReadExact(stream, 4) : null;
            byte[] data = ReadExact(stream, (int)len);
            if (data == null) return null;

            if (masked && mask != null)
            {
                for (int i = 0; i < data.Length; i++) data[i] = (byte)(data[i] ^ mask[i % 4]);
            }

            if (opcode == 0x9)
            {
                SendWsFrame(stream, new object(), (byte)0x8A, data);
                return ReadWsFrame(stream);
            }

            return Encoding.UTF8.GetString(data);
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int r = stream.Read(buf, offset, count - offset);
                if (r <= 0) return null;
                offset += r;
            }
            return buf;
        }

        private static void SendWsText(NetworkStream stream, object writeLock, string text)
        {
            SendWsFrame(stream, writeLock, 0x81, Encoding.UTF8.GetBytes(text));
        }

        private static void SendWsFrame(NetworkStream stream, object writeLock, byte firstByte, byte[] payload)
        {
            lock (writeLock)
            {
                try
                {
                    MemoryStream ms = new MemoryStream();
                    ms.WriteByte(firstByte);
                    if (payload.Length < 126) ms.WriteByte((byte)payload.Length);
                    else if (payload.Length <= 65535)
                    {
                        ms.WriteByte(126);
                        ms.WriteByte((byte)((payload.Length >> 8) & 0xFF));
                        ms.WriteByte((byte)(payload.Length & 0xFF));
                    }
                    else
                    {
                        ms.WriteByte(127);
                        byte[] lenBytes = BitConverter.GetBytes((long)payload.Length);
                        for (int i = 7; i >= 0; i--) ms.WriteByte(lenBytes[i]);
                    }
                    ms.Write(payload, 0, payload.Length);
                    byte[] frame = ms.ToArray();
                    stream.Write(frame, 0, frame.Length);
                }
                catch { }
            }
        }
    }

    internal sealed class UiClient
    {
        public string Id;
        public TcpClient Tcp;
        public NetworkStream Stream;
        public object WriteLock = new object();

        public UiClient(string id, TcpClient tcp, NetworkStream stream)
        {
            Id = id; Tcp = tcp; Stream = stream;
        }
    }

    internal sealed class RemoteClient
    {
        public string Id;
        public string Transport;
        public string Name;
        public string Os = "unknown";
        public TcpClient WsTcp;
        public NetworkStream WsStream;
        public object WriteLock = new object();

        public RemoteClient(string id, string transport, string name)
        {
            Id = id; Transport = transport; Name = name;
        }
    }

    internal static class LocalInputInjector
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

    internal static class WindowFocusHelper
    {
        private const int GWL_EXSTYLE = -20;
        private const long WS_EX_NOACTIVATE = 0x08000000L;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static long GetExStyle(IntPtr hWnd)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, GWL_EXSTYLE).ToInt64() : GetWindowLong32(hWnd, GWL_EXSTYLE);
        }

        private static void SetExStyle(IntPtr hWnd, long exStyle)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hWnd, GWL_EXSTYLE, new IntPtr(exStyle));
            else SetWindowLong32(hWnd, GWL_EXSTYLE, (int)exStyle);
        }

        public static void SetLocalMode(bool enabled)
        {
            try
            {
                IntPtr target = IntPtr.Zero;
                EnumWindows((hWnd, lParam) =>
                {
                    if (!IsWindowVisible(hWnd)) return true;
                    StringBuilder sb = new StringBuilder(256);
                    GetWindowText(hWnd, sb, sb.Capacity);
                    string title = sb.ToString();
                    if (title.IndexOf("DHAR //", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        target = hWnd;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);

                if (target == IntPtr.Zero) return;

                long ex = GetExStyle(target);
                if (enabled) ex |= WS_EX_NOACTIVATE;
                else ex &= ~WS_EX_NOACTIVATE;
                SetExStyle(target, ex);

                SetWindowPos(
                    target,
                    enabled ? HWND_TOPMOST : HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            catch { }
        }
    }

    public static class BtRfcommServer
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct SOCKADDR_BTH
        {
            public ushort addressFamily;
            public ulong btAddr;
            public Guid serviceClassId;
            public uint port;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SOCKET_ADDRESS { public IntPtr lpSockaddr; public int iSockaddrLength; }

        [StructLayout(LayoutKind.Sequential)]
        private struct CSADDR_INFO
        {
            public SOCKET_ADDRESS LocalAddr;
            public SOCKET_ADDRESS RemoteAddr;
            public int iSocketType;
            public int iProtocol;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WSAQUERYSETW
        {
            public int dwSize;
            public string lpszServiceInstanceName;
            public IntPtr lpServiceClassId;
            public IntPtr lpVersion;
            public string lpszComment;
            public int dwNameSpace;
            public IntPtr lpNSProviderId;
            public string lpszContext;
            public int dwNumberOfProtocols;
            public IntPtr lpafpProtocols;
            public string lpszQueryString;
            public int dwNumberOfCsAddrs;
            public IntPtr lpcsaBuffer;
            public int dwOutputFlags;
            public IntPtr lpBlob;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WSAData { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 408)] public byte[] data; }

        [DllImport("ws2_32.dll")] static extern int WSAStartup(ushort ver, out WSAData data);
        [DllImport("ws2_32.dll")] static extern int WSAGetLastError();
        [DllImport("ws2_32.dll")] static extern IntPtr socket(int af, int type, int proto);
        [DllImport("ws2_32.dll")] static extern int bind(IntPtr s, ref SOCKADDR_BTH addr, int len);
        [DllImport("ws2_32.dll")] static extern int getsockname(IntPtr s, ref SOCKADDR_BTH addr, ref int len);
        [DllImport("ws2_32.dll")] static extern int listen(IntPtr s, int backlog);
        [DllImport("ws2_32.dll")] static extern IntPtr accept(IntPtr s, ref SOCKADDR_BTH addr, ref int len);
        [DllImport("ws2_32.dll")] static extern int recv(IntPtr s, byte[] buf, int len, int flags);
        [DllImport("ws2_32.dll")] static extern int send(IntPtr s, byte[] buf, int len, int flags);
        [DllImport("ws2_32.dll")] static extern int closesocket(IntPtr s);
        [DllImport("ws2_32.dll", CharSet = CharSet.Unicode)] static extern int WSASetServiceW(ref WSAQUERYSETW qs, int op, int flags);

        private static readonly IntPtr INVALID_SOCKET = new IntPtr(-1);
        private static readonly object _lock = new object();
        private static IntPtr _listenSock = INVALID_SOCKET;
        private static bool _running = false;
        private static readonly ConcurrentDictionary<string, IntPtr> _clients = new ConcurrentDictionary<string, IntPtr>();

        private static string FormatBtAddr(ulong a)
        {
            byte[] b = BitConverter.GetBytes(a);
            return string.Format("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}", b[5], b[4], b[3], b[2], b[1], b[0]);
        }

        public static bool Start(string btMac)
        {
            Stop();
            lock (_lock)
            {
                try
                {
                    WSAData wsa;
                    WSAStartup(0x0202, out wsa);

                    IntPtr s = socket(32, 1, 3); // AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM
                    if (s == INVALID_SOCKET)
                    {
                        Core.UpdateBtStatus("BT Socket Err " + WSAGetLastError(), btMac, false);
                        return false;
                    }

                    SOCKADDR_BTH sa = new SOCKADDR_BTH { addressFamily = 32, btAddr = 0, serviceClassId = Guid.Empty, port = 0xFFFFFFFF };
                    int sz = Marshal.SizeOf(typeof(SOCKADDR_BTH));
                    if (bind(s, ref sa, sz) != 0 || getsockname(s, ref sa, ref sz) != 0 || listen(s, 4) != 0)
                    {
                        int err = WSAGetLastError();
                        closesocket(s);
                        Core.UpdateBtStatus("BT Bind/Listen Err " + err, btMac, false);
                        return false;
                    }

                    IntPtr pSa = Marshal.AllocHGlobal(sz);
                    Marshal.StructureToPtr(sa, pSa, false);
                    Guid spp = new Guid("00001101-0000-1000-8000-00805F9B34FB");
                    IntPtr pGuid = Marshal.AllocHGlobal(16);
                    Marshal.StructureToPtr(spp, pGuid, false);
                    CSADDR_INFO csa = new CSADDR_INFO
                    {
                        LocalAddr = new SOCKET_ADDRESS { lpSockaddr = pSa, iSockaddrLength = sz },
                        RemoteAddr = new SOCKET_ADDRESS { lpSockaddr = pSa, iSockaddrLength = sz },
                        iSocketType = 1,
                        iProtocol = 3
                    };
                    IntPtr pCsa = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(CSADDR_INFO)));
                    Marshal.StructureToPtr(csa, pCsa, false);

                    WSAQUERYSETW qs = new WSAQUERYSETW
                    {
                        dwSize = Marshal.SizeOf(typeof(WSAQUERYSETW)),
                        lpszServiceInstanceName = "DharHolographicKeyboard",
                        lpszComment = "Dhar Industries Virtual Keyboard SPP",
                        lpServiceClassId = pGuid,
                        dwNameSpace = 16, // NS_BTH
                        dwNumberOfCsAddrs = 1,
                        lpcsaBuffer = pCsa
                    };

                    int reg = WSASetServiceW(ref qs, 0, 0);
                    int regErr = reg != 0 ? WSAGetLastError() : 0;
                    Marshal.FreeHGlobal(pCsa); Marshal.FreeHGlobal(pGuid); Marshal.FreeHGlobal(pSa);

                    if (reg != 0)
                    {
                        closesocket(s);
                        Core.UpdateBtStatus("BT SDP Err " + regErr, btMac, false);
                        return false;
                    }

                    _listenSock = s;
                    _running = true;
                    Core.UpdateBtStatus("Advertising SPP Ch " + sa.port + " (Ready to Pair)", btMac, true);
                    Console.WriteLine("[DHAR-BT] Win32 RFCOMM SPP listening on channel " + sa.port + " (" + btMac + ")");

                    Thread t = new Thread(AcceptLoop) { IsBackground = true };
                    t.Start();
                    return true;
                }
                catch (Exception ex)
                {
                    Core.UpdateBtStatus("BT Error: " + ex.Message, btMac, false);
                    return false;
                }
            }
        }

        private static void AcceptLoop()
        {
            while (_running && _listenSock != INVALID_SOCKET)
            {
                try
                {
                    SOCKADDR_BTH remote = new SOCKADDR_BTH();
                    int rlen = Marshal.SizeOf(typeof(SOCKADDR_BTH));
                    IntPtr client = accept(_listenSock, ref remote, ref rlen);
                    if (client == INVALID_SOCKET) break;

                    string mac = FormatBtAddr(remote.btAddr);
                    string cid = "bt-" + mac + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                    _clients[cid] = client;
                    Core.AddBtClient(cid, mac);
                    Console.WriteLine("[DHAR-BT] Client connected: " + mac);

                    Thread rt = new Thread(() => ClientReadLoop(cid, client)) { IsBackground = true };
                    rt.Start();
                }
                catch { break; }
            }
        }

        private static void ClientReadLoop(string cid, IntPtr sock)
        {
            byte[] buf = new byte[4096];
            StringBuilder sb = new StringBuilder();
            try
            {
                while (_running)
                {
                    int n = recv(sock, buf, buf.Length, 0);
                    if (n <= 0) break;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                    string text = sb.ToString();
                    int idx;
                    while ((idx = text.IndexOf('\n')) >= 0)
                    {
                        string line = text.Substring(0, idx).Trim();
                        text = text.Substring(idx + 1);
                        if (line.Length > 0) Core.OnRemoteLine(cid, line);
                    }
                    sb.Clear();
                    sb.Append(text);
                }
            }
            catch { }
            finally
            {
                IntPtr removed;
                _clients.TryRemove(cid, out removed);
                try { closesocket(sock); } catch { }
                Core.RemoveBtClient(cid);
                Console.WriteLine("[DHAR-BT] Client disconnected: " + cid);
            }
        }

        public static void SendLine(string jsonLine)
        {
            if (_clients.IsEmpty) return;
            byte[] data = Encoding.UTF8.GetBytes(jsonLine + "\n");
            foreach (KeyValuePair<string, IntPtr> kv in _clients)
            {
                try
                {
                    int sent = send(kv.Value, data, data.Length, 0);
                    if (sent <= 0)
                    {
                        IntPtr rem;
                        _clients.TryRemove(kv.Key, out rem);
                        try { closesocket(kv.Value); } catch { }
                        Core.RemoveBtClient(kv.Key);
                    }
                }
                catch { }
            }
        }

        public static void Stop()
        {
            lock (_lock)
            {
                _running = false;
                if (_listenSock != INVALID_SOCKET)
                {
                    try { closesocket(_listenSock); } catch { }
                    _listenSock = INVALID_SOCKET;
                }
                foreach (KeyValuePair<string, IntPtr> kv in _clients)
                {
                    try { closesocket(kv.Value); } catch { }
                }
                _clients.Clear();
            }
        }
    }
}
