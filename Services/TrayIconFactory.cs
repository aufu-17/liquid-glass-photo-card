using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DesktopImageDisplay.Services;

internal static class TrayIconFactory
{
    public static Icon Create()
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.Clear(Color.Transparent);

        var bounds = new RectangleF(2, 2, 28, 28);
        using var path = RoundedRect(bounds, 8);

        using (var background = new LinearGradientBrush(bounds, Color.FromArgb(255, 31, 55, 84), Color.FromArgb(255, 9, 14, 25), 55f))
        {
            graphics.FillPath(background, path);
        }

        using (var glass = new LinearGradientBrush(bounds, Color.FromArgb(70, 255, 255, 255), Color.FromArgb(10, 255, 255, 255), 40f))
        {
            graphics.FillPath(glass, path);
        }

        using (var sun = new SolidBrush(Color.FromArgb(255, 255, 221, 151)))
        {
            graphics.FillEllipse(sun, 20, 8, 6, 6);
        }

        using (var mountain = new SolidBrush(Color.FromArgb(235, 242, 249, 255)))
        {
            graphics.FillPolygon(mountain, new[]
            {
                new PointF(5, 24),
                new PointF(12, 15),
                new PointF(17, 21),
                new PointF(21, 17),
                new PointF(27, 24)
            });
        }

        using (var border = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
        {
            graphics.DrawPath(border, path);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
