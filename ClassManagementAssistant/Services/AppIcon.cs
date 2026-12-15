using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 托盘图标：用 WPF 现画一份多尺寸 ICO。
/// 这样不用往工程里塞图片资源，改主题色时图标自动跟着变，也不会出现"图标丢失"的问题。
/// </summary>
public static class AppIcon
{
    /// <summary>Windows 在不同缩放比例下会挑不同尺寸，多画几档保证清晰（大尺寸给资源管理器用）</summary>
    private static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128 };

    private static readonly LinearGradientBrush Fill = CreateFill();

    /// <summary>生成托盘用的图标对象（调用方负责 Dispose）</summary>
    public static System.Drawing.Icon Create()
    {
        // Icon 构造函数会把流里的内容读进内存，之后流丢掉也没关系
        var stream = new MemoryStream(BuildIcoBytes());
        return new System.Drawing.Icon(stream);
    }

    /// <summary>多尺寸 ICO 的原始字节，用于生成随程序发布的 Assets/app.ico</summary>
    public static byte[] BuildIcoBytes()
    {
        var frames = new List<(int Size, byte[] Pixels)>(Sizes.Length);
        foreach (var size in Sizes) frames.Add((size, RenderPixels(size)));
        return BuildIco(frames);
    }

    /// <summary>把多尺寸图标写成 .ico 文件（生成工程资源用）</summary>
    public static void WriteIcoFile(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        File.WriteAllBytes(path, BuildIcoBytes());
    }

    private static LinearGradientBrush CreateFill()
    {
        var brush = new LinearGradientBrush(
            Color.FromRgb(0x5E, 0xA3, 0xEF),
            Color.FromRgb(0x3F, 0x87, 0xDA),
            new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// 画一个圆角方块 + 白色五角星，输出自上而下的 BGRA 像素。
    /// 不用"班"字：托盘实际只有 16~24 像素，汉字笔画会糊成一团，星形轮廓更认得出来。
    /// </summary>
    private static byte[] RenderPixels(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var pad = Math.Max(0.5, size * 0.03);
            var box = new Rect(pad, pad, size - pad * 2, size - pad * 2);
            var radius = box.Width * 0.26;
            dc.DrawRoundedRectangle(Fill, null, box, radius, radius);

            dc.DrawGeometry(Brushes.White, null,
                StarGeometry(box.X + box.Width / 2, box.Y + box.Height / 2, box.Width * 0.38));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var stride = size * 4;
        var pixels = new byte[stride * size];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    /// <summary>五角星：外顶点与内顶点交替，内径取 0.5 让它在小尺寸下够"胖"</summary>
    private static Geometry StarGeometry(double centerX, double centerY, double outer)
    {
        var inner = outer * 0.5;
        var figure = new PathFigure { IsClosed = true, IsFilled = true };
        for (var i = 0; i < 10; i++)
        {
            var radius = i % 2 == 0 ? outer : inner;
            var angle = -Math.PI / 2 + i * Math.PI / 5;
            var point = new Point(centerX + radius * Math.Cos(angle), centerY + radius * Math.Sin(angle));
            if (i == 0) figure.StartPoint = point;
            else figure.Segments.Add(new LineSegment(point, true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    /// <summary>
    /// 拼 ICO 容器：ICONDIR + 每帧 ICONDIRENTRY + BITMAPINFOHEADER + BGRA 位图 + AND 掩码。
    /// 用未压缩的 32bpp DIB，兼容性最好（PNG 压缩格式老系统不认）。
    /// </summary>
    private static byte[] BuildIco(List<(int Size, byte[] Pixels)> frames)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);

        writer.Write((ushort)0);              // reserved
        writer.Write((ushort)1);              // type = icon
        writer.Write((ushort)frames.Count);

        var offset = 6 + 16 * frames.Count;
        foreach (var (size, pixels) in frames)
        {
            var maskStride = (size + 31) / 32 * 4;   // AND 掩码每行按 4 字节对齐
            var imageSize = 40 + pixels.Length + maskStride * size;

            writer.Write((byte)size);          // width（256 才写 0，这里最大 64）
            writer.Write((byte)size);          // height
            writer.Write((byte)0);             // 调色板数
            writer.Write((byte)0);             // reserved
            writer.Write((ushort)1);           // planes
            writer.Write((ushort)32);          // bpp
            writer.Write(imageSize);
            writer.Write(offset);

            offset += imageSize;
        }

        foreach (var (size, pixels) in frames)
        {
            var maskStride = (size + 31) / 32 * 4;

            // BITMAPINFOHEADER：高度写两倍（XOR + AND 两张图）
            writer.Write(40);
            writer.Write(size);
            writer.Write(size * 2);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(0);                                  // BI_RGB
            writer.Write(pixels.Length + maskStride * size);
            writer.Write(0); writer.Write(0);                 // 分辨率
            writer.Write(0); writer.Write(0);                 // 调色板

            // ICO 的像素是自下而上存的，RenderTargetBitmap 是自上而下
            var stride = size * 4;
            for (var y = size - 1; y >= 0; y--) writer.Write(pixels, y * stride, stride);

            // AND 掩码全 0：透明度交给 alpha 通道
            writer.Write(new byte[maskStride * size]);
        }

        writer.Flush();
        return buffer.ToArray();
    }
}
