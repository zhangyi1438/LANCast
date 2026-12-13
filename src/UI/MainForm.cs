using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using LanCast.Core;
using LanCast.Models;
using LanCast.Network;

namespace LanCast.UI
{
    public class MainForm : Form
    {
        private readonly HostConfig _config = new HostConfig();
        private readonly LanCastServer _server;
        private readonly LanDiscoveryService _discovery = new LanDiscoveryService();

        private readonly NotifyIcon _trayIcon;
        private bool _forceExit;

        // Top Navigation
        private readonly Button _tabHostBtn;
        private readonly Button _tabClientBtn;
        private readonly Panel _hostPanel;
        private readonly Panel _clientPanel;

        // Host Controls
        private readonly Button _btnToggleHost;
        private readonly Label _lblHostStatus;
        private readonly TextBox _txtPort;
        private readonly TextBox _txtPassword;
        private readonly CheckBox _chkRequirePwd;
        private readonly CheckBox _chkAllowControl;
        private readonly CheckBox _chkAudio;
        private readonly CheckBox _chkClipboard;
        private readonly CheckBox _chkFileTransfer;
        private readonly CheckBox _chkShowCursor;
        private readonly ComboBox _cbDefaultMonitor;
        private readonly ComboBox _cbDefaultQuality;
        private readonly ComboBox _cbDefaultFps;
        private readonly TextBox _txtShareUrl;
        private readonly ComboBox _cbLanIp;
        private readonly CheckBox _chkQrWithPin;
        private readonly PictureBox _picQrCode;
        private readonly TextBox _txtSharedFolder;
        private readonly ListView _lvClients;
        private readonly TextBox _txtLog;

        // Client Controls
        private readonly TextBox _txtTargetIp;
        private readonly TextBox _txtTargetPort;
        private readonly TextBox _txtTargetPwd;
        private readonly ListView _lvDevices;
        private readonly Label _lblDiscoveryStatus;

        public MainForm()
        {
            _server = new LanCastServer(_config);
            _server.LogMessage += OnServerLog;
            _server.ClientsChanged += OnClientsChanged;

            Text = "LanCast - Windows 局域网投屏与远程控制";
            Size = new Size(980, 700);
            MinimumSize = new Size(920, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgDark;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontNormal;
            Icon appIcon = Theme.CreateAppIcon();
            Icon = appIcon;

            // System Tray Icon
            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = appIcon;
            _trayIcon.Text = "LanCast 局域网投屏与远程控制";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreWindow(); };
            ContextMenuStrip trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("打开主界面", null, delegate { RestoreWindow(); });
            trayMenu.Items.Add("启动/停止投屏服务", null, delegate { ToggleHostServer(); });
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("完全退出", null, delegate { _forceExit = true; Close(); });
            _trayIcon.ContextMenuStrip = trayMenu;

            // Header Navigation Bar
            Panel navBar = new Panel();
            navBar.Dock = DockStyle.Top;
            navBar.Height = 56;
            navBar.BackColor = Theme.PanelBg;
            Controls.Add(navBar);

            Label brand = Theme.CreateLabel("LanCast 局域网投屏与远程控制", Color.FromArgb(147, 197, 253), Theme.FontTitle);
            brand.Location = new Point(18, 16);
            navBar.Controls.Add(brand);

            _tabHostBtn = Theme.CreateButton("投屏被控端 (共享本机)", Theme.Accent, 185, 36);
            _tabHostBtn.Location = new Point(340, 10);
            _tabHostBtn.Click += delegate { SwitchTab(true); };
            navBar.Controls.Add(_tabHostBtn);

            _tabClientBtn = Theme.CreateButton("远程控制端 (扫描/连接)", Theme.PanelAlt, 195, 36);
            _tabClientBtn.Location = new Point(536, 10);
            _tabClientBtn.Click += delegate { SwitchTab(false); };
            navBar.Controls.Add(_tabClientBtn);

            // Host Panel
            _hostPanel = new Panel();
            _hostPanel.Dock = DockStyle.Fill;
            _hostPanel.Padding = new Padding(16);
            Controls.Add(_hostPanel);

            // Client Panel
            _clientPanel = new Panel();
            _clientPanel.Dock = DockStyle.Fill;
            _clientPanel.Padding = new Padding(16);
            _clientPanel.Visible = false;
            Controls.Add(_clientPanel);

            _hostPanel.BringToFront();

            // Build Host Panel Content
            Panel topCard = CreateCard(16, 14, 926, 114);
            topCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _hostPanel.Controls.Add(topCard);

            _btnToggleHost = Theme.CreateButton("启动投屏与远程服务", Theme.Green, 184, 44);
            _btnToggleHost.Location = new Point(14, 16);
            _btnToggleHost.Click += delegate { ToggleHostServer(); };
            topCard.Controls.Add(_btnToggleHost);

            _lblHostStatus = Theme.CreateLabel("状态: 未启动", Theme.TextMuted, Theme.FontBold);
            _lblHostStatus.Location = new Point(14, 72);
            topCard.Controls.Add(_lblHostStatus);

            Label lblNicCap = Theme.CreateLabel("局域网网卡 IP:", Theme.TextMuted, Theme.FontNormal);
            lblNicCap.Location = new Point(214, 18);
            topCard.Controls.Add(lblNicCap);

            _cbLanIp = Theme.CreateComboBox(160);
            _cbLanIp.Location = new Point(316, 15);
            PopulateLanIps();
            _cbLanIp.SelectedIndexChanged += delegate { UpdateShareUrlPreview(); };
            topCard.Controls.Add(_cbLanIp);

            _chkQrWithPin = Theme.CreateCheckBox("手机扫码自动带密码（免手输）", true);
            _chkQrWithPin.Location = new Point(490, 17);
            _chkQrWithPin.CheckedChanged += delegate { UpdateShareUrlPreview(); };
            topCard.Controls.Add(_chkQrWithPin);

            Label lblUrlCap = Theme.CreateLabel("手机/浏览器地址:", Theme.TextMuted, Theme.FontNormal);
            lblUrlCap.Location = new Point(214, 52);
            topCard.Controls.Add(lblUrlCap);

            _txtShareUrl = Theme.CreateTextBox("", 286);
            _txtShareUrl.ReadOnly = true;
            _txtShareUrl.Font = Theme.FontMono;
            _txtShareUrl.Location = new Point(328, 49);
            topCard.Controls.Add(_txtShareUrl);

            Button btnCopyUrl = Theme.CreateButton("复制地址", Theme.Accent, 82, 26);
            btnCopyUrl.Location = new Point(622, 48);
            btnCopyUrl.Click += delegate
            {
                try { Clipboard.SetText(_txtShareUrl.Text); AppendLog("已复制访问地址: " + _txtShareUrl.Text); }
                catch { }
            };
            topCard.Controls.Add(btnCopyUrl);

            Button btnOpenWeb = Theme.CreateButton("本机浏览器测试", Theme.PanelAlt, 114, 26);
            btnOpenWeb.Location = new Point(710, 48);
            btnOpenWeb.Click += delegate
            {
                if (!_server.IsRunning)
                {
                    MessageBox.Show(this, "请先启动投屏服务！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try { Process.Start(_txtShareUrl.Text); } catch { }
            };
            topCard.Controls.Add(btnOpenWeb);

            Label lblQrHint = Theme.CreateLabel("右侧二维码可用手机相机/微信直接扫码连接（点击二维码可放大）", Theme.TextMuted, Theme.FontNormal);
            lblQrHint.Location = new Point(214, 84);
            topCard.Controls.Add(lblQrHint);

            _picQrCode = new PictureBox();
            _picQrCode.Size = new Size(96, 96);
            _picQrCode.Location = new Point(822, 9);
            _picQrCode.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _picQrCode.SizeMode = PictureBoxSizeMode.Zoom;
            _picQrCode.BackColor = Color.White;
            _picQrCode.Cursor = Cursors.Hand;
            _picQrCode.Click += delegate { ShowLargeQrDialog(); };
            topCard.Controls.Add(_picQrCode);

            // Settings Card (Left) + Features Card (Right)
            Panel secCard = CreateCard(16, 138, 456, 200);
            _hostPanel.Controls.Add(secCard);

            Label secTitle = Theme.CreateLabel("安全与网络设置", Color.FromArgb(147, 197, 253), Theme.FontBold);
            secTitle.Location = new Point(14, 12);
            secCard.Controls.Add(secTitle);

            Label lblPort = Theme.CreateLabel("监听端口:", Theme.TextMuted, Theme.FontNormal);
            lblPort.Location = new Point(14, 46);
            secCard.Controls.Add(lblPort);

            _txtPort = Theme.CreateTextBox(_config.Port.ToString(), 80);
            _txtPort.Location = new Point(88, 43);
            _txtPort.TextChanged += delegate { UpdateShareUrlPreview(); };
            secCard.Controls.Add(_txtPort);

            _chkRequirePwd = Theme.CreateCheckBox("启用访问密码", _config.RequirePassword);
            _chkRequirePwd.Location = new Point(190, 45);
            _chkRequirePwd.CheckedChanged += delegate { SyncConfigLive(); };
            secCard.Controls.Add(_chkRequirePwd);

            Label lblPwd = Theme.CreateLabel("访问密码:", Theme.TextMuted, Theme.FontNormal);
            lblPwd.Location = new Point(14, 82);
            secCard.Controls.Add(lblPwd);

            _txtPassword = Theme.CreateTextBox(_config.Password, 160);
            _txtPassword.Font = Theme.FontMono;
            _txtPassword.Location = new Point(88, 79);
            _txtPassword.TextChanged += delegate { SyncConfigLive(); };
            secCard.Controls.Add(_txtPassword);

            Button btnGenPin = Theme.CreateButton("随机生成", Theme.PanelAlt, 88, 26);
            btnGenPin.Location = new Point(258, 78);
            btnGenPin.Click += delegate { _txtPassword.Text = HostConfig.GeneratePin(); };
            secCard.Controls.Add(btnGenPin);

            _chkAllowControl = Theme.CreateCheckBox("允许远程键鼠控制本机（关闭则为纯投屏观看）", _config.AllowRemoteControl);
            _chkAllowControl.Location = new Point(14, 124);
            _chkAllowControl.CheckedChanged += delegate { SyncConfigLive(); };
            secCard.Controls.Add(_chkAllowControl);

            _chkShowCursor = Theme.CreateCheckBox("画面中绘制本机鼠标指针", _config.ShowCursor);
            _chkShowCursor.Location = new Point(14, 158);
            _chkShowCursor.CheckedChanged += delegate { SyncConfigLive(); };
            secCard.Controls.Add(_chkShowCursor);

            // Right Card: Audio, Clipboard, File Transfer & Video Defaults
            Panel featCard = CreateCard(486, 138, 456, 200);
            featCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _hostPanel.Controls.Add(featCard);

            Label featTitle = Theme.CreateLabel("画质默认参数与扩展能力", Color.FromArgb(147, 197, 253), Theme.FontBold);
            featTitle.Location = new Point(14, 12);
            featCard.Controls.Add(featTitle);

            Label lblMon = Theme.CreateLabel("默认屏幕:", Theme.TextMuted, Theme.FontNormal);
            lblMon.Location = new Point(14, 46);
            featCard.Controls.Add(lblMon);

            _cbDefaultMonitor = Theme.CreateComboBox(200);
            _cbDefaultMonitor.Location = new Point(88, 42);
            PopulateLocalMonitors();
            _cbDefaultMonitor.SelectedIndexChanged += delegate { SyncConfigLive(); };
            featCard.Controls.Add(_cbDefaultMonitor);

            _cbDefaultQuality = Theme.CreateComboBox(74);
            _cbDefaultQuality.Items.AddRange(new object[] { "画质85", "画质72", "画质55" });
            _cbDefaultQuality.SelectedIndex = 0;
            _cbDefaultQuality.Location = new Point(296, 42);
            _cbDefaultQuality.SelectedIndexChanged += delegate { SyncConfigLive(); };
            featCard.Controls.Add(_cbDefaultQuality);

            _cbDefaultFps = Theme.CreateComboBox(68);
            _cbDefaultFps.Items.AddRange(new object[] { "60fps", "30fps", "25fps", "15fps" });
            _cbDefaultFps.SelectedIndex = 1;
            _cbDefaultFps.Location = new Point(376, 42);
            _cbDefaultFps.SelectedIndexChanged += delegate { SyncConfigLive(); };
            featCard.Controls.Add(_cbDefaultFps);

            _chkAudio = Theme.CreateCheckBox("共享系统声音 (WASAPI 回环)", _config.EnableAudio);
            _chkAudio.Location = new Point(14, 82);
            _chkAudio.CheckedChanged += delegate { SyncConfigLive(); };
            featCard.Controls.Add(_chkAudio);

            _chkClipboard = Theme.CreateCheckBox("剪贴板文本双向同步", _config.EnableClipboardSync);
            _chkClipboard.Location = new Point(238, 82);
            _chkClipboard.CheckedChanged += delegate { SyncConfigLive(); };
            featCard.Controls.Add(_chkClipboard);

            _chkFileTransfer = Theme.CreateCheckBox("允许局域网文件上传/下载", _config.EnableFileTransfer);
            _chkFileTransfer.Location = new Point(14, 112);
            _chkFileTransfer.CheckedChanged += delegate { SyncConfigLive(); };
            featCard.Controls.Add(_chkFileTransfer);

            Label lblFolder = Theme.CreateLabel("文件共享目录:", Theme.TextMuted, Theme.FontNormal);
            lblFolder.Location = new Point(14, 146);
            featCard.Controls.Add(lblFolder);

            _txtSharedFolder = Theme.CreateTextBox(_config.SharedFolder, 270);
            _txtSharedFolder.Location = new Point(14, 170);
            featCard.Controls.Add(_txtSharedFolder);

            Button btnBrowseDir = Theme.CreateButton("更改", Theme.PanelAlt, 66, 26);
            btnBrowseDir.Location = new Point(292, 169);
            btnBrowseDir.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.SelectedPath = _config.SharedFolder;
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtSharedFolder.Text = fbd.SelectedPath;
                        SyncConfigLive();
                    }
                }
            };
            featCard.Controls.Add(btnBrowseDir);

            Button btnOpenDir = Theme.CreateButton("打开目录", Theme.Accent, 78, 26);
            btnOpenDir.Location = new Point(364, 169);
            btnOpenDir.Click += delegate
            {
                _server.Files.EnsureDirectory();
                try { Process.Start("explorer.exe", _server.Files.SharedFolder); } catch { }
            };
            featCard.Controls.Add(btnOpenDir);

            // Connected Clients Card
            Panel clientsCard = CreateCard(16, 350, 926, 132);
            clientsCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _hostPanel.Controls.Add(clientsCard);

            Label clTitle = Theme.CreateLabel("当前已连接的控制端设备", Color.FromArgb(147, 197, 253), Theme.FontBold);
            clTitle.Location = new Point(14, 10);
            clientsCard.Controls.Add(clTitle);

            Button btnTogglePerm = Theme.CreateButton("切换控制/仅观看", Theme.Amber, 126, 26);
            btnTogglePerm.Location = new Point(676, 6);
            btnTogglePerm.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnTogglePerm.Click += OnToggleSelectedClientPerm;
            clientsCard.Controls.Add(btnTogglePerm);

            Button btnKick = Theme.CreateButton("断开选中", Theme.Red, 96, 26);
            btnKick.Location = new Point(812, 6);
            btnKick.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnKick.Click += OnKickSelectedClient;
            clientsCard.Controls.Add(btnKick);

            _lvClients = new ListView();
            _lvClients.Location = new Point(14, 38);
            _lvClients.Size = new Size(896, 88);
            _lvClients.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            _lvClients.View = View.Details;
            _lvClients.FullRowSelect = true;
            _lvClients.BackColor = Theme.InputBg;
            _lvClients.ForeColor = Theme.TextPrimary;
            _lvClients.BorderStyle = BorderStyle.FixedSingle;
            _lvClients.Columns.Add("设备名称", 220);
            _lvClients.Columns.Add("IP 地址", 140);
            _lvClients.Columns.Add("客户端类型", 120);
            _lvClients.Columns.Add("当前权限", 120);
            _lvClients.Columns.Add("接入时间", 160);
            clientsCard.Controls.Add(_lvClients);

            // Log Box
            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.Location = new Point(16, 488);
            _txtLog.Size = new Size(926, 104);
            _txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _txtLog.BackColor = Theme.InputBg;
            _txtLog.ForeColor = Color.FromArgb(148, 163, 184);
            _txtLog.Font = Theme.FontMono;
            _txtLog.BorderStyle = BorderStyle.FixedSingle;
            _hostPanel.Controls.Add(_txtLog);

            // ---------------- Build Client Panel Content ----------------
            Panel manualCard = CreateCard(16, 14, 926, 86);
            manualCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _clientPanel.Controls.Add(manualCard);

            Label manTitle = Theme.CreateLabel("手动连接远程主机", Color.FromArgb(147, 197, 253), Theme.FontBold);
            manTitle.Location = new Point(14, 10);
            manualCard.Controls.Add(manTitle);

            Label lblIp = Theme.CreateLabel("主机 IP:", Theme.TextMuted, Theme.FontNormal);
            lblIp.Location = new Point(14, 45);
            manualCard.Controls.Add(lblIp);

            _txtTargetIp = Theme.CreateTextBox("127.0.0.1", 155);
            _txtTargetIp.Font = Theme.FontMono;
            _txtTargetIp.Location = new Point(74, 42);
            manualCard.Controls.Add(_txtTargetIp);

            Label lblTp = Theme.CreateLabel("端口:", Theme.TextMuted, Theme.FontNormal);
            lblTp.Location = new Point(242, 45);
            manualCard.Controls.Add(lblTp);

            _txtTargetPort = Theme.CreateTextBox("19527", 70);
            _txtTargetPort.Font = Theme.FontMono;
            _txtTargetPort.Location = new Point(286, 42);
            manualCard.Controls.Add(_txtTargetPort);

            Label lblTPwd = Theme.CreateLabel("访问密码:", Theme.TextMuted, Theme.FontNormal);
            lblTPwd.Location = new Point(370, 45);
            manualCard.Controls.Add(lblTPwd);

            _txtTargetPwd = Theme.CreateTextBox("", 140);
            _txtTargetPwd.Font = Theme.FontMono;
            _txtTargetPwd.Location = new Point(442, 42);
            manualCard.Controls.Add(_txtTargetPwd);

            Button btnConnectDesktop = Theme.CreateButton("桌面端连接控制", Theme.Green, 140, 32);
            btnConnectDesktop.Location = new Point(598, 38);
            btnConnectDesktop.Click += delegate { ConnectDesktopViewer(); };
            manualCard.Controls.Add(btnConnectDesktop);

            Button btnConnectBrowser = Theme.CreateButton("浏览器打开观看", Theme.Accent, 140, 32);
            btnConnectBrowser.Location = new Point(750, 38);
            btnConnectBrowser.Click += delegate { OpenTargetInBrowser(); };
            manualCard.Controls.Add(btnConnectBrowser);

            // Discovered Devices Card
            Panel discCard = CreateCard(16, 114, 926, 478);
            discCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _clientPanel.Controls.Add(discCard);

            Label discTitle = Theme.CreateLabel("局域网自动发现的在线主机（双击直接连接）", Color.FromArgb(147, 197, 253), Theme.FontBold);
            discTitle.Location = new Point(14, 14);
            discCard.Controls.Add(discTitle);

            _lblDiscoveryStatus = Theme.CreateLabel("UDP 19528 自动监听中...", Theme.TextMuted, Theme.FontNormal);
            _lblDiscoveryStatus.Location = new Point(350, 15);
            discCard.Controls.Add(_lblDiscoveryStatus);

            Button btnScan = Theme.CreateButton("立即扫描局域网", Theme.Accent, 130, 30);
            btnScan.Location = new Point(780, 10);
            btnScan.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnScan.Click += delegate
            {
                _lblDiscoveryStatus.Text = "正在广播探测局域网设备...";
                _discovery.SendDiscoveryProbe();
            };
            discCard.Controls.Add(btnScan);

            _lvDevices = new ListView();
            _lvDevices.Location = new Point(14, 50);
            _lvDevices.Size = new Size(896, 412);
            _lvDevices.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _lvDevices.View = View.Details;
            _lvDevices.FullRowSelect = true;
            _lvDevices.MultiSelect = false;
            _lvDevices.BackColor = Theme.InputBg;
            _lvDevices.ForeColor = Theme.TextPrimary;
            _lvDevices.BorderStyle = BorderStyle.FixedSingle;
            _lvDevices.Columns.Add("主机名称", 200);
            _lvDevices.Columns.Add("局域网 IP", 145);
            _lvDevices.Columns.Add("端口", 70);
            _lvDevices.Columns.Add("屏幕与显示器", 160);
            _lvDevices.Columns.Add("安全认证", 160);
            _lvDevices.Columns.Add("系统声音", 100);
            _lvDevices.SelectedIndexChanged += OnDeviceSelected;
            _lvDevices.DoubleClick += delegate { ConnectDesktopViewer(); };
            discCard.Controls.Add(_lvDevices);

            // Start LAN Discovery Service
            _discovery.DevicesUpdated += OnDevicesUpdated;
            _discovery.StartListener();
            _discovery.SendDiscoveryProbe();

            UpdateShareUrlPreview();
            AppendLog("LanCast 已就绪。本机局域网 IP: " + string.Join(", ", LanDiscoveryService.GetLocalLanIPv4Addresses().ToArray()));

            FormClosing += OnMainFormClosing;
        }

        private Panel CreateCard(int x, int y, int w, int h)
        {
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(w, h);
            p.BackColor = Theme.PanelBg;
            return p;
        }

        private void SwitchTab(bool showHost)
        {
            _hostPanel.Visible = showHost;
            _clientPanel.Visible = !showHost;
            _tabHostBtn.BackColor = showHost ? Theme.Accent : Theme.PanelAlt;
            _tabClientBtn.BackColor = showHost ? Theme.PanelAlt : Theme.Accent;
            if (!showHost)
            {
                _discovery.SendDiscoveryProbe();
            }
        }

        private void PopulateLocalMonitors()
        {
            _cbDefaultMonitor.Items.Clear();
            List<MonitorInfo> mons = ScreenCaptureService.GetMonitors();
            for (int i = 0; i < mons.Count; i++)
            {
                _cbDefaultMonitor.Items.Add(mons[i].name);
            }
            if (_cbDefaultMonitor.Items.Count > 0) _cbDefaultMonitor.SelectedIndex = 0;
        }

        private void PopulateLanIps()
        {
            _cbLanIp.Items.Clear();
            List<string> ips = LanDiscoveryService.GetLocalLanIPv4Addresses();
            for (int i = 0; i < ips.Count; i++)
            {
                _cbLanIp.Items.Add(ips[i]);
            }
            if (_cbLanIp.Items.Count > 0) _cbLanIp.SelectedIndex = 0;
        }

        private string GetSelectedLanIp()
        {
            if (_cbLanIp != null && _cbLanIp.SelectedItem != null)
            {
                return _cbLanIp.SelectedItem.ToString();
            }
            List<string> ips = LanDiscoveryService.GetLocalLanIPv4Addresses();
            return ips[0];
        }

        private string BuildShareUrl(bool includePin)
        {
            string ip = GetSelectedLanIp();
            int port = _config.Port;
            int parsed;
            if (_txtPort != null && int.TryParse(_txtPort.Text.Trim(), out parsed) && parsed > 0 && parsed <= 65535)
            {
                port = parsed;
            }
            string baseUrl = string.Format("http://{0}:{1}/", ip, port);
            if (includePin && _chkRequirePwd != null && _chkRequirePwd.Checked && _txtPassword != null && !string.IsNullOrEmpty(_txtPassword.Text))
            {
                return baseUrl + "?pin=" + Uri.EscapeDataString(_txtPassword.Text);
            }
            return baseUrl;
        }

        private void UpdateShareUrlPreview()
        {
            if (_txtShareUrl != null)
            {
                _txtShareUrl.Text = BuildShareUrl(false);
            }
            if (_picQrCode != null)
            {
                try
                {
                    bool withPin = (_chkQrWithPin != null && _chkQrWithPin.Checked);
                    string qrUrl = BuildShareUrl(withPin);
                    Image old = _picQrCode.Image;
                    _picQrCode.Image = QrCodeGenerator.RenderBitmap(qrUrl, 192);
                    if (old != null) old.Dispose();
                }
                catch { }
            }
        }

        private void ShowLargeQrDialog()
        {
            bool withPin = (_chkQrWithPin != null && _chkQrWithPin.Checked);
            string qrUrl = BuildShareUrl(withPin);
            using (Form dlg = new Form())
            {
                dlg.Text = "手机扫码连接 LanCast";
                dlg.Size = new Size(380, 460);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = Theme.BgDark;
                dlg.ForeColor = Theme.TextPrimary;
                dlg.Font = Theme.FontNormal;
                dlg.Icon = Icon;

                PictureBox pb = new PictureBox();
                pb.Size = new Size(300, 300);
                pb.Location = new Point(32, 20);
                pb.SizeMode = PictureBoxSizeMode.Zoom;
                pb.BackColor = Color.White;
                pb.Image = QrCodeGenerator.RenderBitmap(qrUrl, 300);
                dlg.Controls.Add(pb);

                Label lbl = Theme.CreateLabel(
                    string.Format("请确保手机与电脑在同一局域网(Wi-Fi)\r\n访问地址: {0}\r\n{1}",
                        BuildShareUrl(false),
                        withPin ? "已包含访问密码，扫码后自动连接" : "扫码后请输入访问密码连接"),
                    Theme.TextMuted, Theme.FontNormal);
                lbl.Location = new Point(26, 336);
                dlg.Controls.Add(lbl);

                dlg.FormClosed += delegate { if (pb.Image != null) pb.Image.Dispose(); };
                dlg.ShowDialog(this);
            }
        }

        private void SyncConfigLive()
        {
            int port;
            if (int.TryParse(_txtPort.Text.Trim(), out port) && port > 0 && port <= 65535)
            {
                _config.Port = port;
            }
            _config.Password = _txtPassword.Text;
            _config.RequirePassword = _chkRequirePwd.Checked;
            _config.AllowRemoteControl = _chkAllowControl.Checked;
            _config.EnableAudio = _chkAudio.Checked;
            _config.EnableClipboardSync = _chkClipboard.Checked;
            _config.EnableFileTransfer = _chkFileTransfer.Checked;
            _config.ShowCursor = _chkShowCursor.Checked;
            _config.DefaultMonitorIndex = Math.Max(0, _cbDefaultMonitor.SelectedIndex);
            _config.DefaultQuality = _cbDefaultQuality.SelectedIndex == 0 ? 85 : (_cbDefaultQuality.SelectedIndex == 2 ? 55 : 72);
            int[] fpsMap = new int[] { 60, 30, 25, 15 };
            _config.DefaultFps = (_cbDefaultFps.SelectedIndex >= 0 && _cbDefaultFps.SelectedIndex < fpsMap.Length) ? fpsMap[_cbDefaultFps.SelectedIndex] : 25;
            _config.SharedFolder = _txtSharedFolder.Text.Trim();
            _server.ApplyConfigChanges();
            UpdateShareUrlPreview();
        }

        private void ToggleHostServer()
        {
            if (!_server.IsRunning)
            {
                SyncConfigLive();
                try
                {
                    _server.Start();
                    _txtPort.Enabled = false;
                    _btnToggleHost.Text = "停止投屏服务";
                    _btnToggleHost.BackColor = Theme.Red;
                    _lblHostStatus.Text = "状态: 运行中 (局域网可发现与访问)";
                    _lblHostStatus.ForeColor = Theme.Green;
                    _discovery.SetHostBroadcasting(true, BuildHostBeaconInfo);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "启动服务失败（端口可能被占用）:\r\n" + ex.Message, "启动失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                _discovery.SetHostBroadcasting(false, null);
                _server.Stop();
                _txtPort.Enabled = true;
                _btnToggleHost.Text = "启动投屏与远程服务";
                _btnToggleHost.BackColor = Theme.Green;
                _lblHostStatus.Text = "状态: 已停止";
                _lblHostStatus.ForeColor = Theme.TextMuted;
            }
        }

        private DiscoveredDevice BuildHostBeaconInfo()
        {
            List<MonitorInfo> mons = ScreenCaptureService.GetMonitors();
            int w = mons.Count > 0 ? mons[0].width : 1920;
            int h = mons.Count > 0 ? mons[0].height : 1080;
            return new DiscoveredDevice
            {
                machineName = Environment.MachineName,
                port = _config.Port,
                screenWidth = w,
                screenHeight = h,
                monitorCount = mons.Count,
                requirePassword = _config.RequirePassword,
                audioEnabled = _config.EnableAudio
            };
        }

        private void OnClientsChanged(List<ClientSessionInfo> clients)
        {
            SafeUi(delegate
            {
                _lvClients.BeginUpdate();
                _lvClients.Items.Clear();
                for (int i = 0; i < clients.Count; i++)
                {
                    ClientSessionInfo c = clients[i];
                    ListViewItem item = new ListViewItem(c.ClientName);
                    item.SubItems.Add(c.RemoteIp);
                    string typeLabel = c.ClientType == "desktop" ? "Windows 桌面端" : (c.ClientType == "mobile" ? "手机触控端" : "Web 浏览器");
                    item.SubItems.Add(typeLabel);
                    item.SubItems.Add(c.CanControl ? "完全控制" : "仅观看");
                    item.SubItems.Add(c.ConnectedAt.ToString("HH:mm:ss"));
                    item.Tag = c;
                    _lvClients.Items.Add(item);
                }
                _lvClients.EndUpdate();
            });
        }

        private void OnToggleSelectedClientPerm(object sender, EventArgs e)
        {
            if (_lvClients.SelectedItems.Count == 0) return;
            ClientSessionInfo c = _lvClients.SelectedItems[0].Tag as ClientSessionInfo;
            if (c != null)
            {
                _server.SetClientControlPermission(c.SessionId, !c.CanControl);
            }
        }

        private void OnKickSelectedClient(object sender, EventArgs e)
        {
            if (_lvClients.SelectedItems.Count == 0) return;
            ClientSessionInfo c = _lvClients.SelectedItems[0].Tag as ClientSessionInfo;
            if (c != null)
            {
                _server.KickClient(c.SessionId);
            }
        }

        private void OnDevicesUpdated(List<DiscoveredDevice> devices)
        {
            SafeUi(delegate
            {
                _lvDevices.BeginUpdate();
                _lvDevices.Items.Clear();
                for (int i = 0; i < devices.Count; i++)
                {
                    DiscoveredDevice d = devices[i];
                    ListViewItem item = new ListViewItem(d.machineName);
                    item.SubItems.Add(d.ip);
                    item.SubItems.Add(d.port.ToString());
                    item.SubItems.Add(string.Format("{0}x{1} ({2}屏)", d.screenWidth, d.screenHeight, d.monitorCount));
                    item.SubItems.Add(d.requirePassword ? "需要密码" : "免密直连");
                    item.SubItems.Add(d.audioEnabled ? "支持" : "关闭");
                    item.Tag = d;
                    _lvDevices.Items.Add(item);
                }
                _lvDevices.EndUpdate();
                _lblDiscoveryStatus.Text = string.Format("已发现 {0} 台局域网在线主机", devices.Count);
            });
        }

        private void OnDeviceSelected(object sender, EventArgs e)
        {
            if (_lvDevices.SelectedItems.Count == 0) return;
            DiscoveredDevice d = _lvDevices.SelectedItems[0].Tag as DiscoveredDevice;
            if (d != null)
            {
                _txtTargetIp.Text = d.ip;
                _txtTargetPort.Text = d.port.ToString();
            }
        }

        private void ConnectDesktopViewer()
        {
            string ip = _txtTargetIp.Text.Trim();
            int port;
            if (string.IsNullOrWhiteSpace(ip) || !int.TryParse(_txtTargetPort.Text.Trim(), out port) || port <= 0 || port > 65535)
            {
                MessageBox.Show(this, "请输入有效的主机 IP 地址与端口号。", "参数错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RemoteViewerForm viewer = new RemoteViewerForm(ip, port, _txtTargetPwd.Text);
            viewer.Show();
        }

        private void OpenTargetInBrowser()
        {
            string ip = _txtTargetIp.Text.Trim();
            int port;
            if (string.IsNullOrWhiteSpace(ip) || !int.TryParse(_txtTargetPort.Text.Trim(), out port))
            {
                return;
            }
            try { Process.Start(string.Format("http://{0}:{1}/", ip, port)); } catch { }
        }

        private void OnServerLog(string msg)
        {
            SafeUi(delegate { AppendLog(msg); });
        }

        private void AppendLog(string msg)
        {
            string line = string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg);
            _txtLog.AppendText(line);
        }

        private void RestoreWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_forceExit && _server.IsRunning && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                _trayIcon.ShowBalloonTip(2000, "LanCast 正在后台运行", "投屏服务仍在运行中，双击托盘图标可重新打开。", ToolTipIcon.Info);
                return;
            }

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _discovery.Dispose();
            _server.Dispose();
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
