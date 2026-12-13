using System;
using System.Drawing;
using System.Windows.Forms;
using LanCast.Models;
using LanCast.Network;

namespace LanCast.UI
{
    public class ApprovalDialog : Form
    {
        private readonly System.Windows.Forms.Timer _countdownTimer;
        private int _secondsLeft = 30;
        private readonly Label _timerLabel;

        public ApprovalDecision Decision { get; private set; }

        public ApprovalDialog(ApprovalRequestArgs args)
        {
            Decision = ApprovalDecision.Deny;

            Text = "LanCast - 新设备连接请求";
            Size = new Size(450, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Theme.BgDark;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontNormal;
            Icon = Theme.CreateAppIcon();

            Label title = Theme.CreateLabel("检测到新的局域网远程连接请求", Color.FromArgb(147, 197, 253), Theme.FontTitle);
            title.Location = new Point(20, 18);
            Controls.Add(title);

            Panel infoCard = new Panel();
            infoCard.Location = new Point(20, 56);
            infoCard.Size = new Size(394, 82);
            infoCard.BackColor = Theme.PanelBg;
            Controls.Add(infoCard);

            string typeStr = args.ClientType == "desktop" ? "Windows 桌面客户端" : "Web 浏览器";
            Label info = Theme.CreateLabel(
                string.Format("设备名称:  {0}\r\n来源 IP:    {1}\r\n客户端类型: {2}",
                    args.ClientName, args.RemoteIp, typeStr),
                Theme.TextPrimary,
                Theme.FontNormal);
            info.Location = new Point(14, 12);
            infoCard.Controls.Add(info);

            _timerLabel = Theme.CreateLabel("30 秒后未操作将自动拒绝", Theme.TextMuted, Theme.FontNormal);
            _timerLabel.Location = new Point(20, 146);
            Controls.Add(_timerLabel);

            Button btnAllow = Theme.CreateButton("允许控制", Theme.Green, 122, 36);
            btnAllow.Location = new Point(20, 174);
            btnAllow.Click += delegate
            {
                Decision = ApprovalDecision.FullControl;
                DialogResult = DialogResult.OK;
                Close();
            };

            Button btnView = Theme.CreateButton("仅允许观看", Theme.Amber, 122, 36);
            btnView.Location = new Point(156, 174);
            btnView.Click += delegate
            {
                Decision = ApprovalDecision.ViewOnly;
                DialogResult = DialogResult.OK;
                Close();
            };

            Button btnDeny = Theme.CreateButton("拒绝连接", Theme.Red, 122, 36);
            btnDeny.Location = new Point(292, 174);
            btnDeny.Click += delegate
            {
                Decision = ApprovalDecision.Deny;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.Add(btnAllow);
            Controls.Add(btnView);
            Controls.Add(btnDeny);

            _countdownTimer = new System.Windows.Forms.Timer();
            _countdownTimer.Interval = 1000;
            _countdownTimer.Tick += delegate
            {
                _secondsLeft--;
                if (_secondsLeft <= 0)
                {
                    _countdownTimer.Stop();
                    Decision = ApprovalDecision.Deny;
                    Close();
                }
                else
                {
                    _timerLabel.Text = string.Format("{0} 秒后未操作将自动拒绝", _secondsLeft);
                }
            };
            _countdownTimer.Start();

            FormClosed += delegate { _countdownTimer.Stop(); _countdownTimer.Dispose(); };
        }
    }
}
