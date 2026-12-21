using System.Runtime.InteropServices;

namespace WinCaptionFlow;

internal sealed class GlobalShortcut : IDisposable
{
    private readonly nint window;
    private readonly Hook hook;
    private readonly bool installed;
    private int active;
    private int next = 100;
    public Shortcut? Current { get; private set; }
    public event Action? Pressed;

    public GlobalShortcut(nint window)
    {
        this.window = window;
        hook = OnMessage;
        installed = SetWindowSubclass(window, hook, 1, 0);
    }

    // Keep the old registration until both the new registration and disk write succeed.
    public string? Change(Shortcut? value, Settings? persist = null)
    {
        if (value == Current) return persist?.Save(value);
        int candidate = next++;
        if (next >= 0xBFFF) next = 100;
        if (value != null && (!installed || !value.Valid ||
            !RegisterHotKey(window, candidate, value.Modifiers | 0x4000, value.Key)))
            return "此快捷键已被占用或系统不允许注册，请换一个组合。";

        if (persist?.Save(value) is string error)
        {
            if (value != null) UnregisterHotKey(window, candidate);
            return error;
        }
        if (Current != null) UnregisterHotKey(window, active);
        active = candidate;
        Current = value;
        return null;
    }

    private nint OnMessage(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (message == 0x0312 && Current != null && wParam == (nuint)active)
        {
            Pressed?.Invoke();
            return 0;
        }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        Change(null);
        if (installed) RemoveWindowSubclass(window, hook, 1);
    }

    private delegate nint Hook(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hwnd, Hook fn, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(nint hwnd, Hook fn, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint msg, nuint wp, nint lp);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}
