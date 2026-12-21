using System.Runtime.InteropServices;
using Interop.UIAutomationClient;

namespace WinCaptionFlow;

internal sealed record EditorTarget(nint Window, int Process, int[] RuntimeId)
{
    // Called on an MTA worker, including when checking an editor in our test window.
    // No editor content is read. A nonempty or indeterminate selection is unsafe.
    public static EditorTarget? Capture(nint expectedWindow, bool diagnostic = false)
    {
        EditorTarget? Reject(string reason)
        {
            if (diagnostic) Console.WriteLine("GUARD " + reason);
            return null;
        }
        if (expectedWindow == 0 || NativeInput.GetForegroundWindow() != expectedWindow) return Reject("foreground");
        IUIAutomation automation = new CUIAutomation8Class();
        var element = automation.GetFocusedElement();
        if (element == null || element.CurrentHasKeyboardFocus == 0) return Reject("no focus");
        if (element.CurrentIsPassword != 0 || element.CurrentIsEnabled == 0) return Reject("password or disabled");
        if (element.CurrentControlType is not (50004 or 50030)) return Reject("not an editor");
        if (element.GetCurrentPattern(10014) is not IUIAutomationTextPattern text) return Reject("no text pattern");
        var selection = text.GetSelection();
        if (selection == null || selection.Length != 1) return Reject("indeterminate selection");
        var range = selection.GetElement(0);
        if (range.CompareEndpoints(0, range, (TextPatternRangeEndpoint)1) != 0) return Reject("active selection");

        if (element.GetCurrentPattern(10002) is IUIAutomationValuePattern value)
        {
            if (value.CurrentIsReadOnly != 0) return Reject("read-only");
        }
        else if (range.GetAttributeValue(40015) is not false) return Reject("unknown write access");
        var id = element.GetRuntimeId()?.Cast<int>().ToArray();
        if (id == null || id.Length == 0 || NativeInput.GetForegroundWindow() != expectedWindow) return Reject("identity");
        return new(expectedWindow, element.CurrentProcessId, id);
    }

    public bool Matches(EditorTarget? other) => other != null && other.Process == Process &&
        other.Window == Window && RuntimeId.SequenceEqual(other.RuntimeId);
}

internal static class NativeInput
{
    // INPUT contains an aligned union of keyboard, mouse and hardware input.
    // This project publishes only for win-x64.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    internal struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
    }

    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] events, int size);

    internal static bool ModifiersDown => GetAsyncKeyState(16) < 0 || GetAsyncKeyState(17) < 0 ||
        GetAsyncKeyState(18) < 0 || GetAsyncKeyState(91) < 0 || GetAsyncKeyState(92) < 0;

    internal static bool Send(nint window, Input[] events) =>
        !ModifiersDown && GetForegroundWindow() == window &&
        SendInput((uint)events.Length, events, Marshal.SizeOf<Input>()) == events.Length;

    internal static bool Write(nint window, string text)
    {
        var events = new Input[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            events[2 * i] = new Input { Type = 1, Scan = text[i], Flags = 4 };
            events[2 * i + 1] = new Input { Type = 1, Scan = text[i], Flags = 6 };
        }
        return Send(window, events);
    }
}
