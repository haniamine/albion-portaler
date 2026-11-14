using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AlbionPortaler.Client.Services.Tooltips;

// Copies screen pixels from the Albion window while it is the window in front,
// the same way a screenshot tool does. The game process itself is never touched.
public static class ScreenCapture
{
    private const uint SourceCopy = 0x00CC0020;
    private static uint _albionProcessId;
    private static uint _otherProcessId;
    private static IntPtr _paintedOutWindow;

    // A window of this app over the game that screen captures can see (the overlay when
    // OverlaySettings.VisibleInCaptures is on); IntPtr.Zero for none. It is painted black
    // in every capture, so the readers never take its graph for game pixels.
    public static void SetPaintedOutWindow(IntPtr window) => Volatile.Write(ref _paintedOutWindow, window);

    // The part of the Albion window around the mouse (where tooltips open), or null
    // when another window is in front or the game is minimized.
    public static ScreenImage? CaptureAroundCursor(int width, int height)
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || !IsAlbionWindow(window) ||
            !GetClientRect(window, out var client) || client.Right <= 0 || client.Bottom <= 0 ||
            !GetCursorPos(out var cursor))
        {
            return null;
        }

        var origin = new Point();
        ClientToScreen(window, ref origin);
        var left = Math.Clamp(cursor.X - width / 2, origin.X, origin.X + Math.Max(0, client.Right - width));
        var top = Math.Clamp(cursor.Y - height / 2, origin.Y, origin.Y + Math.Max(0, client.Bottom - height));
        return Capture(left, top, Math.Min(width, client.Right), Math.Min(height, client.Bottom));
    }

    // The bottom-right part of the Albion window from the given fractions of its size
    // (where the minimap is), with the window height; null when it is not in front.
    public static (ScreenImage Image, int WindowHeight)? CaptureBottomRight(double fromLeft, double fromTop)
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || !IsAlbionWindow(window) ||
            !GetClientRect(window, out var client) || client.Right <= 0 || client.Bottom <= 0)
        {
            return null;
        }

        var origin = new Point();
        ClientToScreen(window, ref origin);
        var left = (int)(client.Right * fromLeft);
        var top = (int)(client.Bottom * fromTop);
        return Capture(origin.X + left, origin.Y + top, client.Right - left, client.Bottom - top) is { } image
            ? (image, client.Bottom)
            : null;
    }

    public static bool IsAlbionInFront()
    {
        var window = GetForegroundWindow();
        return window != IntPtr.Zero && IsAlbionWindow(window);
    }

    private static bool IsAlbionWindow(IntPtr window)
    {
        GetWindowThreadProcessId(window, out var processId);
        if (processId == _albionProcessId)
        {
            return true;
        }

        if (processId == _otherProcessId)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            if (process.ProcessName.StartsWith("Albion-Online", StringComparison.OrdinalIgnoreCase))
            {
                _albionProcessId = processId;
                return true;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // The process exited between the two calls.
        }

        _otherProcessId = processId;
        return false;
    }

    private static ScreenImage? Capture(int left, int top, int width, int height)
    {
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        var previous = SelectObject(memory, bitmap);

        try
        {
            if (!BitBlt(memory, 0, 0, width, height, screen, left, top, SourceCopy))
            {
                return null;
            }

            SelectObject(memory, previous);
            var info = new BitmapInfo
            {
                Size = Marshal.SizeOf<BitmapInfo>(),
                Width = width,
                Height = -height, // top-down rows
                Planes = 1,
                BitCount = 32
            };
            var pixels = new byte[width * height * 4];
            if (GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref info, 0) != height)
            {
                return null;
            }

            var image = new ScreenImage(width, height, pixels);
            var paintedOut = Volatile.Read(ref _paintedOutWindow);
            if (paintedOut != IntPtr.Zero && IsWindowVisible(paintedOut) && GetWindowRect(paintedOut, out var rect))
            {
                image.Clear(rect.Left - left, rect.Top - top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            }

            return image;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
        public int Colors;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr window, ref Point point);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr deviceContext);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr deviceContext);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr deviceContext, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr deviceContext, IntPtr graphicsObject);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr deviceContext, IntPtr bitmap, uint startLine, uint lineCount, byte[] bits, ref BitmapInfo info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr graphicsObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr deviceContext);
}
