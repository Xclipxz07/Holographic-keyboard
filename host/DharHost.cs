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
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Radios;
using Windows.Foundation;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace DharKeyboard
{
    public static class Program
    {
        private const int HttpPort = 47200;
        private static readonly Guid RfcommSppUuid = new Guid("00001101-0000-1000-8000-00805F9B34FB");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        private static readonly ConcurrentDictionary<string, UiClient> UiClients = new ConcurrentDictionary<string, UiClient>();
        private static readonly ConcurrentDictionary<string, RemoteClient> RemoteClients = new ConcurrentDictionary<string, RemoteClient>();

        private static volatile bool _running = true;
        private static string _uiDir;
        private static string _activeTransport = "auto"; // auto | bluetooth | lan | local | serial
        private static string _targetOs = "mac";
        private static string _btState = "Checking...";
        private static string _btAddress = "";
        private static string _serialPortName = "";
        private static SerialPort _serialPort;
        private static readonly object _serialLock = new object();

        private static RfcommServiceProvider _rfcommProvider;
        private static StreamSocketListener _rfcommListener;
        private static Process _uiBrowserProcess;

        public static void Main(string[] args)
        {
            Console.Title = "DHAR // HOLOGRAPHIC KEYBOARD HOST";
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _uiDir = Path.Combine(baseDir, "ui");
            if (!Directory.Exists(_uiDir))
            {
                string cwdUi = Path.Combine(Directory.GetCurrentDirectory(), "ui");
                string parentUi = Path.GetFullPath(Path.Combine(baseDir, "..", "ui"));
                if (Directory.Exists(cwdUi)) _uiDir = cwdUi;
                else if (Directory.Exists(parentUi)) _uiDir = parentUi;
            }

            bool noBrowser = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--no-browser", StringComparison.OrdinalIgnoreCase))
                    noBrowser = true;
            }

            Console.WriteLine("[DHAR-HOST] Initializing DHAR Holographic Input Core...");
            Console.WriteLine("[DHAR-HOST] UI Directory: " + _uiDir);

            Thread httpThread = new Thread(RunHttpAndWebSocketServer);
            httpThread.IsBackground = true;
            httpThread.Start();

            Thread btMonitorThread = new Thread(RunBluetoothManagerLoop);
            btMonitorThread.IsBackground = true;
            btMonitorThread.Start();

            Thread.Sleep(400);
            if (!noBrowser)
            {
                LaunchTouchUi();
            }

            Console.WriteLine("[DHAR-HOST] Ready on http://127.0.0.1:" + HttpPort + "/");
            Console.WriteLine("[DHAR-HOST] Press Ctrl+C or close the Dhar UI window to exit.");

            Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                _running = false;
            };

            while (_running)
            {
                if (_uiBrowserProcess != null && _uiBrowserProcess.HasExited)
                {
                    _running = false;
                    break;
                }
                Thread.Sleep(250);
            }

            Shutdown();
        }

        private static void Shutdown()
        {
            _running = false;
            try
            {
                if (_rfcommProvider != null)
                {
                    _rfcommProvider.StopAdvertising();
                }
            }
            catch { }
            try
            {
                if (_rfcommListener != null)
                {
                    _rfcommListener.Dispose();
                }
            }
            catch { }
            try
            {
                if (_serialPort != null && _serialPort.IsOpen)
                {
                    _serialPort.Close();
                }
            }
            catch { }
        }

        private static void LaunchTouchUi()
        {
            string url = "http://127.0.0.1:" + HttpPort + "/";
            string edgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
            if (!File.Exists(edgePath))
            {
                edgePath = @"C:\Program Files\Microsoft\Edge\Application\msedge.exe";
            }
            string chromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

            string browserExe = File.Exists(edgePath) ? edgePath : (File.Exists(chromePath) ? chromePath : null);
            string profileDir = Path.Combine(Path.GetTempPath(), "DharKeyboardEdgeProfile");

            if (browserExe != null)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = browserExe;
                    psi.Arguments = string.Format(
                        "--app=\"{0}\" --user-data-dir=\"{1}\" --window-size=1360,780 --disable-features=TranslateUI --no-first-run --touch-events=enabled",
                        url, profileDir);
                    psi.UseShellExecute = false;
                    _uiBrowserProcess = Process.Start(psi);
                    Console.WriteLine("[DHAR-HOST] Launched touch console window.");
                    return;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[DHAR-HOST] Failed to launch app window: " + ex.Message);
                }
            }

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }

        // ==================== BLUETOOTH RFCOMM (SPP) ====================

        private static T AwaitOp<T>(IAsyncOperation<T> op)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus asyncStatus)
            {
                done.Set();
            };
            done.WaitOne();
            done.Dispose();
            return op.GetResults();
        }

        private static void AwaitAct(IAsyncAction act)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            act.Completed = delegate(IAsyncAction asyncInfo, AsyncStatus asyncStatus)
            {
                done.Set();
            };
            done.WaitOne();
            done.Dispose();
            act.GetResults();
        }

        private static void RunBluetoothManagerLoop()
        {
            while (_running)
            {
                try
                {
                    if (_rfcommProvider == null)
                    {
                        bool ok = TryStartBluetoothRfcomm();
                        if (!ok)
                        {
                            BroadcastStatusToUi();
                            Thread.Sleep(4000);
                            continue;
                        }
                        BroadcastStatusToUi();
                    }
                }
                catch (Exception ex)
                {
                    _btState = "Error: " + ex.Message;
                    BroadcastStatusToUi();
                }
                Thread.Sleep(3000);
            }
        }

        private static bool TryStartBluetoothRfcomm()
        {
            BluetoothAdapter adapter = AwaitOp(BluetoothAdapter.GetDefaultAsync());
            if (adapter == null)
            {
                _btState = "No Bluetooth Adapter";
                return false;
            }

            _btAddress = FormatBtAddress(adapter.BluetoothAddress);

            if (!adapter.IsClassicSupported)
            {
                _btState = "Classic BT Unsupported";
                return false;
            }

            Radio radio = AwaitOp(adapter.GetRadioAsync());
            if (radio == null || radio.State != RadioState.On)
            {
                _btState = "Bluetooth Radio OFF (Turn ON in Windows Settings)";
                return false;
            }

            try
            {
                RfcommServiceProvider provider = AwaitOp(RfcommServiceProvider.CreateAsync(RfcommServiceId.FromUuid(RfcommSppUuid)));
                StreamSocketListener listener = new StreamSocketListener();
                listener.ConnectionReceived += OnRfcommConnectionReceived;

                AwaitAct(listener.BindServiceNameAsync(
                    provider.ServiceId.AsString(),
                    SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication));

                // Set SDP service name attribute (0x0100) so Mac/Linux/Win clearly see "DharHolographicKeyboard"
                DataWriter sdpWriter = new DataWriter();
                sdpWriter.WriteByte(0x25); // String type
                string svcName = "DharHolographicKeyboard";
                byte[] nameBytes = Encoding.UTF8.GetBytes(svcName);
                sdpWriter.WriteByte((byte)nameBytes.Length);
                sdpWriter.WriteBytes(nameBytes);
                provider.SdpRawAttributes.Add(0x0100, sdpWriter.DetachBuffer());

                provider.StartAdvertising(listener, true);

                _rfcommProvider = provider;
                _rfcommListener = listener;
                _btState = "Advertising SPP (Ready to Pair & Connect)";
                Console.WriteLine("[DHAR-BT] Advertising RFCOMM SPP at " + _btAddress);
                return true;
            }
            catch (Exception ex)
            {
                _btState = "BT Init Failed: " + ex.Message;
                Console.WriteLine("[DHAR-BT] " + _btState);
                return false;
            }
        }

        private static void OnRfcommConnectionReceived(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
        {
            StreamSocket socket = args.Socket;
            string remoteAddr = socket.Information != null && socket.Information.RemoteAddress != null
                ? socket.Information.RemoteAddress.DisplayName
                : Guid.NewGuid().ToString("N").Substring(0, 8);

            string id = "bt-" + remoteAddr;
            RemoteClient client = new RemoteClient(id, "bluetooth", remoteAddr);
            client.BtSocket = socket;
            client.BtWriter = new DataWriter(socket.OutputStream);
            RemoteClients[id] = client;

            Console.WriteLine("[DHAR-BT] Connected: " + remoteAddr);
            BroadcastStatusToUi();

            Thread t = new Thread(delegate()
            {
                try
                {
                    DataReader reader = new DataReader(socket.InputStream);
                    reader.InputStreamOptions = InputStreamOptions.Partial;
                    StringBuilder lineBuf = new StringBuilder();
                    while (_running)
                    {
                        uint count = AwaitOp<uint>((IAsyncOperation<uint>)reader.LoadAsync(1024));
                        if (count == 0) break;
                        string chunk = reader.ReadString(count);
                        lineBuf.Append(chunk);
                        ProcessRemoteLines(client, lineBuf);
                    }
                }
                catch { }
                finally
                {
                    RemoteClient removed;
                    RemoteClients.TryRemove(id, out removed);
                    try { socket.Dispose(); } catch { }
                    Console.WriteLine("[DHAR-BT] Disconnected: " + remoteAddr);
                    BroadcastStatusToUi();
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static void ProcessRemoteLines(RemoteClient client, StringBuilder lineBuf)
        {
            while (true)
            {
                string current = lineBuf.ToString();
                int idx = current.IndexOf('\n');
                if (idx < 0) break;
                string line = current.Substring(0, idx).Trim();
                lineBuf.Remove(0, idx + 1);
                if (line.Length > 0)
                {
                    HandleRemoteHandshakeMessage(client, line);
                }
            }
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

        private static string FormatBtAddress(ulong addr)
        {
            byte[] b = BitConverter.GetBytes(addr);
            return string.Format("{0:X2}:{1:X2}:{2:X2}:{3:X2}:{4:X2}:{5:X2}", b[5], b[4], b[3], b[2], b[1], b[0]);
        }

        // ==================== HTTP + WEBSOCKET SERVER ====================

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
                Console.WriteLine("[DHAR-HTTP] Bind 0.0.0.0 failed (" + exAny.Message + "), falling back to 127.0.0.1");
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

            while (_running)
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
                    if (!_running) break;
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
                while (_running)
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
                while (_running)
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
                    if (msg.ContainsKey("serialPort"))
                    {
                        string port = Convert.ToString(msg["serialPort"]);
                        ConfigureSerialPort(port);
                    }
                    BroadcastStatusToUi();
                    return;
                }

                if (type == "refreshBt")
                {
                    TryToggleOrRestartBt();
                    return;
                }

                if (type == "enableBt")
                {
                    try
                    {
                        RadioAccessStatus access = AwaitOp(Radio.RequestAccessAsync());
                        if (access == RadioAccessStatus.Allowed)
                        {
                            BluetoothAdapter adapter = AwaitOp(BluetoothAdapter.GetDefaultAsync());
                            if (adapter != null)
                            {
                                Radio r = AwaitOp(adapter.GetRadioAsync());
                                if (r != null) AwaitOp(r.SetStateAsync(RadioState.On));
                            }
                        }
                    }
                    catch { }
                    TryToggleOrRestartBt();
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

        private static void TryToggleOrRestartBt()
        {
            try
            {
                if (_rfcommProvider != null)
                {
                    try { _rfcommProvider.StopAdvertising(); } catch { }
                    _rfcommProvider = null;
                }
                if (_rfcommListener != null)
                {
                    try { _rfcommListener.Dispose(); } catch { }
                    _rfcommListener = null;
                }
                bool ok = TryStartBluetoothRfcomm();
                if (!ok) BroadcastStatusToUi();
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
                catch (Exception ex)
                {
                    Console.WriteLine("[DHAR-SERIAL] Error: " + ex.Message);
                }
            }
        }

        private static void SendToSerialBridge(string rawJson)
        {
            lock (_serialLock)
            {
                try
                {
                    if (_serialPort != null && _serialPort.IsOpen)
                    {
                        _serialPort.WriteLine(rawJson);
                    }
                }
                catch { }
            }
        }

        private static void ForwardToRemoteClients(string rawJson)
        {
            foreach (KeyValuePair<string, RemoteClient> kv in RemoteClients)
            {
                RemoteClient rc = kv.Value;
                if (_activeTransport == "bluetooth" && rc.Transport != "bluetooth") continue;
                if (_activeTransport == "lan" && rc.Transport != "lan") continue;

                if (rc.Transport == "bluetooth" && rc.BtWriter != null)
                {
                    lock (rc.WriteLock)
                    {
                        try
                        {
                            rc.BtWriter.WriteString(rawJson + "\n");
                            AwaitOp<uint>((IAsyncOperation<uint>)rc.BtWriter.StoreAsync());
                        }
                        catch { }
                    }
                }
                else if (rc.Transport == "lan" && rc.WsStream != null)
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
                { "btAdvertising", _rfcommProvider != null },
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

        // ==================== MINIMAL RFC 6455 WEBSOCKET FRAMING ====================

        private static string ReadWsFrame(NetworkStream stream)
        {
            int b1 = stream.ReadByte();
            if (b1 < 0) return null;
            int b2 = stream.ReadByte();
            if (b2 < 0) return null;

            int opcode = b1 & 0x0F;
            if (opcode == 0x8) return null; // Close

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
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = (byte)(data[i] ^ mask[i % 4]);
                }
            }

            if (opcode == 0x9) // Ping -> Pong
            {
                SendWsControl(stream, 0xA, data);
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
            byte[] payload = Encoding.UTF8.GetBytes(text);
            SendWsFrame(stream, writeLock, 0x81, payload);
        }

        private static void SendWsControl(NetworkStream stream, int opcode, byte[] payload)
        {
            SendWsFrame(stream, new object(), (byte)(0x80 | opcode), payload);
        }

        private static void SendWsFrame(NetworkStream stream, object writeLock, byte firstByte, byte[] payload)
        {
            lock (writeLock)
            {
                try
                {
                    MemoryStream ms = new MemoryStream();
                    ms.WriteByte(firstByte);
                    if (payload.Length < 126)
                    {
                        ms.WriteByte((byte)payload.Length);
                    }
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
            Id = id;
            Tcp = tcp;
            Stream = stream;
        }
    }

    internal sealed class RemoteClient
    {
        public string Id;
        public string Transport;
        public string Name;
        public string Os = "unknown";
        public StreamSocket BtSocket;
        public DataWriter BtWriter;
        public TcpClient WsTcp;
        public NetworkStream WsStream;
        public object WriteLock = new object();

        public RemoteClient(string id, string transport, string name)
        {
            Id = id;
            Transport = transport;
            Name = name;
        }
    }

    internal static class LocalInputInjector
    {
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;

        private static readonly Dictionary<string, ushort> VkMap = BuildVkMap();

        private static Dictionary<string, ushort> BuildVkMap()
        {
            Dictionary<string, ushort> m = new Dictionary<string, ushort>();
            for (char c = 'A'; c <= 'Z'; c++) m["Key" + c] = (ushort)c;
            for (char c = '0'; c <= '9'; c++) m["Digit" + c] = (ushort)c;
            for (int f = 1; f <= 12; f++) m["F" + f] = (ushort)(0x6F + f);
            m["Escape"] = 0x1B;
            m["Tab"] = 0x09;
            m["CapsLock"] = 0x14;
            m["ShiftLeft"] = 0xA0;
            m["ShiftRight"] = 0xA1;
            m["ControlLeft"] = 0xA2;
            m["ControlRight"] = 0xA3;
            m["AltLeft"] = 0xA4;
            m["AltRight"] = 0xA5;
            m["MetaLeft"] = 0x5B;
            m["MetaRight"] = 0x5C;
            m["Space"] = 0x20;
            m["Enter"] = 0x0D;
            m["Backspace"] = 0x08;
            m["Delete"] = 0x2E;
            m["Insert"] = 0x2D;
            m["Home"] = 0x24;
            m["End"] = 0x23;
            m["PageUp"] = 0x21;
            m["PageDown"] = 0x22;
            m["ArrowLeft"] = 0x25;
            m["ArrowUp"] = 0x26;
            m["ArrowRight"] = 0x27;
            m["ArrowDown"] = 0x28;
            m["Minus"] = 0xBD;
            m["Equal"] = 0xBB;
            m["BracketLeft"] = 0xDB;
            m["BracketRight"] = 0xDD;
            m["Backslash"] = 0xDC;
            m["Semicolon"] = 0xBA;
            m["Quote"] = 0xDE;
            m["Comma"] = 0xBC;
            m["Period"] = 0xBE;
            m["Slash"] = 0xBF;
            m["Backquote"] = 0xC0;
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
                else
                {
                    SendKey(vk, false);
                    SendKey(vk, true);
                }
            }
            else if (t == "text")
            {
                string text = msg.ContainsKey("text") ? Convert.ToString(msg["text"]) : "";
                foreach (char ch in text)
                {
                    INPUT[] inputs = new INPUT[2];
                    inputs[0].type = INPUT_KEYBOARD;
                    inputs[0].U.ki.wScan = ch;
                    inputs[0].U.ki.dwFlags = KEYEVENTF_UNICODE;
                    inputs[1].type = INPUT_KEYBOARD;
                    inputs[1].U.ki.wScan = ch;
                    inputs[1].U.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
                    SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
                }
            }
            else if (t == "mouse")
            {
                string action = msg.ContainsKey("action") ? Convert.ToString(msg["action"]) : "";
                int dx = msg.ContainsKey("dx") ? Convert.ToInt32(msg["dx"]) : 0;
                int dy = msg.ContainsKey("dy") ? Convert.ToInt32(msg["dy"]) : 0;
                if (action == "move") SendMouse(MOUSEEVENTF_MOVE, dx, dy, 0);
                else if (action == "click") { SendMouse(MOUSEEVENTF_LEFTDOWN, 0, 0, 0); SendMouse(MOUSEEVENTF_LEFTUP, 0, 0, 0); }
                else if (action == "rclick") { SendMouse(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0); SendMouse(MOUSEEVENTF_RIGHTUP, 0, 0, 0); }
                else if (action == "down") SendMouse(MOUSEEVENTF_LEFTDOWN, 0, 0, 0);
                else if (action == "up") SendMouse(MOUSEEVENTF_LEFTUP, 0, 0, 0);
                else if (action == "scroll") SendMouse(MOUSEEVENTF_WHEEL, 0, 0, (uint)(-dy * 4));
            }
        }

        private static void SendKey(ushort vk, bool up)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].U.ki.wVk = vk;
            inputs[0].U.ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendMouse(uint flags, int dx, int dy, uint data)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].U.mi.dx = dx;
            inputs[0].U.mi.dy = dy;
            inputs[0].U.mi.mouseData = data;
            inputs[0].U.mi.dwFlags = flags;
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
