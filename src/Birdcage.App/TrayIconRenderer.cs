using System.Drawing;
using System.Drawing.Drawing2D;

namespace Birdcage.App;

internal static class TrayIconRenderer
{
    public static Icon CreateIcon(bool isBlocked, bool isPassActive)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            if (!isBlocked)
            {
                DrawBirdSilhouette(g, new RectangleF(5, 6, 22, 20), Color.FromArgb(244, 244, 246));

                // Status dot: orange if temporary pass active, muted subtle if open
                if (isPassActive)
                {
                    using var dotBrush = new SolidBrush(Color.FromArgb(249, 115, 22));
                    using var ringPen = new Pen(Color.FromArgb(20, 20, 24), 2f);
                    g.FillEllipse(dotBrush, 20, 20, 10, 10);
                    g.DrawEllipse(ringPen, 20, 20, 10, 10);
                }
            }
            else
            {
                // Subtle bird silhouette inside the cage
                DrawBirdSilhouette(g, new RectangleF(8.5f, 11f, 15f, 13.5f), Color.FromArgb(185, 244, 244, 246));

                using var cagePen = new Pen(Color.FromArgb(244, 244, 246), 2.2f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round,
                };

                // Domed cage outline
                using var path = new GraphicsPath();
                path.AddLine(4.5f, 27.5f, 4.5f, 15.5f);
                path.AddArc(4.5f, 4.5f, 23f, 22f, 180f, 180f);
                path.AddLine(27.5f, 15.5f, 27.5f, 27.5f);
                path.CloseFigure();
                g.DrawPath(cagePen, path);

                // Top hanging ring
                using var ringPen = new Pen(Color.FromArgb(244, 244, 246), 1.8f);
                g.DrawEllipse(ringPen, 13.5f, 1.2f, 5f, 3.6f);

                // Three vertical cage bars
                using var barPen = new Pen(Color.FromArgb(230, 244, 244, 246), 1.7f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                };
                g.DrawLine(barPen, 10.8f, 6.2f, 10.8f, 27.2f);
                g.DrawLine(barPen, 16.0f, 4.8f, 16.0f, 27.2f);
                g.DrawLine(barPen, 21.2f, 6.2f, 21.2f, 27.2f);

                // Crisp green caged indicator badge
                using var greenBrush = new SolidBrush(Color.FromArgb(34, 197, 94));
                using var borderPen = new Pen(Color.FromArgb(18, 18, 22), 1.8f);
                g.FillEllipse(greenBrush, 20.5f, 20.5f, 9.5f, 9.5f);
                g.DrawEllipse(borderPen, 20.5f, 20.5f, 9.5f, 9.5f);
            }
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static void DrawBirdSilhouette(Graphics g, RectangleF bounds, Color color)
    {
        using var brush = new SolidBrush(color);
        var x = bounds.X;
        var y = bounds.Y;
        var w = bounds.Width;
        var h = bounds.Height;

        using var path = new GraphicsPath();
        // Tail to back to head to beak to chest to belly
        path.AddCurve(
        [
            new PointF(x + w * 0.05f, y + h * 0.72f),
            new PointF(x + w * 0.25f, y + h * 0.56f),
            new PointF(x + w * 0.42f, y + h * 0.28f),
            new PointF(x + w * 0.65f, y + h * 0.14f),
            new PointF(x + w * 0.84f, y + h * 0.24f),
            new PointF(x + w * 0.98f, y + h * 0.30f),
            new PointF(x + w * 0.84f, y + h * 0.42f),
            new PointF(x + w * 0.76f, y + h * 0.68f),
            new PointF(x + w * 0.48f, y + h * 0.86f),
            new PointF(x + w * 0.14f, y + h * 0.84f),
        ], 0.45f);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
