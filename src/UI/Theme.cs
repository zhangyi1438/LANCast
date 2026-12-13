using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LanCast.UI
{
    public static class Theme
    {
        public static readonly Color BgDark = Color.FromArgb(15, 23, 42);
        public static readonly Color PanelBg = Color.FromArgb(24, 34, 56);
        public static readonly Color PanelAlt = Color.FromArgb(30, 41, 59);
        public static readonly Color InputBg = Color.FromArgb(11, 17, 32);
        public static readonly Color Border = Color.FromArgb(51, 65, 85);
        public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);
        public static readonly Color Accent = Color.FromArgb(59, 130, 246);
        public static readonly Color AccentHover = Color.FromArgb(37, 99, 235);
        public static readonly Color Green = Color.FromArgb(16, 185, 129);
        public static readonly Color Amber = Color.FromArgb(217, 119, 6);
        public static readonly Color Red = Color.FromArgb(220, 38, 38);

        public static readonly Font FontNormal = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
        public static readonly Font FontBold = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        public static readonly Font FontTitle = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
        public static readonly Font FontMono = new Font("Consolas", 9.5f, FontStyle.Regular);

        public static Button CreateButton(string text, Color bgColor, int width, int height)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Width = width;
            btn.Height = height;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = bgColor;
            btn.ForeColor = Color.White;
            btn.Font = FontBold;
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        public static TextBox CreateTextBox(string text, int width)
        {
            TextBox tb = new TextBox();
            tb.Text = text;
            tb.Width = width;
            tb.BackColor = InputBg;
            tb.ForeColor = TextPrimary;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = FontNormal;
            return tb;
        }

        public static ComboBox CreateComboBox(int width)
        {
            ComboBox cb = new ComboBox();
            cb.Width = width;
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.FlatStyle = FlatStyle.Flat;
            cb.BackColor = InputBg;
            cb.ForeColor = TextPrimary;
            cb.Font = FontNormal;
            return cb;
        }

        public static Label CreateLabel(string text, Color? color, Font font)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.AutoSize = true;
            lbl.ForeColor = color.HasValue ? color.Value : TextPrimary;
            lbl.Font = font ?? FontNormal;
            return lbl;
        }

        public static CheckBox CreateCheckBox(string text, bool isChecked)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Checked = isChecked;
            cb.AutoSize = true;
            cb.ForeColor = TextPrimary;
            cb.Font = FontNormal;
            return cb;
        }

        public static Icon CreateAppIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (LinearGradientBrush br = new LinearGradientBrush(
                    new Rectangle(0, 0, 32, 32),
                    Color.FromArgb(59, 130, 246),
                    Color.FromArgb(6, 182, 212),
                    45f))
                {
                    g.FillRectangle(br, 2, 4, 28, 20);
                }
                using (Pen p = new Pen(Color.White, 2f))
                {
                    g.DrawRectangle(p, 5, 7, 22, 14);
                    g.DrawLine(p, 12, 27, 20, 27);
                    g.DrawLine(p, 16, 24, 16, 27);
                }
                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }
}
