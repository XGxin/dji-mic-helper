using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MicBattery
{
    // Pixel-aligned digits leave room for a level bar even in a 16-pixel notification icon.
    internal static class BatteryIcon
    {
        static readonly string[] digits = {
            "111101101101111", "010110010010111", "111001111100111", "111001111001111",
            "101101111001001", "111100111001111", "111100111101111", "111001001001001",
            "111101111101111", "111101111001111"
        };
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        internal static Icon Create(int? percent, Size size)
        {
            int w = Math.Max(16, size.Width), h = Math.Max(16, size.Height);
            using (var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bitmap))
            using (var body = new SolidBrush(Color.FromArgb(35, 44, 48)))
            using (var rail = new SolidBrush(Color.FromArgb(113, 125, 127)))
            {
                g.FillRectangle(body, 0, 1, w, h - 2);
                g.FillRectangle(body, 1, 0, w - 2, h);
                int barHeight = Math.Max(2, h / 6);
                int barY = h - barHeight - 1;
                g.FillRectangle(rail, 1, barY, w - 2, barHeight);
                if (percent.HasValue)
                {
                    int value = percent.Value;
                    Brush level = value >= 50 ? Brushes.SpringGreen : value >= 20 ? Brushes.Gold : Brushes.Salmon;
                    g.FillRectangle(level, 1, barY, Math.Max(1, (w - 2) * value / 100), barHeight);
                    string text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    int cells = text.Length * 4 - 1;
                    float dx = Math.Min((w - 2f) / cells, w / 7f);
                    float dy = (barY - 2f) / 5;
                    float left = (w - cells * dx) / 2;
                    for (int n = 0; n < text.Length; n++)
                        for (int i = 0; i < 15; i++)
                        {
                            if (digits[text[n] - '0'][i] != '1') continue;
                            int x = (int)Math.Round(left + (4 * n + i % 3) * dx);
                            int y = (int)Math.Round(1 + i / 3 * dy);
                            int right = (int)Math.Round(left + (4 * n + i % 3 + 1) * dx);
                            int bottom = (int)Math.Round(1 + (i / 3 + 1) * dy);
                            g.FillRectangle(Brushes.White, x, y, right - x, bottom - y);
                        }
                }
                else g.FillRectangle(Brushes.White, w / 4, h / 3, w / 2, Math.Max(2, h / 8));

                IntPtr handle = bitmap.GetHicon();
                try { using (var borrowed = Icon.FromHandle(handle)) return (Icon)borrowed.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
    }
}
