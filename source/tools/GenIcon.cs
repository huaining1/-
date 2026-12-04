using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

public class GenIcon
{
    public static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "app.ico";
        int size = 64;
        using (var bmp = new Bitmap(size, size))
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            var rect = new Rectangle(4, 4, 56, 56);
            using (var path = RoundedRect(rect, 14))
            using (var bg = new LinearGradientBrush(rect,
                Color.FromArgb(255, 90, 54),
                Color.FromArgb(245, 45, 86),
                45f))
            {
                g.FillPath(bg, path);
            }

            // Card white footer hint
            var footer = new Rectangle(10, 40, 44, 14);
            using (var fPath = RoundedRect(footer, 5))
            using (var fBrush = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            {
                g.FillPath(fBrush, fPath);
            }

            // Play triangle on upper video region
            var playPoints = new PointF[]
            {
                new PointF(26f, 15f),
                new PointF(26f, 33f),
                new PointF(42f, 24f)
            };
            using (var pBrush = new SolidBrush(Color.White))
            {
                g.FillPolygon(pBrush, playPoints);
            }

            WriteIco(bmp, outPath);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void WriteIco(Bitmap bmp, string outPath)
    {
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            byte[] pngBytes = ms.ToArray();

            using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write((short)0);
                bw.Write((short)1);
                bw.Write((short)1);

                bw.Write((byte)bmp.Width);
                bw.Write((byte)bmp.Height);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(pngBytes.Length);
                bw.Write(22);

                bw.Write(pngBytes);
            }
        }
    }
}
