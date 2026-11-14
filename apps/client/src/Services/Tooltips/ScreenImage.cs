namespace AlbionPortaler.Client.Services.Tooltips;

// A BGRA screen capture with the few image operations the tooltip reader needs.
public sealed class ScreenImage
{
    public ScreenImage(int width, int height, byte[] pixels)
    {
        if (pixels.Length != width * height * 4)
        {
            throw new ArgumentException("Expected 4 bytes (BGRA) per pixel.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public (byte R, byte G, byte B) Pixel(int x, int y)
    {
        var index = (y * Width + x) * 4;
        return (Pixels[index + 2], Pixels[index + 1], Pixels[index]);
    }

    // The part of the rectangle that lies inside the image.
    public ScreenImage Crop(int x, int y, int width, int height)
    {
        var left = Math.Clamp(x, 0, Width);
        var top = Math.Clamp(y, 0, Height);
        var right = Math.Clamp(x + width, left, Width);
        var bottom = Math.Clamp(y + height, top, Height);
        var cropped = new byte[(right - left) * (bottom - top) * 4];

        for (var row = top; row < bottom; row++)
        {
            Array.Copy(Pixels, (row * Width + left) * 4, cropped, (row - top) * (right - left) * 4, (right - left) * 4);
        }

        return new ScreenImage(right - left, bottom - top, cropped);
    }

    // Paints the part of the rectangle that lies inside the image black, in place.
    public void Clear(int x, int y, int width, int height)
    {
        var left = Math.Clamp(x, 0, Width);
        var top = Math.Clamp(y, 0, Height);
        var right = Math.Clamp(x + width, left, Width);
        var bottom = Math.Clamp(y + height, top, Height);

        for (var row = top; row < bottom; row++)
        {
            Array.Clear(Pixels, (row * Width + left) * 4, (right - left) * 4);
        }
    }

    // Bilinear upscale: Windows OCR misses the small tooltip font at its real size.
    public ScreenImage Scale(int factor)
    {
        var width = Width * factor;
        var height = Height * factor;
        var scaled = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Clamp((y + 0.5) / factor - 0.5, 0, Height - 1);
            var y0 = (int)sourceY;
            var y1 = Math.Min(y0 + 1, Height - 1);
            var fy = sourceY - y0;

            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Clamp((x + 0.5) / factor - 0.5, 0, Width - 1);
                var x0 = (int)sourceX;
                var x1 = Math.Min(x0 + 1, Width - 1);
                var fx = sourceX - x0;

                for (var channel = 0; channel < 4; channel++)
                {
                    var top = Pixels[(y0 * Width + x0) * 4 + channel] * (1 - fx) + Pixels[(y0 * Width + x1) * 4 + channel] * fx;
                    var bottom = Pixels[(y1 * Width + x0) * 4 + channel] * (1 - fx) + Pixels[(y1 * Width + x1) * 4 + channel] * fx;
                    scaled[(y * width + x) * 4 + channel] = (byte)Math.Round(top * (1 - fy) + bottom * fy);
                }
            }
        }

        return new ScreenImage(width, height, scaled);
    }

    // Black where isInk(r, g, b) holds, white elsewhere: plain text for the OCR.
    public ScreenImage Mask(Func<byte, byte, byte, bool> isInk)
    {
        var masked = new byte[Pixels.Length];
        for (var index = 0; index < Pixels.Length; index += 4)
        {
            var value = isInk(Pixels[index + 2], Pixels[index + 1], Pixels[index]) ? (byte)0 : (byte)255;
            masked[index] = masked[index + 1] = masked[index + 2] = value;
            masked[index + 3] = 255;
        }

        return new ScreenImage(Width, Height, masked);
    }

    // White margin around the image; the OCR ignores text that touches the border.
    public ScreenImage Pad(int margin)
    {
        var width = Width + margin * 2;
        var padded = new byte[width * (Height + margin * 2) * 4];
        Array.Fill(padded, (byte)255);

        for (var row = 0; row < Height; row++)
        {
            Array.Copy(Pixels, row * Width * 4, padded, ((row + margin) * width + margin) * 4, Width * 4);
        }

        return new ScreenImage(width, Height + margin * 2, padded);
    }
}
