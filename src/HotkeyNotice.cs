using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CombatTempo
{
    // Short feedback for windowed games. No changes to the renderer or its input focus.
    internal sealed class HotkeyNotice : Form
    {
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out BoundsRect rc);
        [StructLayout(LayoutKind.Sequential)] struct BoundsRect { public int Left, Top, Right, Bottom; }
        readonly Timer hide = new Timer { Interval = 1600 };
        readonly Label caption = new Label {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold)
        };
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020 | 0x00080000; // no activate, tool window, click through, layered
                return p;
            }
        }

        public HotkeyNotice()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(21,27,36);
            ClientSize = new Size(242,39);
            Opacity = 0.94;
            Controls.Add(caption);
            hide.Tick += (s,e) => { hide.Stop(); Hide(); };
        }

        public void Flash(IntPtr game, string message, bool enabled)
        {
            if (!GetWindowRect(game,out var rc)) return;
            caption.Text = message;
            caption.ForeColor = enabled ? Color.FromArgb(126,224,190) : Color.FromArgb(244,196,114);
            Location = new Point((rc.Left + rc.Right - Width)/2,rc.Top + (rc.Bottom-rc.Top)/4);
            Show();
            hide.Stop();
            hide.Start();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) hide.Dispose();
            base.Dispose(disposing);
        }
    }
}
