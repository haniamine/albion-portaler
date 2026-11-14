using System.Runtime.InteropServices;

namespace AlbionPortaler.Client.Services;

// A system-wide shortcut (RegisterHotKey) that also works while Albion has the focus.
// Windows posts WM_HOTKEY to the thread that registered it, so the shortcut gets its
// own thread and message loop. Windows consumes the key press: Albion does not see it.
public sealed class GlobalHotkey : IDisposable
{
    private const uint WmHotkey = 0x0312;
    private const uint WmQuit = 0x0012;
    private const uint ModAlt = 0x1;
    private const uint ModControl = 0x2;
    private const uint ModShift = 0x4;
    private const uint ModWin = 0x8;
    private const uint ModNoRepeat = 0x4000;

    // Key names as Avalonia's Key enum spells them, with their virtual-key codes.
    private static readonly Dictionary<string, uint> Keys = BuildKeys();

    private readonly Thread _thread;
    private uint _threadId;

    private GlobalHotkey(uint modifiers, uint virtualKey, Action pressed, TaskCompletionSource<bool> registered)
    {
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // creates the thread's message queue
            if (!RegisterHotKey(IntPtr.Zero, 1, modifiers | ModNoRepeat, virtualKey))
            {
                registered.SetResult(false);
                return;
            }

            registered.SetResult(true);
            while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                if (message.Message == WmHotkey)
                {
                    pressed();
                }
            }

            UnregisterHotKey(IntPtr.Zero, 1);
        })
        {
            IsBackground = true,
            Name = "Global hotkey"
        };
        _thread.Start();
    }

    // Null when the shortcut is invalid or another app already uses it. `pressed` runs
    // on the shortcut's thread.
    public static GlobalHotkey? Register(string hotkey, Action pressed)
    {
        if (!TryParse(hotkey, out var modifiers, out var virtualKey))
        {
            return null;
        }

        var registered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var instance = new GlobalHotkey(modifiers, virtualKey, pressed, registered);
        return registered.Task.GetAwaiter().GetResult() ? instance : null;
    }

    public static bool IsKeyName(string name) => Keys.ContainsKey(name);

    // "Ctrl+Shift+O", "Alt+F2", "F9". Letters and digits need Ctrl, Alt or Win, so typing
    // in the game chat is never swallowed.
    public static bool TryParse(string? hotkey, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        var parts = (hotkey ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !Keys.TryGetValue(parts[^1], out virtualKey))
        {
            return false;
        }

        foreach (var part in parts[..^1])
        {
            modifiers |= part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => ModControl,
                "alt" => ModAlt,
                "shift" => ModShift,
                "win" => ModWin,
                _ => uint.MaxValue
            };
        }

        var typed = virtualKey is >= '0' and <= 'Z' or >= 0x60 and <= 0x69;
        return modifiers != uint.MaxValue && (!typed || (modifiers & (ModControl | ModAlt | ModWin)) != 0);
    }

    public void Dispose()
    {
        PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
    }

    private static Dictionary<string, uint> BuildKeys()
    {
        var keys = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["Insert"] = 0x2D,
            ["Delete"] = 0x2E,
            ["Home"] = 0x24,
            ["End"] = 0x23,
            ["PageUp"] = 0x21,
            ["PageDown"] = 0x22,
            ["Pause"] = 0x13,
            ["Scroll"] = 0x91
        };
        for (var letter = 'A'; letter <= 'Z'; letter++)
        {
            keys[letter.ToString()] = letter;
        }

        for (var digit = 0u; digit <= 9; digit++)
        {
            keys[digit.ToString()] = '0' + digit;
            keys[$"NumPad{digit}"] = 0x60 + digit;
        }

        for (var number = 1u; number <= 24; number++)
        {
            keys[$"F{number}"] = 0x6F + number;
        }

        return keys;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Window;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg message, IntPtr window, uint filterMin, uint filterMax);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Msg message, IntPtr window, uint filterMin, uint filterMax, uint remove);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
