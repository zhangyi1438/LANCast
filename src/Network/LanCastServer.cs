using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using LanCast.Core;
using LanCast.Models;
using LanCast.Native;
using LanCast.Web;

namespace LanCast.Network
{
    public class LanCastServer : IDisposable
    {
        private class ClientSession
        {
            public string SessionId;
            public string Token;
            public string RemoteIp;
            public string ClientName;
            public string ClientType;
            public TcpClient Tcp;
            public NetworkStream Stream;
            public readonly object SendLock = new object();
            public volatile bool Authenticated;
            public volatile bool CanControl;
            public volatile bool AudioEnabled;
            public volatile int MonitorIndex;
            public volatile int Quality;
            public volatile int TargetFps;
            public volatile int ScalePercent;
            public volatile bool NeedsKeyFrame;
            public volatile bool SupportsDelta;
            public volatile bool NeedsSharpRefinement;
            public volatile bool Closed;
            public long LastFrameSentMs;
            public long LastMotionMs;
            public double AvgSendMs;
            public DateTime ConnectedAt;
            public byte[] PendingVideoPacket;
            public int SenderScheduled; // 0 = idle, 1 = pump running
        }

        public event Action<string> LogMessage;
        public event Action<List<ClientSessionInfo>> ClientsChanged;

        private readonly HostConfig _config;
        private readonly ScreenCaptureService _capture = new ScreenCaptureService();
        private readonly InputInjector _input = new InputInjector();
        private readonly AudioLoopbackService _audio = new AudioLoopbackService();
        private readonly ClipboardService _clipboard = new ClipboardService();
        private readonly FileTransferService _files;

        private readonly object _sessionsLock = new object();
        private readonly List<ClientSession> _sessions = new List<ClientSession>();
        private readonly Dictionary<string, ClientSession> _tokenMap = new Dictionary<string, ClientSession>();

        private TcpListener _listener;
        private Thread _acceptThread;
        private Thread _captureThread;
        private readonly AutoResetEvent _captureWakeEvent = new AutoResetEvent(false);
        private volatile bool _running;
        private volatile bool _disposed;
        private bool _loggedBackend;

        public HostConfig Config
        {
            get { return _config; }
        }

        public FileTransferService Files
        {
            get { return _files; }
        }

        public bool IsRunning
        {
            get { return _running; }
        }

        public LanCastServer(HostConfig config)
        {
            _config = config ?? new HostConfig();
            _files = new FileTransferService(_config.SharedFolder);
            _audio.AudioPacketCaptured += OnAudioPacketCaptured;
            _audio.StatusChanged += delegate(string msg) { Log(msg); };
            _clipboard.ClipboardTextChanged += OnHostClipboardChanged;
        }

        public void Start()
        {
            if (_running || _disposed) return;

            _files.SharedFolder = _config.SharedFolder;
            _listener = new TcpListener(IPAddress.Any, _config.Port);
            _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _listener.Start(32);

            _running = true;

            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "LanCast-HttpAccept";
            _acceptThread.Start();

            _captureThread = new Thread(VideoBroadcastLoop);
            _captureThread.IsBackground = true;
            _captureThread.Name = "LanCast-VideoLoop";
            _captureThread.Start();

            if (_config.EnableAudio)
            {
                _audio.Start();
            }
            if (_config.EnableClipboardSync)
            {
                _clipboard.Start();
            }

            Log(string.Format("投屏与远程服务已启动，监听端口: {0}", _config.Port));
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _captureWakeEvent.Set();

            try { if (_listener != null) _listener.Stop(); } catch { }
            _listener = null;

            _audio.Stop();
            _clipboard.Stop();

            List<ClientSession> copy;
            lock (_sessionsLock)
            {
                copy = new List<ClientSession>(_sessions);
                _sessions.Clear();
                _tokenMap.Clear();
            }
            for (int i = 0; i < copy.Count; i++)
            {
                CloseSession(copy[i], "服务端已停止");
            }
            _input.ReleaseAllKeys();
            NotifyClientsChanged();
            Log("投屏与远程服务已停止");
        }

        public void ApplyConfigChanges()
        {
            _files.SharedFolder = _config.SharedFolder;
            if (_running)
            {
                if (_config.EnableAudio && !_audio.IsRunning) _audio.Start();
                else if (!_config.EnableAudio && _audio.IsRunning) _audio.Stop();

                if (_config.EnableClipboardSync) _clipboard.Start();
                else _clipboard.Stop();
            }
        }

        public List<ClientSessionInfo> GetConnectedClients()
        {
            List<ClientSessionInfo> list = new List<ClientSessionInfo>();
            lock (_sessionsLock)
            {
                for (int i = 0; i < _sessions.Count; i++)
                {
                    ClientSession s = _sessions[i];
                    if (!s.Authenticated || s.Closed) continue;
                    list.Add(new ClientSessionInfo
                    {
                        SessionId = s.SessionId,
                        RemoteIp = s.RemoteIp,
                        ClientName = s.ClientName,
                        ClientType = s.ClientType,
                        CanControl = s.CanControl,
                        ConnectedAt = s.ConnectedAt,
                        MonitorIndex = s.MonitorIndex,
                        Quality = s.Quality,
                        TargetFps = s.TargetFps,
                        ScalePercent = s.ScalePercent,
                        AudioEnabled = s.AudioEnabled
                    });
                }
            }
            return list;
        }

        public void KickClient(string sessionId)
        {
            ClientSession target = null;
            lock (_sessionsLock)
            {
                for (int i = 0; i < _sessions.Count; i++)
                {
                    if (_sessions[i].SessionId == sessionId)
                    {
                        target = _sessions[i];
                        break;
                    }
                }
            }
            if (target != null)
            {
                SendJson(target, new Dictionary<string, object>
                {
                    { "type", "kicked" },
                    { "reason", "已被主机断开连接" }
                });
                CloseSession(target, "主机主动断开");
            }
        }

        public void SetClientControlPermission(string sessionId, bool canControl)
        {
            ClientSession target = null;
            lock (_sessionsLock)
            {
                for (int i = 0; i < _sessions.Count; i++)
                {
                    if (_sessions[i].SessionId == sessionId)
                    {
                        target = _sessions[i];
                        break;
                    }
                }
            }
            if (target != null)
            {
                target.CanControl = canControl;
                if (!canControl)
                {
                    _input.ReleaseAllKeys();
                }
                SendJson(target, new Dictionary<string, object>
                {
                    { "type", "permission" },
                    { "canControl", canControl }
                });
                NotifyClientsChanged();
            }
        }

        private void AcceptLoop()
        {
            while (_running && _listener != null)
            {
                try
                {
                    TcpClient tcp = _listener.AcceptTcpClient();
                    tcp.NoDelay = true;
                    tcp.SendBufferSize = 131072;
                    tcp.ReceiveBufferSize = 65536;
                    ThreadPool.QueueUserWorkItem(HandleTcpConnection, tcp);
                }
                catch (SocketException)
                {
                    if (!_running) break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch { }
            }
        }

        private void HandleTcpConnection(object state)
        {
            TcpClient tcp = (TcpClient)state;
            string remoteIp = "unknown";
            try
            {
                IPEndPoint ep = tcp.Client.RemoteEndPoint as IPEndPoint;
                if (ep != null) remoteIp = ep.Address.ToString();

                NetworkStream stream = tcp.GetStream();
                stream.ReadTimeout = 15000;

                // Read HTTP headers up to \r\n\r\n
                byte[] headerBuf = new byte[16384];
                int totalRead = 0;
                int headerEnd = -1;
                while (totalRead < headerBuf.Length)
                {
                    int n = stream.Read(headerBuf, totalRead, headerBuf.Length - totalRead);
                    if (n <= 0) return;
                    totalRead += n;
                    headerEnd = FindHeaderEnd(headerBuf, totalRead);
                    if (headerEnd >= 0) break;
                }
                if (headerEnd < 0) return;

                string headerText = Encoding.UTF8.GetString(headerBuf, 0, headerEnd);
                int bodyStart = headerEnd + 4;
                int leftoverLen = totalRead - bodyStart;
                byte[] leftover = new byte[leftoverLen];
                if (leftoverLen > 0)
                {
                    Buffer.BlockCopy(headerBuf, bodyStart, leftover, 0, leftoverLen);
                }

                string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) return;

                string[] reqParts = lines[0].Split(' ');
                if (reqParts.Length < 2) return;
                string method = reqParts[0].ToUpperInvariant();
                string rawUrl = reqParts[1];

                string path = rawUrl;
                string query = "";
                int qIdx = rawUrl.IndexOf('?');
                if (qIdx >= 0)
                {
                    path = rawUrl.Substring(0, qIdx);
                    query = rawUrl.Substring(qIdx + 1);
                }

                Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon > 0)
                    {
                        string k = lines[i].Substring(0, colon).Trim();
                        string v = lines[i].Substring(colon + 1).Trim();
                        headers[k] = v;
                    }
                }

                Dictionary<string, string> queryParams = ParseQuery(query);

                // WebSocket Upgrade
                string upgrade;
                if (path == "/ws" && headers.TryGetValue("Upgrade", out upgrade) &&
                    upgrade.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string wsKey;
                    if (!headers.TryGetValue("Sec-WebSocket-Key", out wsKey)) return;

                    string accept = WebSocketProtocol.ComputeAcceptKey(wsKey);
                    string resp =
                        "HTTP/1.1 101 Switching Protocols\r\n" +
                        "Upgrade: websocket\r\n" +
                        "Connection: Upgrade\r\n" +
                        "Sec-WebSocket-Accept: " + accept + "\r\n\r\n";
                    byte[] respBytes = Encoding.ASCII.GetBytes(resp);
                    stream.Write(respBytes, 0, respBytes.Length);
                    stream.ReadTimeout = Timeout.Infinite;

                    RunWebSocketSession(tcp, stream, remoteIp);
                    return; // RunWebSocketSession owns tcp lifecycle
                }

                // Regular HTTP API & Web Client
                HandleHttpRequest(stream, method, path, queryParams, headers, leftover);
            }
            catch { }
            finally
            {
                try { tcp.Close(); } catch { }
            }
        }

        private void HandleHttpRequest(
            NetworkStream stream,
            string method,
            string path,
            Dictionary<string, string> query,
            Dictionary<string, string> headers,
            byte[] leftover)
        {
            if (method == "OPTIONS")
            {
                WriteHttpResponse(stream, 204, "No Content", "text/plain", new byte[0]);
                return;
            }

            if (method == "GET" && (path == "/" || path == "/index.html"))
            {
                byte[] html = Encoding.UTF8.GetBytes(WebClientAssets.GetIndexHtml());
                WriteHttpResponse(stream, 200, "OK", "text/html; charset=utf-8", html);
                return;
            }

            if (method == "GET" && path == "/manifest.json")
            {
                byte[] manifest = Encoding.UTF8.GetBytes(WebClientAssets.GetManifestJson());
                WriteHttpResponse(stream, 200, "OK", "application/manifest+json; charset=utf-8", manifest);
                return;
            }

            if (method == "GET" && path == "/icon.svg")
            {
                byte[] svg = Encoding.UTF8.GetBytes(WebClientAssets.GetAppIconSvg());
                WriteHttpResponse(stream, 200, "OK", "image/svg+xml", svg);
                return;
            }

            if (method == "GET" && path == "/api/info")
            {
                List<MonitorInfo> mons = ScreenCaptureService.GetMonitors();
                Dictionary<string, object> info = new Dictionary<string, object>
                {
                    { "machineName", Environment.MachineName },
                    { "requirePassword", _config.RequirePassword },
                    { "allowRemoteControl", _config.AllowRemoteControl },
                    { "audioEnabled", _config.EnableAudio },
                    { "fileTransferEnabled", _config.EnableFileTransfer },
                    { "clipboardEnabled", _config.EnableClipboardSync },
                    { "monitors", mons },
                    { "version", "1.0" }
                };
                WriteJsonResponse(stream, 200, info);
                return;
            }

            if (path.StartsWith("/api/files"))
            {
                if (!_config.EnableFileTransfer)
                {
                    WriteJsonResponse(stream, 403, new Dictionary<string, object> { { "error", "主机未开启文件传输" } });
                    return;
                }

                string token = GetAuthToken(headers, query);
                if (!IsValidToken(token))
                {
                    WriteJsonResponse(stream, 401, new Dictionary<string, object> { { "error", "未认证或会话已过期" } });
                    return;
                }

                if (method == "GET" && path == "/api/files")
                {
                    List<SharedFileItem> list = _files.ListFiles();
                    WriteJsonResponse(stream, 200, new Dictionary<string, object> { { "files", list } });
                    return;
                }

                if (method == "POST" && path == "/api/files/upload")
                {
                    string fileName;
                    if (!query.TryGetValue("name", out fileName) || string.IsNullOrWhiteSpace(fileName))
                    {
                        WriteJsonResponse(stream, 400, new Dictionary<string, object> { { "error", "缺少文件名" } });
                        return;
                    }
                    string safePath = _files.ResolveSafePath(fileName);
                    if (safePath == null)
                    {
                        WriteJsonResponse(stream, 400, new Dictionary<string, object> { { "error", "非法文件名" } });
                        return;
                    }

                    long contentLength = 0;
                    string clHeader;
                    if (headers.TryGetValue("Content-Length", out clHeader))
                    {
                        long.TryParse(clHeader, out contentLength);
                    }
                    if (contentLength < 0 || contentLength > 2L * 1024 * 1024 * 1024)
                    {
                        WriteJsonResponse(stream, 413, new Dictionary<string, object> { { "error", "文件大小超出限制" } });
                        return;
                    }

                    stream.ReadTimeout = 120000;
                    long remaining = contentLength;
                    using (FileStream fs = new FileStream(safePath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        if (leftover.Length > 0 && remaining > 0)
                        {
                            int toWrite = (int)Math.Min(leftover.Length, remaining);
                            fs.Write(leftover, 0, toWrite);
                            remaining -= toWrite;
                        }
                        byte[] buf = new byte[65536];
                        while (remaining > 0)
                        {
                            int toRead = (int)Math.Min(buf.Length, remaining);
                            int n = stream.Read(buf, 0, toRead);
                            if (n <= 0) break;
                            fs.Write(buf, 0, n);
                            remaining -= n;
                        }
                    }

                    Log(string.Format("收到上传文件: {0} ({1} 字节)", Path.GetFileName(safePath), contentLength));
                    BroadcastJson(new Dictionary<string, object> { { "type", "file_list_changed" } });
                    WriteJsonResponse(stream, 200, new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "name", Path.GetFileName(safePath) },
                        { "size", contentLength }
                    });
                    return;
                }

                if (method == "GET" && path == "/api/files/download")
                {
                    string fileName;
                    if (!query.TryGetValue("name", out fileName))
                    {
                        WriteJsonResponse(stream, 400, new Dictionary<string, object> { { "error", "缺少文件名" } });
                        return;
                    }
                    string safePath = _files.ResolveSafePath(fileName);
                    if (safePath == null || !File.Exists(safePath))
                    {
                        WriteJsonResponse(stream, 404, new Dictionary<string, object> { { "error", "文件不存在" } });
                        return;
                    }

                    FileInfo fi = new FileInfo(safePath);
                    string encodedName = Uri.EscapeDataString(fi.Name);
                    string header =
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/octet-stream\r\n" +
                        "Content-Length: " + fi.Length + "\r\n" +
                        "Content-Disposition: attachment; filename*=UTF-8''" + encodedName + "\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] hdrBytes = Encoding.UTF8.GetBytes(header);
                    stream.Write(hdrBytes, 0, hdrBytes.Length);

                    byte[] buf = new byte[65536];
                    using (FileStream fs = new FileStream(safePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        int n;
                        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                        {
                            stream.Write(buf, 0, n);
                        }
                    }
                    return;
                }

                if (method == "DELETE" && path == "/api/files")
                {
                    string fileName;
                    if (query.TryGetValue("name", out fileName) && _files.DeleteFile(fileName))
                    {
                        BroadcastJson(new Dictionary<string, object> { { "type", "file_list_changed" } });
                        WriteJsonResponse(stream, 200, new Dictionary<string, object> { { "ok", true } });
                    }
                    else
                    {
                        WriteJsonResponse(stream, 404, new Dictionary<string, object> { { "error", "删除失败或文件不存在" } });
                    }
                    return;
                }
            }

            WriteHttpResponse(stream, 404, "Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("404 Not Found"));
        }

        private void RunWebSocketSession(TcpClient tcp, NetworkStream stream, string remoteIp)
        {
            ClientSession session = new ClientSession
            {
                SessionId = Guid.NewGuid().ToString("N").Substring(0, 10),
                RemoteIp = remoteIp,
                ClientName = remoteIp,
                ClientType = "web",
                Tcp = tcp,
                Stream = stream,
                Authenticated = false,
                CanControl = false,
                AudioEnabled = _config.EnableAudio,
                MonitorIndex = _config.DefaultMonitorIndex,
                Quality = _config.DefaultQuality,
                TargetFps = _config.DefaultFps,
                ScalePercent = _config.DefaultScalePercent,
                NeedsKeyFrame = true,
                ConnectedAt = DateTime.Now
            };

            lock (_sessionsLock)
            {
                _sessions.Add(session);
            }

            try
            {
                while (_running && !session.Closed)
                {
                    WsFrame frame = WebSocketProtocol.ReadMessage(stream);
                    if (frame == null) break;

                    if (frame.Opcode == WsOpcode.Close)
                    {
                        break;
                    }
                    if (frame.Opcode == WsOpcode.Ping)
                    {
                        SendWsRaw(session, WsOpcode.Pong, frame.Payload);
                        continue;
                    }
                    if (frame.Opcode == WsOpcode.Binary)
                    {
                        HandleClientBinaryInput(session, frame.Payload);
                    }
                    else if (frame.Opcode == WsOpcode.Text)
                    {
                        string text = Encoding.UTF8.GetString(frame.Payload);
                        HandleClientJsonMessage(session, text);
                    }
                }
            }
            catch { }
            finally
            {
                CloseSession(session, "连接已关闭");
            }
        }

        private void HandleClientBinaryInput(ClientSession session, byte[] data)
        {
            if (!session.Authenticated || !_config.AllowRemoteControl || !session.CanControl)
            {
                return;
            }
            if (data == null || data.Length < 4) return;
            byte pktType = data[0];

            if (pktType == WebSocketProtocol.PacketTypeMouseMove && data.Length >= 5)
            {
                ushort ux = (ushort)(data[1] | (data[2] << 8));
                ushort uy = (ushort)(data[3] | (data[4] << 8));
                _input.HandleMouseMoveFast(ux, uy, session.MonitorIndex);
                _captureWakeEvent.Set();
            }
            else if (pktType == WebSocketProtocol.PacketTypeMouseEvent && data.Length >= 9)
            {
                byte action = data[1];
                byte btn = data[2];
                ushort ux = (ushort)(data[3] | (data[4] << 8));
                ushort uy = (ushort)(data[5] | (data[6] << 8));
                short delta = (short)(data[7] | (data[8] << 8));
                _input.HandleMouseEventFast(action, btn, ux, uy, delta, session.MonitorIndex);
                _captureWakeEvent.Set();
            }
            else if (pktType == WebSocketProtocol.PacketTypeKeyEvent && data.Length >= 4)
            {
                bool isDown = data[1] != 0;
                int vk = data[2] | (data[3] << 8);
                _input.HandleKey(vk, isDown);
                _captureWakeEvent.Set();
            }
        }

        private void HandleClientJsonMessage(ClientSession session, string json)
        {
            Dictionary<string, object> msg = JsonHelper.DeserializeDict(json);
            string type = JsonHelper.GetString(msg, "type", "");

            if (type == "auth")
            {
                HandleAuthMessage(session, msg);
                return;
            }

            if (!session.Authenticated)
            {
                SendJson(session, new Dictionary<string, object>
                {
                    { "type", "auth_result" },
                    { "ok", false },
                    { "error", "请先完成身份认证" }
                });
                return;
            }

            if (type == "ping")
            {
                SendJson(session, new Dictionary<string, object>
                {
                    { "type", "pong" },
                    { "t", JsonHelper.GetLong(msg, "t", 0) }
                });
                return;
            }

            if (type == "settings")
            {
                if (msg.ContainsKey("monitorIndex"))
                {
                    session.MonitorIndex = JsonHelper.GetInt(msg, "monitorIndex", session.MonitorIndex);
                    session.NeedsKeyFrame = true;
                }
                if (msg.ContainsKey("quality"))
                {
                    int q = JsonHelper.GetInt(msg, "quality", session.Quality);
                    if (q < 10) q = 10;
                    if (q > 95) q = 95;
                    session.Quality = q;
                    session.NeedsKeyFrame = true;
                }
                if (msg.ContainsKey("fps"))
                {
                    int fps = JsonHelper.GetInt(msg, "fps", session.TargetFps);
                    if (fps < 1) fps = 1;
                    if (fps > 60) fps = 60;
                    session.TargetFps = fps;
                }
                if (msg.ContainsKey("scale"))
                {
                    int sc = JsonHelper.GetInt(msg, "scale", session.ScalePercent);
                    if (sc < 30) sc = 30;
                    if (sc > 100) sc = 100;
                    session.ScalePercent = sc;
                    session.NeedsKeyFrame = true;
                }
                if (msg.ContainsKey("audio"))
                {
                    session.AudioEnabled = JsonHelper.GetBool(msg, "audio", session.AudioEnabled);
                }
                _captureWakeEvent.Set();
                return;
            }

            if (type == "refresh_monitors")
            {
                _input.InvalidateMonitorCache();
                SendJson(session, new Dictionary<string, object>
                {
                    { "type", "monitors" },
                    { "monitors", ScreenCaptureService.GetMonitors() }
                });
                session.NeedsKeyFrame = true;
                _captureWakeEvent.Set();
                return;
            }

            if (type == "clipboard_get")
            {
                if (_config.EnableClipboardSync)
                {
                    SendJson(session, new Dictionary<string, object>
                    {
                        { "type", "clipboard" },
                        { "text", _clipboard.GetTextSafe() }
                    });
                }
                return;
            }

            if (type == "clipboard_set")
            {
                if (_config.EnableClipboardSync)
                {
                    string clipText = JsonHelper.GetString(msg, "text", "");
                    _clipboard.SetTextSafe(clipText);
                }
                return;
            }

            // Remote Input requires permission
            if (!_config.AllowRemoteControl || !session.CanControl)
            {
                return;
            }

            if (type == "mouse")
            {
                string action = JsonHelper.GetString(msg, "action", "move");
                double nx = JsonHelper.GetDouble(msg, "x", 0.5);
                double ny = JsonHelper.GetDouble(msg, "y", 0.5);
                string button = JsonHelper.GetString(msg, "button", "left");
                int delta = JsonHelper.GetInt(msg, "delta", 0);
                _input.HandleMouse(action, nx, ny, button, delta, session.MonitorIndex);
                _captureWakeEvent.Set();
            }
            else if (type == "key")
            {
                int vk = JsonHelper.GetInt(msg, "vk", 0);
                bool down = JsonHelper.GetBool(msg, "down", true);
                _input.HandleKey(vk, down);
                _captureWakeEvent.Set();
            }
            else if (type == "text")
            {
                string text = JsonHelper.GetString(msg, "text", "");
                _input.InjectUnicodeText(text);
                _captureWakeEvent.Set();
            }
            else if (type == "shortcut")
            {
                string name = JsonHelper.GetString(msg, "name", "");
                _input.TriggerShortcut(name);
                _captureWakeEvent.Set();
            }
        }

        private void HandleAuthMessage(ClientSession session, Dictionary<string, object> msg)
        {
            string password = JsonHelper.GetString(msg, "password", "");
            string clientName = JsonHelper.GetString(msg, "clientName", session.RemoteIp);
            string clientType = JsonHelper.GetString(msg, "clientType", "web");
            session.SupportsDelta = JsonHelper.GetBool(msg, "supportsDelta", false);

            session.ClientName = string.IsNullOrWhiteSpace(clientName) ? session.RemoteIp : clientName;
            session.ClientType = clientType;

            if (_config.RequirePassword && !ConstantTimeEquals(password, _config.Password ?? ""))
            {
                Log(string.Format("拒绝来自 {0} ({1}) 的连接: 访问密码错误", session.RemoteIp, session.ClientName));
                SendJson(session, new Dictionary<string, object>
                {
                    { "type", "auth_result" },
                    { "ok", false },
                    { "error", "访问密码错误" }
                });
                return;
            }

            if (session.Closed)
            {
                return;
            }

            session.Token = GenerateSecureToken();
            session.CanControl = _config.AllowRemoteControl;
            session.Authenticated = true;
            session.NeedsKeyFrame = true;
            _captureWakeEvent.Set();

            lock (_sessionsLock)
            {
                _tokenMap[session.Token] = session;
            }

            List<MonitorInfo> mons = ScreenCaptureService.GetMonitors();
            SendJson(session, new Dictionary<string, object>
            {
                { "type", "auth_result" },
                { "ok", true },
                { "token", session.Token },
                { "canControl", session.CanControl },
                { "machineName", Environment.MachineName },
                { "monitors", mons },
                { "audioEnabled", _config.EnableAudio },
                { "fileTransferEnabled", _config.EnableFileTransfer },
                { "clipboardEnabled", _config.EnableClipboardSync },
                { "settings", new Dictionary<string, object>
                    {
                        { "monitorIndex", session.MonitorIndex },
                        { "quality", session.Quality },
                        { "fps", session.TargetFps },
                        { "scale", session.ScalePercent },
                        { "audio", session.AudioEnabled }
                    }
                }
            });

            Log(string.Format("设备已接入: {0} ({1} / {2}) - 权限: {3}",
                session.RemoteIp,
                session.ClientName,
                session.ClientType == "desktop" ? "桌面端" : (session.ClientType == "mobile" ? "手机端" : "浏览器"),
                session.CanControl ? "完全控制" : "仅观看"));
            NotifyClientsChanged();
        }

        private void VideoBroadcastLoop()
        {
            Stopwatch sw = Stopwatch.StartNew();
            bool timerBoosted = false;

            try
            {
                while (_running)
                {
                    List<ClientSession> active = new List<ClientSession>();
                    lock (_sessionsLock)
                    {
                        for (int i = 0; i < _sessions.Count; i++)
                        {
                            ClientSession s = _sessions[i];
                            if (s.Authenticated && !s.Closed)
                            {
                                active.Add(s);
                            }
                        }
                    }

                    if (active.Count == 0)
                    {
                        if (timerBoosted)
                        {
                            Win32Native.timeEndPeriod(1);
                            timerBoosted = false;
                        }
                        _captureWakeEvent.WaitOne(120);
                        continue;
                    }

                    if (!timerBoosted)
                    {
                        Win32Native.timeBeginPeriod(1);
                        timerBoosted = true;
                    }

                    long nowMs = sw.ElapsedMilliseconds;
                    long nextDueWaitMs = 33;

                    // Only enable delta encoding when all active clients share the same monitor/scale or single client
                    bool canUseSharedDelta = (active.Count == 1 && active[0].SupportsDelta);

                    Dictionary<string, CapturedFrame> frameCache = new Dictionary<string, CapturedFrame>();

                    for (int i = 0; i < active.Count; i++)
                    {
                        ClientSession s = active[i];
                        int interval = Math.Max(14, 1000 / Math.Max(1, s.TargetFps));
                        long elapsed = nowMs - s.LastFrameSentMs;

                        // Sharp refinement: if a previous fullscreen motion frame lowered quality due to Wi-Fi load,
                        // send a crisp full-quality frame 280ms after motion settles!
                        bool refineDue = s.NeedsSharpRefinement && (nowMs - s.LastMotionMs >= 280);

                        if (!s.NeedsKeyFrame && !refineDue && elapsed < interval)
                        {
                            long remain = interval - elapsed;
                            if (remain < nextDueWaitMs) nextDueWaitMs = remain;
                            continue;
                        }

                        // Skip capture work if this client still has an unsent video frame in flight
                        if (!s.NeedsKeyFrame && Volatile.Read(ref s.PendingVideoPacket) != null)
                        {
                            if (4 < nextDueWaitMs) nextDueWaitMs = 4;
                            continue;
                        }

                        try
                        {
                            bool forceFull = s.NeedsKeyFrame || refineDue;
                            bool useDelta = canUseSharedDelta && s.SupportsDelta && !forceFull;

                            // Wi-Fi adaptive bitrate for full-screen motion frames (keeps FPS smooth 25-60 even on weak Wi-Fi)
                            int fullQ = s.Quality;
                            bool qualityReduced = false;
                            if (!refineDue && !s.NeedsKeyFrame)
                            {
                                if (s.AvgSendMs > 70) { fullQ = Math.Max(46, s.Quality - 28); qualityReduced = true; }
                                else if (s.AvgSendMs > 40) { fullQ = Math.Max(56, s.Quality - 16); qualityReduced = true; }
                                else if (s.AvgSendMs > 24) { fullQ = Math.Max(66, s.Quality - 8); qualityReduced = true; }
                            }
                            else if (refineDue)
                            {
                                fullQ = Math.Max(s.Quality, 88);
                            }

                            string cacheKey = s.MonitorIndex + "_" + fullQ + "_" + s.ScalePercent + "_" + (forceFull ? "F" : (useDelta ? "D" : "N"));
                            CapturedFrame frame;
                            if (!frameCache.TryGetValue(cacheKey, out frame))
                            {
                                frame = _capture.CaptureFrame(
                                    s.MonitorIndex,
                                    fullQ,
                                    s.ScalePercent,
                                    _config.ShowCursor,
                                    forceFull,
                                    useDelta,
                                    Math.Max(s.Quality, 82));
                                frameCache[cacheKey] = frame;

                                if (!_loggedBackend && frame != null)
                                {
                                    _loggedBackend = true;
                                    Log("当前屏幕采集引擎: " + _capture.ActiveBackend);
                                }
                            }

                            if (frame != null && frame.Changed)
                            {
                                byte[] packet = null;
                                if (frame.IsDelta && frame.Tiles != null && frame.Tiles.Count > 0)
                                {
                                    packet = WebSocketProtocol.BuildVideoDeltaPacket(
                                        (byte)frame.MonitorIndex,
                                        frame.Width,
                                        frame.Height,
                                        frame.Tiles);
                                }
                                else if (frame.JpegBytes != null)
                                {
                                    packet = WebSocketProtocol.BuildVideoPacket(
                                        (byte)frame.MonitorIndex,
                                        frame.Width,
                                        frame.Height,
                                        frame.TimestampMs,
                                        frame.JpegBytes);
                                }

                                if (packet != null)
                                {
                                    s.NeedsKeyFrame = false;
                                    s.LastFrameSentMs = nowMs;
                                    if (refineDue)
                                    {
                                        s.NeedsSharpRefinement = false;
                                    }
                                    else if (!frame.IsDelta && qualityReduced)
                                    {
                                        s.NeedsSharpRefinement = true;
                                        s.LastMotionMs = nowMs;
                                    }
                                    EnqueueLatestVideoPacket(s, packet);
                                }
                            }
                        }
                        catch { }

                        if (interval < nextDueWaitMs) nextDueWaitMs = interval;
                    }

                    int waitMs = (int)Math.Max(2, Math.Min(16, nextDueWaitMs));
                    _captureWakeEvent.WaitOne(waitMs);
                }
            }
            finally
            {
                if (timerBoosted)
                {
                    Win32Native.timeEndPeriod(1);
                }
            }
        }

        // Single-slot latest-frame conflation pump: always sends freshest frame, never queues stale video frames
        private void EnqueueLatestVideoPacket(ClientSession session, byte[] packet)
        {
            if (session == null || session.Closed) return;
            Interlocked.Exchange(ref session.PendingVideoPacket, packet);
            if (Interlocked.CompareExchange(ref session.SenderScheduled, 1, 0) == 0)
            {
                ThreadPool.QueueUserWorkItem(PumpSessionVideo, session);
            }
        }

        private void PumpSessionVideo(object state)
        {
            ClientSession session = (ClientSession)state;
            Stopwatch sw = new Stopwatch();
            try
            {
                while (!session.Closed && _running)
                {
                    byte[] pkt = Interlocked.Exchange(ref session.PendingVideoPacket, null);
                    if (pkt == null) break;
                    sw.Restart();
                    SendWsRaw(session, WsOpcode.Binary, pkt);
                    sw.Stop();
                    double ms = sw.Elapsed.TotalMilliseconds;
                    session.AvgSendMs = session.AvgSendMs <= 0.1 ? ms : (session.AvgSendMs * 0.72 + ms * 0.28);
                }
            }
            finally
            {
                Interlocked.Exchange(ref session.SenderScheduled, 0);
                if (!session.Closed && _running && Volatile.Read(ref session.PendingVideoPacket) != null)
                {
                    if (Interlocked.CompareExchange(ref session.SenderScheduled, 1, 0) == 0)
                    {
                        ThreadPool.QueueUserWorkItem(PumpSessionVideo, session);
                    }
                }
            }
        }

        private void OnAudioPacketCaptured(byte[] pcmBytes, int sampleRate, int channels)
        {
            if (!_running || !_config.EnableAudio) return;

            List<ClientSession> targets = new List<ClientSession>();
            lock (_sessionsLock)
            {
                for (int i = 0; i < _sessions.Count; i++)
                {
                    ClientSession s = _sessions[i];
                    if (s.Authenticated && !s.Closed && s.AudioEnabled)
                    {
                        targets.Add(s);
                    }
                }
            }
            if (targets.Count == 0) return;

            byte[] packet = WebSocketProtocol.BuildAudioPacket(sampleRate, (byte)channels, 16, pcmBytes);
            for (int i = 0; i < targets.Count; i++)
            {
                ClientSession s = targets[i];
                // Only send audio if lock isn't heavily contested
                if (Monitor.TryEnter(s.SendLock, 15))
                {
                    try
                    {
                        if (!s.Closed)
                        {
                            WebSocketProtocol.WriteFrame(s.Stream, WsOpcode.Binary, packet, false);
                        }
                    }
                    catch
                    {
                        CloseSession(s, "音频发送断开");
                    }
                    finally
                    {
                        Monitor.Exit(s.SendLock);
                    }
                }
            }
        }

        private void OnHostClipboardChanged(string text)
        {
            if (!_running || !_config.EnableClipboardSync) return;
            BroadcastJson(new Dictionary<string, object>
            {
                { "type", "clipboard" },
                { "text", text }
            });
        }

        private void BroadcastJson(Dictionary<string, object> obj)
        {
            List<ClientSession> targets;
            lock (_sessionsLock)
            {
                targets = new List<ClientSession>(_sessions);
            }
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Authenticated && !targets[i].Closed)
                {
                    SendJson(targets[i], obj);
                }
            }
        }

        private void SendJson(ClientSession session, Dictionary<string, object> obj)
        {
            if (session == null || session.Closed) return;
            byte[] payload = Encoding.UTF8.GetBytes(JsonHelper.Serialize(obj));
            SendWsRaw(session, WsOpcode.Text, payload);
        }

        private void SendWsRaw(ClientSession session, WsOpcode opcode, byte[] payload)
        {
            if (session == null || session.Closed) return;
            lock (session.SendLock)
            {
                if (session.Closed) return;
                try
                {
                    WebSocketProtocol.WriteFrame(session.Stream, opcode, payload, false);
                }
                catch
                {
                    CloseSession(session, "发送数据失败");
                }
            }
        }

        private void CloseSession(ClientSession session, string reason)
        {
            if (session == null) return;
            bool wasAuthenticated = session.Authenticated;
            bool wasController = session.CanControl;
            if (session.Closed) return;
            session.Closed = true;
            session.Authenticated = false;

            lock (_sessionsLock)
            {
                _sessions.Remove(session);
                if (!string.IsNullOrEmpty(session.Token))
                {
                    _tokenMap.Remove(session.Token);
                }
            }

            try { session.Tcp.Close(); } catch { }

            if (wasController)
            {
                _input.ReleaseAllKeys();
            }

            if (wasAuthenticated)
            {
                Log(string.Format("设备已断开: {0} ({1}) - {2}", session.RemoteIp, session.ClientName, reason));
                NotifyClientsChanged();
            }
        }

        private bool IsValidToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            lock (_sessionsLock)
            {
                ClientSession s;
                return _tokenMap.TryGetValue(token, out s) && s != null && s.Authenticated && !s.Closed;
            }
        }

        private static string GetAuthToken(Dictionary<string, string> headers, Dictionary<string, string> query)
        {
            string token;
            if (headers.TryGetValue("X-Auth-Token", out token) && !string.IsNullOrEmpty(token))
            {
                return token;
            }
            if (query.TryGetValue("token", out token) && !string.IsNullOrEmpty(token))
            {
                return token;
            }
            return "";
        }

        private static string GenerateSecureToken()
        {
            byte[] buf = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            StringBuilder sb = new StringBuilder(32);
            for (int i = 0; i < buf.Length; i++)
            {
                sb.Append(buf[i].ToString("x2"));
            }
            return sb.ToString();
        }

        private static bool ConstantTimeEquals(string a, string b)
        {
            if (a == null) a = "";
            if (b == null) b = "";
            byte[] ba = Encoding.UTF8.GetBytes(a);
            byte[] bb = Encoding.UTF8.GetBytes(b);
            int diff = ba.Length ^ bb.Length;
            int minLen = Math.Min(ba.Length, bb.Length);
            for (int i = 0; i < minLen; i++)
            {
                diff |= (ba[i] ^ bb[i]);
            }
            return diff == 0;
        }

        private static int FindHeaderEnd(byte[] buf, int length)
        {
            for (int i = 0; i <= length - 4; i++)
            {
                if (buf[i] == '\r' && buf[i + 1] == '\n' && buf[i + 2] == '\r' && buf[i + 3] == '\n')
                {
                    return i;
                }
            }
            return -1;
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return map;
            string[] parts = query.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.IsNullOrEmpty(parts[i])) continue;
                int eq = parts[i].IndexOf('=');
                if (eq >= 0)
                {
                    string k = Uri.UnescapeDataString(parts[i].Substring(0, eq).Replace('+', ' '));
                    string v = Uri.UnescapeDataString(parts[i].Substring(eq + 1).Replace('+', ' '));
                    map[k] = v;
                }
                else
                {
                    string k = Uri.UnescapeDataString(parts[i].Replace('+', ' '));
                    map[k] = "";
                }
            }
            return map;
        }

        private static void WriteJsonResponse(NetworkStream stream, int statusCode, object obj)
        {
            string statusText = statusCode == 200 ? "OK" : (statusCode == 401 ? "Unauthorized" : (statusCode == 403 ? "Forbidden" : (statusCode == 404 ? "Not Found" : "Error")));
            byte[] body = Encoding.UTF8.GetBytes(JsonHelper.Serialize(obj));
            WriteHttpResponse(stream, statusCode, statusText, "application/json; charset=utf-8", body);
        }

        private static void WriteHttpResponse(NetworkStream stream, int code, string statusText, string contentType, byte[] body)
        {
            string header =
                "HTTP/1.1 " + code + " " + statusText + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Cache-Control: no-cache\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Headers: X-Auth-Token, Content-Type\r\n" +
                "Access-Control-Allow-Methods: GET, POST, DELETE, OPTIONS\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hdrBytes = Encoding.ASCII.GetBytes(header);
            stream.Write(hdrBytes, 0, hdrBytes.Length);
            if (body.Length > 0)
            {
                stream.Write(body, 0, body.Length);
            }
        }

        private void Log(string msg)
        {
            Action<string> h = LogMessage;
            if (h != null) h(msg);
        }

        private void NotifyClientsChanged()
        {
            Action<List<ClientSessionInfo>> h = ClientsChanged;
            if (h != null) h(GetConnectedClients());
        }

        public void Dispose()
        {
            _disposed = true;
            Stop();
            _capture.Dispose();
            _audio.Dispose();
            _clipboard.Dispose();
        }
    }
}
