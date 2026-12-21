using System.Diagnostics;
using System.Runtime.InteropServices;
using Interop.UIAutomationClient;

namespace WinCaptionFlow;

internal enum SourceState { Closed, WaitingForControl, WaitingForSpeech, Reading, Unavailable }

internal sealed record Snapshot(SourceState State, string Text = "", string Method = "", nint Window = 0);

// All COM calls run serially outside the WinUI dispatcher. A failed read invalidates
// the cached element, for example when the system replaces its caption window.
internal sealed class LiveCaptionReader(bool diagnostics = false)
{
    private const int AutomationIdProperty = 30011;
    private const int TextPatternId = 10014;
    private IUIAutomation? automation;
    private IUIAutomationElement? caption;
    private long refreshAt;
    private nint sourceWindow;
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);

    public Snapshot Read()
    {
        try
        {
            if (caption is null || !IsWindow(sourceWindow) || Environment.TickCount64 >= refreshAt)
            {
                var handle = FindWindow();
                sourceWindow = handle;
                caption = null;
                if (handle == IntPtr.Zero) return new(SourceState.Closed);

                automation ??= new CUIAutomation8Class();
                var window = automation.ElementFromHandle(handle);
                var condition = automation.CreatePropertyCondition(AutomationIdProperty, "CaptionsTextBlock");
                caption = window.FindFirst(TreeScope.TreeScope_Descendants, condition);
                if (caption is null)
                {
                    var ready = automation.CreatePropertyCondition(AutomationIdProperty, "ReadyToCaptionTextBlock");
                    if (window.FindFirst(TreeScope.TreeScope_Descendants, ready) != null)
                        return new(SourceState.WaitingForSpeech, Window: handle);
                    return new(SourceState.WaitingForControl,
                        Method: diagnostics ? DescribeControls(window) : "");
                }
                refreshAt = Environment.TickCount64 + 3000;
            }

            string method = "Name";
            string? text = caption.CurrentName;
            if (string.IsNullOrWhiteSpace(text) &&
                caption.GetCurrentPattern(TextPatternId) is IUIAutomationTextPattern pattern)
            {
                method = "TextPattern";
                text = pattern.DocumentRange.GetText(-1);
            }

            return string.IsNullOrWhiteSpace(text)
                ? new(SourceState.WaitingForSpeech, Window: sourceWindow)
                : new(SourceState.Reading, text.Trim(), method, sourceWindow);
        }
        catch (Exception ex) when (ex is COMException or InvalidComObjectException or
                                   InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            caption = null;
            automation = null;
            return new(SourceState.Unavailable, Method: $"0x{ex.HResult:X8}");
        }
    }

    // Only inspect static control identifiers in the native window. In particular,
    // never dump accessible names, values or document text into probe output.
    private string DescribeControls(IUIAutomationElement window)
    {
        var controls = window.FindAll(TreeScope.TreeScope_Descendants, automation!.CreateTrueCondition());
        var ids = new HashSet<string>();
        for (int i = 0; i < Math.Min(controls.Length, 80); i++)
        {
            var id = controls.GetElement(i).CurrentAutomationId;
            if (id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
                ids.Add(id);
        }
        return $"controls={controls.Length} ids=[{string.Join(",", ids)}]";
    }

    private static IntPtr FindWindow()
    {
        var processes = Process.GetProcessesByName("LiveCaptions");
        try
        {
            foreach (var process in processes)
            {
                var handle = process.MainWindowHandle;
                if (handle != IntPtr.Zero && string.Equals(process.MainModule?.FileName,
                    Path.Combine(Environment.SystemDirectory, "LiveCaptions.exe"), StringComparison.OrdinalIgnoreCase))
                    return handle;
            }
            return IntPtr.Zero;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
