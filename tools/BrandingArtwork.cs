using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class BrandingArtwork
{
    private static readonly Color Navy = Color.FromArgb(18, 30, 48);
    private static readonly Color Accent = Color.FromArgb(48, 219, 191);

    private static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float diameter = radius * 2;
        path.AddArc(x, y, diameter, diameter, 180, 90);
        path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
        path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90);
        path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Bitmap Mark(int size, bool disabled)
    {
        const int supersampling = 4;
        using (var large = new Bitmap(size * supersampling, size * supersampling, PixelFormat.Format32bppArgb))
        {
            using (Graphics graphics = Graphics.FromImage(large))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.ScaleTransform(large.Width / 256F, large.Height / 256F);
                using (var background = new SolidBrush(Navy))
                using (var shell = Rounded(8, 8, 240, 240, 52))
                    graphics.FillPath(background, shell);

                Color headphones = disabled ? Color.FromArgb(166, 181, 198) : Color.FromArgb(243, 249, 255);
                using (var band = new Pen(headphones, 19) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    graphics.DrawArc(band, 65, 57, 126, 148, 180, 180);
                using (var ear = new SolidBrush(headphones))
                using (var left = Rounded(46, 121, 38, 68, 16))
                using (var right = Rounded(172, 121, 38, 68, 16))
                {
                    graphics.FillPath(ear, left);
                    graphics.FillPath(ear, right);
                }
                using (var separation = new Pen(Navy, 10))
                using (var pill = Rounded(110, 169, 116, 59, 29.5F))
                using (var fill = new SolidBrush(disabled ? Color.FromArgb(98, 115, 137) : Accent))
                {
                    graphics.DrawPath(separation, pill);
                    graphics.FillPath(fill, pill);
                }
                using (var knob = new SolidBrush(Color.White))
                    graphics.FillEllipse(knob, disabled ? 120 : 177, 179, 39, 39);
            }
            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(large, new Rectangle(0, 0, size, size), 0, 0, large.Width, large.Height, GraphicsUnit.Pixel);
            }
            return result;
        }
    }

    private static void WriteIcon(string file, bool disabled)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var images = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            using (Bitmap mark = Mark(sizes[i], disabled))
            using (var memory = new MemoryStream())
            using (var frame = new BinaryWriter(memory))
            {
                int size = sizes[i];
                if (size == 256)
                {
                    mark.Save(memory, ImageFormat.Png);
                    images[i] = memory.ToArray();
                    continue;
                }
                int maskStride = ((size + 31) / 32) * 4;
                frame.Write(40);
                frame.Write(size);
                frame.Write(size * 2);
                frame.Write((ushort)1);
                frame.Write((ushort)32);
                frame.Write(0);
                frame.Write(size * (size * 4 + maskStride));
                frame.Write(0);
                frame.Write(0);
                frame.Write(0);
                frame.Write(0);
                for (int y = size - 1; y >= 0; y--)
                    for (int x = 0; x < size; x++)
                    {
                        Color pixel = mark.GetPixel(x, y);
                        frame.Write(pixel.B);
                        frame.Write(pixel.G);
                        frame.Write(pixel.R);
                        frame.Write(pixel.A);
                    }
                for (int y = size - 1; y >= 0; y--)
                {
                    var mask = new byte[maskStride];
                    for (int x = 0; x < size; x++)
                        if (mark.GetPixel(x, y).A == 0) mask[x / 8] |= (byte)(128 >> (x % 8));
                    frame.Write(mask);
                }
                images[i] = memory.ToArray();
            }
        }
        using (var writer = new BinaryWriter(File.Create(file)))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(images[i].Length);
                writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] image in images) writer.Write(image);
        }
    }

    private static void Main(string[] args)
    {
        string directory = args[0];
        Directory.CreateDirectory(directory);
        WriteIcon(Path.Combine(directory, "HeadsetAutoSwitch.ico"), false);
        WriteIcon(Path.Combine(directory, "HeadsetAutoSwitch.Disabled.ico"), true);
        using (Bitmap mark = Mark(256, false))
        {
            mark.Save(Path.Combine(directory, "HeadsetAutoSwitch.png"), ImageFormat.Png);
            using (var logo = new Bitmap(1120, 256, PixelFormat.Format32bppArgb))
            using (Graphics graphics = Graphics.FromImage(logo))
            using (var title = new Font("Segoe UI", 47, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var subtitle = new Font("Segoe UI", 27, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var text = new SolidBrush(Navy))
            using (var secondary = new SolidBrush(Color.FromArgb(79, 99, 120)))
            {
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.DrawImageUnscaled(mark, 0, 0);
                graphics.DrawString("Headset AutoSwitch", title, text, 282, 66);
                graphics.DrawString("Your headset. The right output.", subtitle, secondary, 286, 133);
                logo.Save(Path.Combine(directory, "HeadsetAutoSwitch.Logo.png"), ImageFormat.Png);
            }
        }
    }
}
