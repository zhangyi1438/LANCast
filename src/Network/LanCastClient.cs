using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using LanCast.Models;

namespace LanCast.Network
{
    public class ClientAuthInfo
    {
        public string Token { get; set; }
        public string MachineName { get; set; }
        public bool CanControl { get; set; }
        public bool AudioEnabled { get; set; }
        public bool FileTransferEnabled { get; set; }
        public bool ClipboardEnabled { get; set; }
        public List<MonitorInfo> Monitors { get; set; }
        public int MonitorIndex { get; set; }
        public int Quality { get; set; }
        public int Fps { get; set; }
        public int ScalePercent { get; set; }
    }

    public class LanCastClient : IDisposable
    {
        public event Action<ClientAuthInfo> Authenticated;
        public event Action<string> AuthFailed;
        public event Action<byte[], int, int, int, long> VideoFrameReceived;
        public event Action<int, int, List<LanCast.Core.VideoTile>, int> VideoDeltaReceived;
        public event Action<byte[], int, int> AudioPacketReceived;
        public event Action<string> ClipboardReceived;
        public event Action<List<MonitorInfo>> MonitorsUpdated;
        public event Action<bool> PermissionChanged;
        public event Action<int> LatencyUpdated;
        public event Action FileListChanged;
        public event Action<string> Disconnected;

        private TcpClient _tcp;
        private NetworkStream _stream;
        private Thread _readThread;
        private Thread _pingThread;
        private Thread _mouseSendThread;
        private readonly AutoResetEvent _mouseWake = new AutoResetEvent(false);
        private readonly object _sendLock = new object();

        // Lock-free latest mouse position slot: -1 means empty, otherwise (ux << 16) | uy
        private int _pendingMousePacked = -1;

        private string _host;
        private int _port;
        private string _token;
        private volatile bool _connected;
        private volatile bool _disposed;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public string Host { get { return _host; } }
        public int Port { get { return _port; } }
        public string Token { get { return _token; } }
        public bool IsConnected { get { return _connected; } }

        public void Connect(string host, int port, string password, string clientName)
        {
            Disconnect();
            _host = host;
            _port = port;

            _tcp = new TcpClient();
            _tcp.NoDelay = true;
            _tcp.ReceiveBufferSize = 262144;
            _tcp.SendBufferSize = 65536;

            IAsyncResult ar = _tcp.BeginConnect(host, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(5000))
            {
                try { _tcp.Close(); } catch { }
                throw new TimeoutException("连接远程主机超时");
            }
            _tcp.EndConnect(ar);

            _stream = _tcp.GetStream();
            _stream.ReadTimeout = 10000;

            // RFC 6455 Client Handshake
            byte[] keyBytes = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(keyBytes);
            }
            string wsKey = Convert.ToBase64String(keyBytes);
            string expectedAccept = WebSocketProtocol.ComputeAcceptKey(wsKey);

            string req =
                "GET /ws HTTP/1.1\r\n" +
                "Host: " + host + ":" + port + "\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                "Sec-WebSocket-Key: " + wsKey + "\r\n" +
                "Sec-WebSocket-Version: 13\r\n\r\n";
            byte[] reqBytes = Encoding.ASCII.GetBytes(req);
            _stream.Write(reqBytes, 0, reqBytes.Length);

            // Read handshake response headers
            MemoryStream hdrMs = new MemoryStream();
            byte[] b = new byte[1];
            int matchState = 0;
            while (hdrMs.Length < 8192)
            {
                int n = _stream.Read(b, 0, 1);
                if (n <= 0) throw new IOException("WebSocket 握手意外中断");
                hdrMs.WriteByte(b[0]);
                if ((matchState == 0 && b[0] == '\r') ||
                    (matchState == 1 && b[0] == '\n') ||
                    (matchState == 2 && b[0] == '\r') ||
                    (matchState == 3 && b[0] == '\n'))
                {
                    matchState++;
                    if (matchState == 4) break;
                }
                else
                {
                    matchState = (b[0] == '\r') ? 1 : 0;
                }
            }

            string respHdr = Encoding.ASCII.GetString(hdrMs.ToArray());
            if (!respHdr.StartsWith("HTTP/1.1 101") || respHdr.IndexOf(expectedAccept, StringComparison.Ordinal) < 0)
            {
                throw new InvalidOperationException("WebSocket 协议握手失败");
            }

            _stream.ReadTimeout = Timeout.Infinite;
            _connected = true;

            _readThread = new Thread(ReadLoop);
            _readThread.IsBackground = true;
            _readThread.Name = "LanCast-ClientRead";
            _readThread.Start();

            _pingThread = new Thread(PingLoop);
            _pingThread.IsBackground = true;
            _pingThread.Name = "LanCast-ClientPing";
            _pingThread.Start();

            _mouseSendThread = new Thread(MouseSendLoop);
            _mouseSendThread.IsBackground = true;
            _mouseSendThread.Priority = ThreadPriority.AboveNormal;
            _mouseSendThread.Name = "LanCast-MouseSend";
            _mouseSendThread.Start();

            // Send authentication payload
            SendJson(new Dictionary<string, object>
            {
                { "type", "auth" },
                { "password", password ?? "" },
                { "clientName", string.IsNullOrWhiteSpace(clientName) ? Environment.MachineName : clientName },
                { "clientType", "desktop" },
                { "supportsDelta", true }
            });
        }

        public void Disconnect()
        {
            bool wasConnected = _connected;
            _connected = false;
            _mouseWake.Set();
            try
            {
                if (_stream != null && wasConnected)
                {
                    lock (_sendLock)
                    {
                        try { WebSocketProtocol.WriteFrame(_stream, WsOpcode.Close, new byte[0], true); } catch { }
                    }
                }
            }
            catch { }
            try { if (_tcp != null) _tcp.Close(); } catch { }
            _tcp = null;
            _stream = null;
        }

        // Non-blocking lock-free coalesced 5-byte binary mouse move sender (UI thread returns instantly)
        public void SendMouseMoveFast(double nx, double ny)
        {
            if (!_connected) return;
            ushort ux = WebSocketProtocol.ToNormUInt16(nx);
            ushort uy = WebSocketProtocol.ToNormUInt16(ny);
            int packed = (ux << 16) | uy;
            Interlocked.Exchange(ref _pendingMousePacked, packed);
            _mouseWake.Set();
        }

        public void SendMouse(string action, double nx, double ny, string button, int delta)
        {
            if (!_connected) return;
            if (action == "move")
            {
                SendMouseMoveFast(nx, ny);
                return;
            }

            // Clear any older queued move because this event already carries the exact current coordinates
            Interlocked.Exchange(ref _pendingMousePacked, -1);

            byte actionCode = 0;
            if (action == "down") actionCode = WebSocketProtocol.MouseActionDown;
            else if (action == "up") actionCode = WebSocketProtocol.MouseActionUp;
            else if (action == "wheel") actionCode = WebSocketProtocol.MouseActionWheel;
            else if (action == "hwheel") actionCode = WebSocketProtocol.MouseActionHWheel;

            if (actionCode != 0)
            {
                byte btnCode = button == "right"
                    ? WebSocketProtocol.MouseButtonRight
                    : (button == "middle" ? WebSocketProtocol.MouseButtonMiddle : WebSocketProtocol.MouseButtonLeft);
                byte[] pkt = WebSocketProtocol.BuildMouseEventPacket(actionCode, btnCode, nx, ny, delta);
                SendBinary(pkt);
                return;
            }

            SendJson(new Dictionary<string, object>
            {
                { "type", "mouse" },
                { "action", action },
                { "x", Math.Round(nx, 5) },
                { "y", Math.Round(ny, 5) },
                { "button", button ?? "left" },
                { "delta", delta }
            });
        }

        public void SendKey(int vkCode, bool isDown)
        {
            if (!_connected) return;
            SendBinary(WebSocketProtocol.BuildKeyEventPacket(vkCode, isDown));
        }

        private void MouseSendLoop()
        {
            byte[] buf = new byte[5];
            buf[0] = WebSocketProtocol.PacketTypeMouseMove;

            while (_connected && !_disposed)
            {
                int packed = Interlocked.Exchange(ref _pendingMousePacked, -1);
                if (packed < 0)
                {
                    _mouseWake.WaitOne(100);
                    continue;
                }

                ushort ux = (ushort)((packed >> 16) & 0xFFFF);
                ushort uy = (ushort)(packed & 0xFFFF);
                buf[1] = (byte)(ux & 0xFF);
                buf[2] = (byte)((ux >> 8) & 0xFF);
                buf[3] = (byte)(uy & 0xFF);
                buf[4] = (byte)((uy >> 8) & 0xFF);

                SendBinary(buf);
            }
        }

        private void SendBinary(byte[] payload)
        {
            if (!_connected || _stream == null) return;
            lock (_sendLock)
            {
                if (!_connected || _stream == null) return;
                try
                {
                    WebSocketProtocol.WriteFrame(_stream, WsOpcode.Binary, payload, true);
                }
                catch
                {
                    HandleDisconnect("发送控制指令失败");
                }
            }
        }

        public void SendText(string text)
        {
            SendJson(new Dictionary<string, object>
            {
                { "type", "text" },
                { "text", text ?? "" }
            });
        }

        public void SendShortcut(string name)
        {
            SendJson(new Dictionary<string, object>
            {
                { "type", "shortcut" },
                { "name", name }
            });
        }

        public void SendSettings(int monitorIndex, int quality, int fps, int scalePercent, bool audio)
        {
            SendJson(new Dictionary<string, object>
            {
                { "type", "settings" },
                { "monitorIndex", monitorIndex },
                { "quality", quality },
                { "fps", fps },
                { "scale", scalePercent },
                { "audio", audio }
            });
        }

        public void RequestClipboard()
        {
            SendJson(new Dictionary<string, object> { { "type", "clipboard_get" } });
        }

        public void SendClipboard(string text)
        {
            SendJson(new Dictionary<string, object>
            {
                { "type", "clipboard_set" },
                { "text", text ?? "" }
            });
        }

        public void RefreshMonitors()
        {
            SendJson(new Dictionary<string, object> { { "type", "refresh_monitors" } });
        }

        // HTTP File Transfer API helpers
        public List<SharedFileItem> ListRemoteFiles()
        {
            string url = string.Format("http://{0}:{1}/api/files?token={2}", _host, _port, Uri.EscapeDataString(_token ?? ""));
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 10000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string json = sr.ReadToEnd();
                Dictionary<string, object> dict = JsonHelper.DeserializeDict(json);
                List<SharedFileItem> result = new List<SharedFileItem>();
                object arrObj;
                if (dict.TryGetValue("files", out arrObj) && arrObj is object[])
                {
                    object[] arr = (object[])arrObj;
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                        if (item == null) continue;
                        result.Add(new SharedFileItem
                        {
                            name = JsonHelper.GetString(item, "name", ""),
                            size = JsonHelper.GetLong(item, "size", 0),
                            modified = JsonHelper.GetString(item, "modified", "")
                        });
                    }
                }
                return result;
            }
        }

        public void UploadFile(string localFilePath, Action<long, long> progressCallback)
        {
            FileInfo fi = new FileInfo(localFilePath);
            string url = string.Format("http://{0}:{1}/api/files/upload?name={2}&token={3}",
                _host, _port, Uri.EscapeDataString(fi.Name), Uri.EscapeDataString(_token ?? ""));

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/octet-stream";
            req.ContentLength = fi.Length;
            req.AllowWriteStreamBuffering = false;
            req.Timeout = 300000;

            using (FileStream fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (Stream reqStream = req.GetRequestStream())
            {
                byte[] buf = new byte[65536];
                long sent = 0;
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    reqStream.Write(buf, 0, n);
                    sent += n;
                    if (progressCallback != null) progressCallback(sent, fi.Length);
                }
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.StatusCode != HttpStatusCode.OK)
                {
                    throw new IOException("上传失败: HTTP " + (int)resp.StatusCode);
                }
            }
        }

        public void DownloadFile(string remoteName, string savePath, Action<long, long> progressCallback)
        {
            string url = string.Format("http://{0}:{1}/api/files/download?name={2}&token={3}",
                _host, _port, Uri.EscapeDataString(remoteName), Uri.EscapeDataString(_token ?? ""));

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 300000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream respStream = resp.GetResponseStream())
            using (FileStream fs = new FileStream(savePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long total = resp.ContentLength;
                long received = 0;
                byte[] buf = new byte[65536];
                int n;
                while ((n = respStream.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, n);
                    received += n;
                    if (progressCallback != null) progressCallback(received, total);
                }
            }
        }

        public void DeleteRemoteFile(string remoteName)
        {
            string url = string.Format("http://{0}:{1}/api/files?name={2}&token={3}",
                _host, _port, Uri.EscapeDataString(remoteName), Uri.EscapeDataString(_token ?? ""));
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "DELETE";
            req.Timeout = 10000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
            }
        }

        private void SendJson(Dictionary<string, object> obj)
        {
            if (!_connected || _stream == null) return;
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(obj));
            lock (_sendLock)
            {
                if (!_connected || _stream == null) return;
                try
                {
                    WebSocketProtocol.WriteFrame(_stream, WsOpcode.Text, payload, true);
                }
                catch
                {
                    HandleDisconnect("发送控制指令失败");
                }
            }
        }

        private void ReadLoop()
        {
            string reason = "连接已断开";
            try
            {
                while (_connected && _stream != null)
                {
                    WsFrame frame = WebSocketProtocol.ReadMessage(_stream);
                    if (frame == null) break;

                    if (frame.Opcode == WsOpcode.Close)
                    {
                        reason = "远程主机关闭了连接";
                        break;
                    }
                    if (frame.Opcode == WsOpcode.Ping)
                    {
                        lock (_sendLock)
                        {
                            if (_connected && _stream != null)
                            {
                                WebSocketProtocol.WriteFrame(_stream, WsOpcode.Pong, frame.Payload, true);
                            }
                        }
                        continue;
                    }
                    if (frame.Opcode == WsOpcode.Binary)
                    {
                        HandleBinaryPacket(frame.Payload);
                    }
                    else if (frame.Opcode == WsOpcode.Text)
                    {
                        string text = Encoding.UTF8.GetString(frame.Payload);
                        HandleTextMessage(text);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_connected) reason = "网络中断: " + ex.Message;
            }
            finally
            {
                HandleDisconnect(reason);
            }
        }

        private void HandleBinaryPacket(byte[] data)
        {
            if (data == null || data.Length < 2) return;
            byte pktType = data[0];

            if (pktType == WebSocketProtocol.PacketTypeVideo && data.Length > 14)
            {
                int monitorIdx = data[1];
                int width = data[2] | (data[3] << 8);
                int height = data[4] | (data[5] << 8);
                long ts = 0;
                for (int i = 0; i < 8; i++)
                {
                    ts |= ((long)data[6 + i]) << (i * 8);
                }
                byte[] jpeg = new byte[data.Length - 14];
                Buffer.BlockCopy(data, 14, jpeg, 0, jpeg.Length);

                Action<byte[], int, int, int, long> h = VideoFrameReceived;
                if (h != null) h(jpeg, width, height, monitorIdx, ts);
            }
            else if (pktType == WebSocketProtocol.PacketTypeVideoDelta && data.Length > 8)
            {
                int width = data[2] | (data[3] << 8);
                int height = data[4] | (data[5] << 8);
                int count = data[6] | (data[7] << 8);
                int pos = 8;
                List<LanCast.Core.VideoTile> tiles = new List<LanCast.Core.VideoTile>(count);
                for (int i = 0; i < count && pos + 12 <= data.Length; i++)
                {
                    int tx = data[pos] | (data[pos + 1] << 8);
                    int ty = data[pos + 2] | (data[pos + 3] << 8);
                    int tw = data[pos + 4] | (data[pos + 5] << 8);
                    int th = data[pos + 6] | (data[pos + 7] << 8);
                    int jlen = data[pos + 8] | (data[pos + 9] << 8) | (data[pos + 10] << 16) | (data[pos + 11] << 24);
                    pos += 12;
                    if (jlen <= 0 || pos + jlen > data.Length) break;
                    byte[] tb = new byte[jlen];
                    Buffer.BlockCopy(data, pos, tb, 0, jlen);
                    pos += jlen;
                    tiles.Add(new LanCast.Core.VideoTile { X = tx, Y = ty, Width = tw, Height = th, JpegBytes = tb });
                }
                if (tiles.Count > 0)
                {
                    Action<int, int, List<LanCast.Core.VideoTile>, int> dh = VideoDeltaReceived;
                    if (dh != null) dh(width, height, tiles, data.Length);
                }
            }
            else if (pktType == WebSocketProtocol.PacketTypeAudio && data.Length > 7)
            {
                int sampleRate = data[1] | (data[2] << 8) | (data[3] << 16) | (data[4] << 24);
                int channels = data[5];
                byte[] pcm = new byte[data.Length - 7];
                Buffer.BlockCopy(data, 7, pcm, 0, pcm.Length);

                Action<byte[], int, int> h = AudioPacketReceived;
                if (h != null) h(pcm, sampleRate, channels);
            }
        }

        private void HandleTextMessage(string json)
        {
            Dictionary<string, object> msg = JsonHelper.DeserializeDict(json);
            string type = JsonHelper.GetString(msg, "type", "");

            if (type == "auth_result")
            {
                bool ok = JsonHelper.GetBool(msg, "ok", false);
                if (!ok)
                {
                    string err = JsonHelper.GetString(msg, "error", "认证失败");
                    Action<string> fh = AuthFailed;
                    if (fh != null) fh(err);
                    return;
                }

                _token = JsonHelper.GetString(msg, "token", "");
                ClientAuthInfo info = new ClientAuthInfo
                {
                    Token = _token,
                    MachineName = JsonHelper.GetString(msg, "machineName", _host),
                    CanControl = JsonHelper.GetBool(msg, "canControl", false),
                    AudioEnabled = JsonHelper.GetBool(msg, "audioEnabled", false),
                    FileTransferEnabled = JsonHelper.GetBool(msg, "fileTransferEnabled", false),
                    ClipboardEnabled = JsonHelper.GetBool(msg, "clipboardEnabled", false),
                    Monitors = ParseMonitors(msg),
                    MonitorIndex = 0,
                    Quality = 72,
                    Fps = 25,
                    ScalePercent = 100
                };

                object settingsObj;
                if (msg.TryGetValue("settings", out settingsObj) && settingsObj is Dictionary<string, object>)
                {
                    Dictionary<string, object> st = (Dictionary<string, object>)settingsObj;
                    info.MonitorIndex = JsonHelper.GetInt(st, "monitorIndex", 0);
                    info.Quality = JsonHelper.GetInt(st, "quality", 72);
                    info.Fps = JsonHelper.GetInt(st, "fps", 25);
                    info.ScalePercent = JsonHelper.GetInt(st, "scale", 100);
                }

                Action<ClientAuthInfo> ah = Authenticated;
                if (ah != null) ah(info);
            }
            else if (type == "pong")
            {
                long t = JsonHelper.GetLong(msg, "t", 0);
                if (t > 0)
                {
                    int rtt = (int)Math.Max(0, _clock.ElapsedMilliseconds - t);
                    Action<int> lh = LatencyUpdated;
                    if (lh != null) lh(rtt);
                }
            }
            else if (type == "clipboard")
            {
                string clip = JsonHelper.GetString(msg, "text", "");
                Action<string> ch = ClipboardReceived;
                if (ch != null) ch(clip);
            }
            else if (type == "monitors")
            {
                List<MonitorInfo> mons = ParseMonitors(msg);
                Action<List<MonitorInfo>> mh = MonitorsUpdated;
                if (mh != null) mh(mons);
            }
            else if (type == "permission")
            {
                bool canCtrl = JsonHelper.GetBool(msg, "canControl", false);
                Action<bool> ph = PermissionChanged;
                if (ph != null) ph(canCtrl);
            }
            else if (type == "file_list_changed")
            {
                Action fh = FileListChanged;
                if (fh != null) fh();
            }
            else if (type == "kicked")
            {
                string reason = JsonHelper.GetString(msg, "reason", "已被主机断开");
                HandleDisconnect(reason);
            }
        }

        private static List<MonitorInfo> ParseMonitors(Dictionary<string, object> msg)
        {
            List<MonitorInfo> list = new List<MonitorInfo>();
            object arrObj;
            if (msg.TryGetValue("monitors", out arrObj) && arrObj is object[])
            {
                object[] arr = (object[])arrObj;
                for (int i = 0; i < arr.Length; i++)
                {
                    Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                    if (m == null) continue;
                    list.Add(new MonitorInfo
                    {
                        index = JsonHelper.GetInt(m, "index", i),
                        name = JsonHelper.GetString(m, "name", "显示器 " + (i + 1)),
                        x = JsonHelper.GetInt(m, "x", 0),
                        y = JsonHelper.GetInt(m, "y", 0),
                        width = JsonHelper.GetInt(m, "width", 1920),
                        height = JsonHelper.GetInt(m, "height", 1080),
                        isPrimary = JsonHelper.GetBool(m, "isPrimary", i == 0)
                    });
                }
            }
            return list;
        }

        private void PingLoop()
        {
            while (_connected && !_disposed)
            {
                for (int i = 0; i < 20 && _connected; i++)
                {
                    Thread.Sleep(100);
                }
                if (_connected && !string.IsNullOrEmpty(_token))
                {
                    SendJson(new Dictionary<string, object>
                    {
                        { "type", "ping" },
                        { "t", _clock.ElapsedMilliseconds }
                    });
                }
            }
        }

        private void HandleDisconnect(string reason)
        {
            if (!_connected) return;
            _connected = false;
            _mouseWake.Set();
            try { if (_tcp != null) _tcp.Close(); } catch { }
            Action<string> h = Disconnected;
            if (h != null) h(reason);
        }

        public void Dispose()
        {
            _disposed = true;
            Disconnect();
        }
    }
}
