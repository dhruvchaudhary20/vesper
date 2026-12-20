using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Vesper.Models;

namespace Vesper.Services
{
    /// <summary>
    /// Renders a lightweight live clock preview inside Windows' Screen Saver Settings box (/p HWND).
    /// </summary>
    public sealed class PreviewHost : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        private readonly Timer _timer;
        private readonly ThemePalette _theme;
        private readonly AppSettings _settings;

        public PreviewHost(IntPtr parentHwnd)
        {
            _settings = SettingsStore.Load();
            _theme = _settings.GetEffectiveTheme();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;

            RECT rect;
            if (GetClientRect(parentHwnd, out rect))
            {
                Location = new Point(0, 0);
                Size = new Size(Math.Max(100, rect.Right - rect.Left), Math.Max(80, rect.Bottom - rect.Top));
            }
            else
            {
                Size = new Size(152, 112);
            }

            SetParent(Handle, parentHwnd);
            SetWindowLong(Handle, -16, GetWindowLong(Handle, -16) | 0x40000000); // WS_CHILD

            _timer = new Timer();
            _timer.Interval = 1000;
            _timer.Tick += delegate { Invalidate(); };
            _timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Color bg = Color.FromArgb(_theme.Background.R, _theme.Background.G, _theme.Background.B);
            Color fg = Color.FromArgb(_theme.TextPrimary.R, _theme.TextPrimary.G, _theme.TextPrimary.B);
            Color ac = Color.FromArgb(_theme.Accent.R, _theme.Accent.G, _theme.Accent.B);
            Color card = Color.FromArgb(_theme.FlipCard.R, _theme.FlipCard.G, _theme.FlipCard.B);

            g.Clear(bg);

            int pad = 8;
            int cardW = (Width - pad * 3) / 2;
            int cardH = Height - 34;
            Rectangle left = new Rectangle(pad, 10, cardW, cardH);
            Rectangle right = new Rectangle(pad * 2 + cardW, 10, cardW, cardH);

            using (SolidBrush cb = new SolidBrush(card))
            {
                g.FillRectangle(cb, left);
                g.FillRectangle(cb, right);
            }
            using (Pen bp = new Pen(Color.FromArgb(40, fg.R, fg.G, fg.B)))
            {
                g.DrawRectangle(bp, left);
                g.DrawRectangle(bp, right);
                g.DrawLine(bp, left.Left, left.Top + left.Height / 2, left.Right, left.Top + left.Height / 2);
                g.DrawLine(bp, right.Left, right.Top + right.Height / 2, right.Right, right.Top + right.Height / 2);
            }

            DateTime now = DateTime.Now;
            string hh = _settings.Use24Hour ? now.ToString("HH") : now.ToString("hh");
            string mm = now.ToString("mm");

            using (Font f = new Font("Segoe UI", Math.Max(14f, cardH * 0.42f), FontStyle.Bold))
            using (SolidBrush fb = new SolidBrush(fg))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(hh, f, fb, left, sf);
                g.DrawString(mm, f, fb, right, sf);
            }

            using (Font sfLabel = new Font("Segoe UI", 6.5f, FontStyle.Regular))
            using (SolidBrush ab = new SolidBrush(ac))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                g.DrawString("VESPER  ·  " + now.ToString("ddd d MMM"), sfLabel, ab, new RectangleF(0, Height - 19, Width, 14), sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
