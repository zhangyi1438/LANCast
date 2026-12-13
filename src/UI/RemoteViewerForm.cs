using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using LanCast.Core;
using LanCast.Models;
using LanCast.Network;

namespace LanCast.UI
{
    public class DecodedFrame : IDisposable
    {
        public Image Image;
        public MemoryStream Stream;

        public DecodedFrame(Image img, MemoryStream ms)
        {
            Image = img;
            Stream = ms;
        }

        public void Dispose()
        {
            if (Image != null) { try { Image.Dispose(); } catch { } Image = null; }
            if (Stream != null) { try { Stream.Dispose(); } catch { } Stream = null; }
        }
    }

    public class ScreenCanvasControl : Control
    {
        private readonly object _frameLock = new object();
        private DecodedFrame _currentFrame;
        private Rectangle _destRect = Rectangle.Empty;

        public ScreenCanvasControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.Selectable, true);
            BackColor = Color.FromArgb(4, 8, 18);
            TabStop = true;
        }

        public void SetFrame(DecodedFrame frame)
        {
            DecodedFrame old;
            lock (_frameLock)
            {
                old = _currentFrame;
                _currentFrame = frame;
            }
            if (old != null)
            {
                old.Dispose();
            }
            Invalidate();
        }

        public void ApplyDeltaTiles(int screenW, int screenH, List<VideoTile> tiles)
        {
            lock (_frameLock)
            {
                Bitmap fb = _currentFrame != null ? (_currentFrame.Image as Bitmap) : null;
                if (fb == null || fb.Width != screenW || fb.Height != screenH || _currentFrame.Stream != null)
                {
                    Bitmap newFb = new Bitmap(Math.Max(1, screenW), Math.Max(1, screenH), System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                    if (_currentFrame != null && _currentFrame.Image != null)
                    {
                        using (Graphics gCopy = Graphics.FromImage(newFb))
                        {
                            gCopy.DrawImage(_currentFrame.Image, 0, 0, newFb.Width, newFb.Height);
                        }
                        _currentFrame.Dispose();
                    }
                    _currentFrame = new DecodedFrame(newFb, null);
                    fb = newFb;
                }

                using (Graphics g = Graphics.FromImage(fb))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        VideoTile t = tiles[i];
                        using (MemoryStream ms = new MemoryStream(t.JpegBytes, false))
                        using (Image tileImg = Image.FromStream(ms, false, false))
                        {
                            g.DrawImage(tileImg, t.X, t.Y, t.Width, t.Height);
                        }
                    }
                }
            }
            Invalidate();
        }

        public bool TryMapPointToNormalized(Point clientPt, out double nx, out double ny)
        {
            Rectangle r = _destRect;
            if (r.Width <= 0 || r.Height <= 0)
            {
                nx = 0; ny = 0;
                return false;
            }
            nx = (clientPt.X - r.Left) / (double)r.Width;
            ny = (clientPt.Y - r.Top) / (double)r.Height;
            if (nx < 0.0) nx = 0.0;
            if (nx > 1.0) nx = 1.0;
            if (ny < 0.0) ny = 0.0;
            if (ny > 1.0) ny = 1.0;
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            lock (_frameLock)
            {
                if (_currentFrame == null || _currentFrame.Image == null)
                {
                    e.Graphics.Clear(BackColor);
                    using (Brush br = new SolidBrush(Theme.TextMuted))
                    {
                        StringFormat sf = new StringFormat();
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        e.Graphics.DrawString("正在等待远程画面...", Theme.FontTitle, br, ClientRectangle, sf);
                    }
                    _destRect = Rectangle.Empty;
                    return;
                }

                Image img = _currentFrame.Image;
                float imgAspect = (float)img.Width / Math.Max(1, img.Height);
                float ctlAspect = (float)ClientSize.Width / Math.Max(1, ClientSize.Height);

                int drawW, drawH;
                if (ctlAspect > imgAspect)
                {
                    drawH = ClientSize.Height;
                    drawW = (int)(drawH * imgAspect);
                }
                else
                {
                    drawW = ClientSize.Width;
                    drawH = (int)(drawW / imgAspect);
                }
                int drawX = (ClientSize.Width - drawW) / 2;
                int drawY = (ClientSize.Height - drawH) / 2;
                Rectangle newRect = new Rectangle(drawX, drawY, Math.Max(1, drawW), Math.Max(1, drawH));

                if (newRect != _destRect || drawX > 0 || drawY > 0)
                {
                    e.Graphics.Clear(BackColor);
                }
                _destRect = newRect;

                e.Graphics.CompositingMode = CompositingMode.SourceCopy;
                e.Graphics.CompositingQuality = CompositingQuality.HighSpeed;
                e.Graphics.InterpolationMode = (drawW == img.Width && drawH == img.Height)
                    ? InterpolationMode.NearestNeighbor
                    : InterpolationMode.Low;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                e.Graphics.DrawImage(img, _destRect);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                lock (_frameLock)
                {
                    if (_currentFrame != null)
                    {
                        _currentFrame.Dispose();
                        _currentFrame = null;
                    }
                }
            }
            base.Dispose(disposing);
        }
    }

    public class RemoteViewerForm : Form
    {
        private readonly LanCastClient _client = new LanCastClient();
        private readonly AudioPlaybackService _audioPlayer = new AudioPlaybackService();
        private readonly ClipboardService _localClipboard = new ClipboardService();

        private readonly string _host;
        private readonly int _port;
        private readonly string _password;

        private readonly Panel _toolbar;
        private readonly ComboBox _cbMonitor;
        private readonly ComboBox _cbScale;
        private readonly ComboBox _cbQuality;
        private readonly ComboBox _cbFps;
        private readonly ComboBox _cbShortcut;
        private readonly Button _btnAudio;
        private readonly Button _btnClip;
        private readonly Button _btnFiles;
        private readonly Button _btnFullscreen;
        private readonly Label _lblPerm;
        private readonly Label _lblStats;
        private readonly ScreenCanvasControl _canvas;
        private readonly System.Windows.Forms.Timer _statsTimer;

        private bool _canControl;
        private bool _audioOn = true;
        private bool _autoClipSync = true;
        private bool _suppressSettingsEvent;
        private bool _isFullscreen;
        private FormBorderStyle _savedBorder;
        private FormWindowState _savedState;
        private Rectangle _savedBounds;
        private string _lastRemoteClip = "";

        private int _frameCounter;
        private long _byteCounter;
        private int _lastRtt = -1;
        private int _lastW;
        private int _lastH;

        // Dedicated non-blocking JPEG & Delta-Tile decoder queue
        private class DecodeJob
        {
            public bool IsDelta;
            public byte[] FullJpeg;
            public int W;
            public int H;
            public List<VideoTile> Tiles;
        }
        private readonly object _decodeQueueLock = new object();
        private readonly Queue<DecodeJob> _decodeQueue = new Queue<DecodeJob>();
        private readonly AutoResetEvent _decodeWake = new AutoResetEvent(false);
        private Thread _decodeThread;
        private volatile bool _decodeRunning = true;

        private FileTransferDialog _fileDialog;

        public RemoteViewerForm(string host, int port, string password)
        {
            _host = host;
            _port = port;
            _password = password;

            Text = string.Format("LanCast 远程控制 - {0}:{1}", host, port);
            Size = new Size(1220, 760);
            MinimumSize = new Size(880, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgDark;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontNormal;
            KeyPreview = true;
            Icon = Theme.CreateAppIcon();

            // Top Toolbar
            _toolbar = new Panel();
            _toolbar.Dock = DockStyle.Top;
            _toolbar.Height = 46;
            _toolbar.BackColor = Theme.PanelBg;
            Controls.Add(_toolbar);

            int x = 10;
            _lblPerm = Theme.CreateLabel("连接中...", Theme.Amber, Theme.FontBold);
            _lblPerm.Location = new Point(x, 14);
            _toolbar.Controls.Add(_lblPerm);
            x += 86;

            _cbMonitor = Theme.CreateComboBox(165);
            _cbMonitor.Location = new Point(x, 10);
            _cbMonitor.SelectedIndexChanged += delegate { PushSettings(); };
            _toolbar.Controls.Add(_cbMonitor);
            x += 173;

            _cbScale = Theme.CreateComboBox(82);
            _cbScale.Items.AddRange(new object[] { "100%", "75%", "50%" });
            _cbScale.SelectedIndex = 0;
            _cbScale.Location = new Point(x, 10);
            _cbScale.SelectedIndexChanged += delegate { PushSettings(); };
            _toolbar.Controls.Add(_cbScale);
            x += 90;

            _cbQuality = Theme.CreateComboBox(86);
            _cbQuality.Items.AddRange(new object[] { "画质 90", "画质 75", "画质 60", "画质 45", "画质 30" });
            _cbQuality.SelectedIndex = 1;
            _cbQuality.Location = new Point(x, 10);
            _cbQuality.SelectedIndexChanged += delegate { PushSettings(); };
            _toolbar.Controls.Add(_cbQuality);
            x += 94;

            _cbFps = Theme.CreateComboBox(84);
            _cbFps.Items.AddRange(new object[] { "60 FPS", "30 FPS", "25 FPS", "15 FPS", "10 FPS" });
            _cbFps.SelectedIndex = 1;
            _cbFps.Location = new Point(x, 10);
            _cbFps.SelectedIndexChanged += delegate { PushSettings(); };
            _toolbar.Controls.Add(_cbFps);
            x += 92;

            _btnAudio = Theme.CreateButton("音频:开", Theme.PanelAlt, 72, 28);
            _btnAudio.Location = new Point(x, 9);
            _btnAudio.Click += delegate
            {
                _audioOn = !_audioOn;
                _audioPlayer.Muted = !_audioOn;
                _btnAudio.Text = _audioOn ? "音频:开" : "音频:关";
                PushSettings();
                _canvas.Focus();
            };
            _toolbar.Controls.Add(_btnAudio);
            x += 80;

            _cbShortcut = Theme.CreateComboBox(120);
            _cbShortcut.Items.AddRange(new object[]
            {
                "快捷键...",
                "Win 开始菜单",
                "Win+D 桌面",
                "Alt+Tab 切换",
                "Alt+F4 关闭",
                "Ctrl+Shift+Esc",
                "Ctrl+C 复制",
                "Ctrl+V 粘贴",
                "PrintScreen",
                "锁定主机"
            });
            _cbShortcut.SelectedIndex = 0;
            _cbShortcut.Location = new Point(x, 10);
            _cbShortcut.SelectedIndexChanged += OnShortcutSelected;
            _toolbar.Controls.Add(_cbShortcut);
            x += 128;

            _btnClip = Theme.CreateButton("剪贴板", Theme.PanelAlt, 68, 28);
            _btnClip.Location = new Point(x, 9);
            _btnClip.Click += OnClipboardButtonClick;
            _toolbar.Controls.Add(_btnClip);
            x += 76;

            _btnFiles = Theme.CreateButton("文件", Theme.PanelAlt, 58, 28);
            _btnFiles.Location = new Point(x, 9);
            _btnFiles.Click += OnFilesButtonClick;
            _toolbar.Controls.Add(_btnFiles);
            x += 66;

            _btnFullscreen = Theme.CreateButton("全屏 F11", Theme.Accent, 78, 28);
            _btnFullscreen.Location = new Point(x, 9);
            _btnFullscreen.Click += delegate { ToggleFullscreen(); };
            _toolbar.Controls.Add(_btnFullscreen);

            // Bottom Status Bar
            Panel statusBar = new Panel();
            statusBar.Dock = DockStyle.Bottom;
            statusBar.Height = 26;
            statusBar.BackColor = Theme.PanelBg;
            Controls.Add(statusBar);

            _lblStats = Theme.CreateLabel("正在连接远程主机...", Theme.TextMuted, Theme.FontMono);
            _lblStats.Location = new Point(10, 5);
            statusBar.Controls.Add(_lblStats);

            // Screen Canvas
            _canvas = new ScreenCanvasControl();
            _canvas.Dock = DockStyle.Fill;
            _canvas.MouseMove += OnCanvasMouseMove;
            _canvas.MouseDown += OnCanvasMouseDown;
            _canvas.MouseUp += OnCanvasMouseUp;
            _canvas.MouseWheel += OnCanvasMouseWheel;
            Controls.Add(_canvas);
            _canvas.BringToFront();

            // Client Events
            _client.Authenticated += OnAuthenticated;
            _client.AuthFailed += OnAuthFailed;
            _client.VideoFrameReceived += OnVideoFrame;
            _client.VideoDeltaReceived += OnVideoDelta;
            _client.AudioPacketReceived += OnAudioPacket;
            _client.ClipboardReceived += OnRemoteClipboard;
            _client.MonitorsUpdated += OnMonitorsUpdated;
            _client.PermissionChanged += OnPermissionChanged;
            _client.LatencyUpdated += delegate(int rtt) { _lastRtt = rtt; };
            _client.FileListChanged += delegate
            {
                SafeUi(delegate
                {
                    if (_fileDialog != null && !_fileDialog.IsDisposed) _fileDialog.RefreshFilesAsync();
                });
            };
            _client.Disconnected += OnDisconnected;

            _localClipboard.ClipboardTextChanged += delegate(string txt)
            {
                if (_autoClipSync && _client.IsConnected && txt != _lastRemoteClip)
                {
                    _client.SendClipboard(txt);
                }
            };

            _statsTimer = new System.Windows.Forms.Timer();
            _statsTimer.Interval = 1000;
            _statsTimer.Tick += OnStatsTick;
            _statsTimer.Start();

            _decodeThread = new Thread(DecodeLoop);
            _decodeThread.IsBackground = true;
            _decodeThread.Name = "LanCast-JpegDecode";
            _decodeThread.Start();

            Shown += delegate { BeginConnect(); };
            FormClosing += delegate
            {
                _decodeRunning = false;
                _decodeWake.Set();
                _statsTimer.Stop();
                _localClipboard.Dispose();
                _client.Dispose();
                _audioPlayer.Dispose();
            };
        }

        private void BeginConnect()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    _client.Connect(_host, _port, _password, Environment.MachineName);
                }
                catch (Exception ex)
                {
                    SafeUi(delegate
                    {
                        MessageBox.Show(this, "无法连接到远程主机:\r\n" + ex.Message, "连接失败",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        Close();
                    });
                }
            });
        }

        private void OnAuthenticated(ClientAuthInfo info)
        {
            SafeUi(delegate
            {
                Text = string.Format("LanCast 远程控制 - {0} ({1}:{2})", info.MachineName, _host, _port);
                _canControl = info.CanControl;
                UpdatePermLabel();

                _suppressSettingsEvent = true;
                PopulateMonitors(info.Monitors, info.MonitorIndex);
                _audioOn = info.AudioEnabled;
                _audioPlayer.Muted = !_audioOn;
                _btnAudio.Text = _audioOn ? "音频:开" : "音频:关";
                _btnFiles.Enabled = info.FileTransferEnabled;
                _suppressSettingsEvent = false;

                if (info.ClipboardEnabled)
                {
                    _localClipboard.Start();
                }
                _canvas.Focus();
            });
        }

        private void OnAuthFailed(string reason)
        {
            SafeUi(delegate
            {
                MessageBox.Show(this, reason, "认证失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Close();
            });
        }

        private void OnVideoFrame(byte[] jpegBytes, int w, int h, int monIdx, long ts)
        {
            Interlocked.Increment(ref _frameCounter);
            Interlocked.Add(ref _byteCounter, jpegBytes.Length);
            _lastW = w;
            _lastH = h;

            lock (_decodeQueueLock)
            {
                // Full frame supersedes older queued frames
                _decodeQueue.Clear();
                _decodeQueue.Enqueue(new DecodeJob { IsDelta = false, FullJpeg = jpegBytes, W = w, H = h });
            }
            _decodeWake.Set();
        }

        private void OnVideoDelta(int w, int h, List<VideoTile> tiles, int totalBytes)
        {
            Interlocked.Increment(ref _frameCounter);
            Interlocked.Add(ref _byteCounter, totalBytes);
            _lastW = w;
            _lastH = h;

            lock (_decodeQueueLock)
            {
                _decodeQueue.Enqueue(new DecodeJob { IsDelta = true, W = w, H = h, Tiles = tiles });
            }
            _decodeWake.Set();
        }

        private void DecodeLoop()
        {
            while (_decodeRunning)
            {
                DecodeJob job = null;
                lock (_decodeQueueLock)
                {
                    if (_decodeQueue.Count > 0) job = _decodeQueue.Dequeue();
                }
                if (job == null)
                {
                    _decodeWake.WaitOne(100);
                    continue;
                }

                try
                {
                    if (!job.IsDelta && job.FullJpeg != null)
                    {
                        MemoryStream ms = new MemoryStream(job.FullJpeg, false);
                        Image img = Image.FromStream(ms, false, false);
                        _canvas.SetFrame(new DecodedFrame(img, ms));
                    }
                    else if (job.IsDelta && job.Tiles != null)
                    {
                        _canvas.ApplyDeltaTiles(job.W, job.H, job.Tiles);
                    }
                }
                catch { }
            }
        }

        private void OnAudioPacket(byte[] pcmBytes, int sampleRate, int channels)
        {
            if (_audioOn)
            {
                _audioPlayer.PlayPcm16(pcmBytes, sampleRate, channels);
            }
        }

        private void OnRemoteClipboard(string text)
        {
            _lastRemoteClip = text ?? "";
            if (_autoClipSync)
            {
                _localClipboard.SetTextSafe(_lastRemoteClip);
            }
        }

        private void OnMonitorsUpdated(List<MonitorInfo> mons)
        {
            SafeUi(delegate
            {
                _suppressSettingsEvent = true;
                PopulateMonitors(mons, _cbMonitor.SelectedIndex >= 0 ? _cbMonitor.SelectedIndex : 0);
                _suppressSettingsEvent = false;
            });
        }

        private void OnPermissionChanged(bool canCtrl)
        {
            SafeUi(delegate
            {
                _canControl = canCtrl;
                UpdatePermLabel();
            });
        }

        private void OnDisconnected(string reason)
        {
            SafeUi(delegate
            {
                if (!IsDisposed)
                {
                    _lblPerm.Text = "已断开";
                    _lblPerm.ForeColor = Theme.Red;
                    _lblStats.Text = reason;
                }
            });
        }

        private void UpdatePermLabel()
        {
            _lblPerm.Text = _canControl ? "完全控制" : "仅观看";
            _lblPerm.ForeColor = _canControl ? Theme.Green : Theme.Amber;
        }

        private void PopulateMonitors(List<MonitorInfo> mons, int selectedIdx)
        {
            _cbMonitor.Items.Clear();
            if (mons != null && mons.Count > 0)
            {
                for (int i = 0; i < mons.Count; i++)
                {
                    _cbMonitor.Items.Add(mons[i].name);
                }
                _cbMonitor.SelectedIndex = (selectedIdx >= 0 && selectedIdx < mons.Count) ? selectedIdx : 0;
            }
            else
            {
                _cbMonitor.Items.Add("显示器 1");
                _cbMonitor.SelectedIndex = 0;
            }
        }

        private void PushSettings()
        {
            if (_suppressSettingsEvent || !_client.IsConnected) return;
            int monIdx = Math.Max(0, _cbMonitor.SelectedIndex);
            int scale = _cbScale.SelectedIndex == 1 ? 75 : (_cbScale.SelectedIndex == 2 ? 50 : 100);
            int[] qMap = new int[] { 90, 75, 60, 45, 30 };
            int quality = (_cbQuality.SelectedIndex >= 0 && _cbQuality.SelectedIndex < qMap.Length) ? qMap[_cbQuality.SelectedIndex] : 75;
            int[] fpsMap = new int[] { 60, 30, 25, 15, 10 };
            int fps = (_cbFps.SelectedIndex >= 0 && _cbFps.SelectedIndex < fpsMap.Length) ? fpsMap[_cbFps.SelectedIndex] : 25;

            _client.SendSettings(monIdx, quality, fps, scale, _audioOn);
            _canvas.Focus();
        }

        private void OnShortcutSelected(object sender, EventArgs e)
        {
            int idx = _cbShortcut.SelectedIndex;
            if (idx <= 0) return;
            string[] map = new string[]
            {
                "", "win", "win_d", "alt_tab", "alt_f4", "ctrl_shift_esc", "ctrl_c", "ctrl_v", "print_screen", "lock"
            };
            if (_canControl && idx < map.Length)
            {
                _client.SendShortcut(map[idx]);
            }
            _cbShortcut.SelectedIndex = 0;
            _canvas.Focus();
        }

        private void OnClipboardButtonClick(object sender, EventArgs e)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "剪贴板同步 & 中文直输";
                dlg.Size = new Size(480, 310);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Theme.BgDark;
                dlg.ForeColor = Theme.TextPrimary;
                dlg.Font = Theme.FontNormal;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;

                CheckBox chkAuto = Theme.CreateCheckBox("开启剪贴板双向自动同步", _autoClipSync);
                chkAuto.Location = new Point(16, 12);
                chkAuto.CheckedChanged += delegate { _autoClipSync = chkAuto.Checked; };
                dlg.Controls.Add(chkAuto);

                TextBox txt = new TextBox();
                txt.Multiline = true;
                txt.ScrollBars = ScrollBars.Vertical;
                txt.Location = new Point(16, 42);
                txt.Size = new Size(432, 165);
                txt.BackColor = Theme.InputBg;
                txt.ForeColor = Theme.TextPrimary;
                txt.BorderStyle = BorderStyle.FixedSingle;
                txt.Text = string.IsNullOrEmpty(_lastRemoteClip) ? _localClipboard.GetTextSafe() : _lastRemoteClip;
                dlg.Controls.Add(txt);

                Button btnSend = Theme.CreateButton("发到远程剪贴板", Theme.Accent, 134, 34);
                btnSend.Location = new Point(16, 220);
                btnSend.Click += delegate { _client.SendClipboard(txt.Text); };

                Button btnType = Theme.CreateButton("直接键入远程光标", Theme.Green, 140, 34);
                btnType.Location = new Point(162, 220);
                btnType.Click += delegate
                {
                    if (_canControl) _client.SendText(txt.Text);
                    dlg.Close();
                };

                Button btnPull = Theme.CreateButton("拉取远程剪贴板", Theme.PanelAlt, 134, 34);
                btnPull.Location = new Point(314, 220);
                btnPull.Click += delegate
                {
                    _client.RequestClipboard();
                    Thread.Sleep(150);
                    txt.Text = _lastRemoteClip;
                };

                dlg.Controls.Add(btnSend);
                dlg.Controls.Add(btnType);
                dlg.Controls.Add(btnPull);
                dlg.ShowDialog(this);
            }
            _canvas.Focus();
        }

        private void OnFilesButtonClick(object sender, EventArgs e)
        {
            if (_fileDialog == null || _fileDialog.IsDisposed)
            {
                _fileDialog = new FileTransferDialog(_client);
            }
            _fileDialog.Show(this);
            _fileDialog.BringToFront();
        }

        private void ToggleFullscreen()
        {
            if (!_isFullscreen)
            {
                _savedBorder = FormBorderStyle;
                _savedState = WindowState;
                _savedBounds = Bounds;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
                _btnFullscreen.Text = "退出 F11";
                _isFullscreen = true;
            }
            else
            {
                FormBorderStyle = _savedBorder;
                WindowState = _savedState;
                Bounds = _savedBounds;
                _btnFullscreen.Text = "全屏 F11";
                _isFullscreen = false;
            }
            _canvas.Focus();
        }

        private void OnCanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (!_canControl || !_client.IsConnected) return;
            double nx, ny;
            if (_canvas.TryMapPointToNormalized(e.Location, out nx, out ny))
            {
                // Lock-free coalesced binary sender: zero UI blocking, native polling rate, never drops final position
                _client.SendMouseMoveFast(nx, ny);
            }
        }

        private void OnCanvasMouseDown(object sender, MouseEventArgs e)
        {
            _canvas.Focus();
            if (!_canControl || !_client.IsConnected) return;
            double nx, ny;
            if (_canvas.TryMapPointToNormalized(e.Location, out nx, out ny))
            {
                _client.SendMouse("down", nx, ny, MapMouseButton(e.Button), 0);
            }
        }

        private void OnCanvasMouseUp(object sender, MouseEventArgs e)
        {
            if (!_canControl || !_client.IsConnected) return;
            double nx, ny;
            if (_canvas.TryMapPointToNormalized(e.Location, out nx, out ny))
            {
                _client.SendMouse("up", nx, ny, MapMouseButton(e.Button), 0);
            }
        }

        private void OnCanvasMouseWheel(object sender, MouseEventArgs e)
        {
            if (!_canControl || !_client.IsConnected) return;
            double nx, ny;
            if (_canvas.TryMapPointToNormalized(e.Location, out nx, out ny))
            {
                _client.SendMouse("wheel", nx, ny, "left", e.Delta);
            }
        }

        private static string MapMouseButton(MouseButtons btn)
        {
            if (btn == MouseButtons.Right) return "right";
            if (btn == MouseButtons.Middle) return "middle";
            return "left";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys keyCode = keyData & Keys.KeyCode;
            if (keyCode == Keys.F11)
            {
                ToggleFullscreen();
                return true;
            }
            if (_canControl && _client.IsConnected && _canvas.Focused)
            {
                // Forward Tab, Arrows, Escape, Alt combinations directly to remote
                if (keyCode == Keys.Tab || keyCode == Keys.Up || keyCode == Keys.Down ||
                    keyCode == Keys.Left || keyCode == Keys.Right || keyCode == Keys.Escape)
                {
                    _client.SendKey((int)keyCode, true);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F11)
            {
                e.Handled = true;
                return;
            }
            if (_canControl && _client.IsConnected && _canvas.Focused)
            {
                _client.SendKey(e.KeyValue, true);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F11)
            {
                e.Handled = true;
                return;
            }
            if (_canControl && _client.IsConnected && _canvas.Focused)
            {
                _client.SendKey(e.KeyValue, false);
                e.Handled = true;
            }
            base.OnKeyUp(e);
        }

        private void OnStatsTick(object sender, EventArgs e)
        {
            int fps = Interlocked.Exchange(ref _frameCounter, 0);
            long bytes = Interlocked.Exchange(ref _byteCounter, 0);
            double kbps = bytes / 1024.0;
            string rttStr = _lastRtt >= 0 ? (_lastRtt + " ms") : "--";
            string resStr = _lastW > 0 ? string.Format("{0}x{1}", _lastW, _lastH) : "--";
            if (_client.IsConnected)
            {
                _lblStats.Text = string.Format("实时状态: {0} FPS  |  延迟: {1}  |  带宽: {2:F0} KB/s  |  画面: {3}  |  按 F11 切换全屏",
                    fps, rttStr, kbps, resStr);
            }
        }

        private void SafeUi(Action act)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(act);
                else act();
            }
            catch { }
        }
    }
}
