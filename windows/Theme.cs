using System;
using System.Drawing;
using System.Windows.Forms;

namespace MedScribe {
    internal static class Theme {
        internal static readonly Color Ink = Color.FromArgb(27, 45, 54), Muted = Color.FromArgb(102, 119, 128), Teal = Color.FromArgb(15, 115, 112), Pale = Color.FromArgb(233, 245, 242), Background = Color.FromArgb(246, 248, 249), Line = Color.FromArgb(220, 229, 231), Red = Color.FromArgb(180, 57, 66);
        internal static Label Label(string text, float size, Color color) {
            return new Label { Text = text, UseMnemonic = false, AutoSize = true, Font = new Font("Segoe UI", size), ForeColor = color, Margin = new Padding(0, 0, 0, 8) };
        }
        internal static Button Button(string text, bool primary) {
            var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(100, 38), Height = 38, FlatStyle = FlatStyle.Flat, BackColor = primary ? Teal : Color.White, ForeColor = primary ? Color.White : Ink, Font = new Font("Segoe UI", 9.5f), Padding = new Padding(12, 4, 12, 4), Cursor = Cursors.Hand, Margin = new Padding(0, 0, 8, 0), UseVisualStyleBackColor = false };
            button.FlatAppearance.BorderColor = primary ? Teal : Line;
            button.UseMnemonic = false;
            return button;
        }
        internal static ComboBox Combo(string[] items, string selection) {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 10), Width = 220, Margin = new Padding(0, 0, 16, 0) };
            combo.Items.AddRange(items);
            combo.SelectedIndex = Math.Max(0, Array.IndexOf(items, selection));
            return combo;
        }
        internal static RichTextBox Editor(string name) {
            return new RichTextBox { AccessibleName = name, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Ink, Font = new Font("Leelawadee UI", 12), DetectUrls = false, HideSelection = false, AcceptsTab = true, Margin = new Padding(0) };
        }
        internal static Icon MakeIcon() { return MakeIcon(Teal); }
        internal static Icon MakeIcon(Color color) {
            using (var bitmap = new Bitmap(32, 32)) using (var graphics = Graphics.FromImage(bitmap)) {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                using (var brush = new SolidBrush(color)) graphics.FillEllipse(brush, 1, 1, 30, 30);
                using (var pen = new Pen(Color.White, 4)) { graphics.DrawLine(pen, 16, 8, 16, 24); graphics.DrawLine(pen, 8, 16, 24, 16); }
                IntPtr handle = bitmap.GetHicon();
                try { using (Icon icon = Icon.FromHandle(handle)) return (Icon)icon.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    }
    internal sealed class LevelMeter : Control {
        internal float Level { get; set; }
        internal bool Recording { get; set; }
        internal LevelMeter() { DoubleBuffered = true; Size = new Size(180, 34); AccessibleName = "Microphone level"; }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            int count = 34;
            for (int i = 0; i < count; i++) {
                float envelope = (float)(0.3 + 0.7 * Math.Abs(Math.Sin(i * 1.7)));
                int height = Recording ? Math.Max(4, (int)(Level * envelope * (Height - 4))) : 4;
                using (var brush = new SolidBrush(Recording ? Theme.Teal : Theme.Line))
                    e.Graphics.FillRectangle(brush, i * Width / count, (Height - height) / 2, Math.Max(2, Width / count - 2), height);
            }
        }
    }
}
