using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;

namespace Tezgah
{
    /// <summary>
    /// Draws the ribbon icon strips at runtime (colored tile + short text per command), so macros added by the
    /// user get an icon too. Files go to %LOCALAPPDATA%\Tezgah\icons\&lt;hash&gt;\.
    /// </summary>
    internal static class Icons
    {
        public static readonly int[] Sizes = { 20, 32, 40, 64, 96, 128 };

        private static readonly Color[] Palette =
        {
            Color.FromArgb(46, 125, 50), Color.FromArgb(21, 101, 192), Color.FromArgb(106, 27, 154), Color.FromArgb(230, 81, 0),
            Color.FromArgb(0, 131, 143), Color.FromArgb(173, 20, 87), Color.FromArgb(78, 52, 46), Color.FromArgb(57, 73, 171),
        };

        private static readonly Color ToolColor = Color.FromArgb(55, 71, 79);
        public static readonly Color Brand = Color.FromArgb(198, 40, 40);

        public static Color GroupColor(string group, IList<string> groups) =>
            group == Commands.ToolGroup ? ToolColor : Palette[Math.Max(0, groups.IndexOf(group)) % Palette.Length];

        /// <summary>Returns (command strips, main icon strips), one path per size.</summary>
        public static (string[] cmds, string[] main) Build(IList<CmdDef> cmds, IList<string> groups)
        {
            string sig = string.Join("|", cmds.Select(c => c.IconText + "/" + c.Group)) + "|v2";
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tezgah", "icons",
                ((uint)sig.GetHashCode()).ToString("x8"));
            Directory.CreateDirectory(dir);
            var cmdPaths = new string[Sizes.Length];
            var mainPaths = new string[Sizes.Length];
            for (int k = 0; k < Sizes.Length; k++)
            {
                int s = Sizes[k];
                cmdPaths[k] = Path.Combine(dir, $"cmds_{s}.png");
                mainPaths[k] = Path.Combine(dir, $"main_{s}.png");
                if (!File.Exists(cmdPaths[k]))
                    using (var strip = new Bitmap(s * Math.Max(1, cmds.Count), s, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(strip))
                            for (int i = 0; i < cmds.Count; i++)
                                DrawTile(g, i * s, s, cmds[i].IconText, GroupColor(cmds[i].Group, groups));
                        strip.Save(cmdPaths[k], ImageFormat.Png);
                    }
                if (!File.Exists(mainPaths[k]))
                    using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp)) DrawTile(g, 0, s, "T", Brand);
                        bmp.Save(mainPaths[k], ImageFormat.Png);
                    }
            }
            return (cmdPaths, mainPaths);
        }

        private static void DrawTile(Graphics g, int x, int s, string text, Color color)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float pad = Math.Max(1, s / 16f), r = Math.Max(2, s / 6f);
            var rect = new RectangleF(x + pad, pad, s - 2 * pad - 1, s - 2 * pad - 1);
            using (var path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, 2 * r, 2 * r, 180, 90);
                path.AddArc(rect.Right - 2 * r, rect.Y, 2 * r, 2 * r, 270, 90);
                path.AddArc(rect.Right - 2 * r, rect.Bottom - 2 * r, 2 * r, 2 * r, 0, 90);
                path.AddArc(rect.X, rect.Bottom - 2 * r, 2 * r, 2 * r, 90, 90);
                path.CloseFigure();
                using (var b = new SolidBrush(color)) g.FillPath(b, path);
            }
            bool symbol = text.Length > 0 && !char.IsLetterOrDigit(text[0]) && text[0] > 127;
            float size = s * (text.Length <= 2 ? 0.46f : 0.32f);
            using (var f = new Font(symbol ? "Segoe UI Symbol" : "Segoe UI", Math.Max(6f, size), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, f, Brushes.White, new RectangleF(x, 0, s, s), sf);
        }
    }
}
