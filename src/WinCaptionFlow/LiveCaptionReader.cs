using System.Diagnostics;
using System.Runtime.InteropServices;
using Interop.UIAutomationClient;

namespace WinCaptionFlow;

internal enum SourceState { Closed, WaitingForControl, WaitingForSpeech, Reading, Unavailable }

internal sealed record Snapshot(SourceState State, string Text = "", string Method = "");

// All COM calls run serially outside the WinUI dispatcher. A failed read invalidates
// the cached element, for example when the system replaces its caption window.
internal sealed class LiveCaptionReader
{
    private const int AutomationIdProperty = 30011;
    private const int TextPatternId = 10014;
    private IUIAutomation? automation;
    private IUIAutomationElement? caption;
    private long refreshAt;

    public Snapshot Read()
    {
        try
        {
            if (caption is null || Environment.TickCount64 >= refreshAt)
            {
                var handle = FindWindow();
                caption = null;
                if (handle == IntPtr.Zero) return new(SourceState.Closed);

                automation ??= new CUIAutomation8Class();
                var window = automation.ElementFromHandle(handle);
                var condition = automation.CreatePropertyCondition(AutomationIdProperty, "CaptionsTextBlock");
                caption = window.FindFirst(TreeScope.TreeScope_Descendants, condition);
                if (caption is null) return new(SourceState.WaitingForControl);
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
                ? new(SourceState.WaitingForSpeech)
                : new(SourceState.Reading, text.Trim(), method);
        }
        catch (Exception ex) when (ex is COMException or InvalidComObjectException or
                                   InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            caption = null;
            automation = null;
            return new(SourceState.Unavailable, Method: $"0x{ex.HResult:X8}");
        }
    }

    private static IntPtr FindWindow()
    {
        var processes = Process.GetProcessesByName("LiveCaptions");
        try
        {
            foreach (var process in processes)
            {
                var handle = process.MainWindowHandle;
                if (handle != IntPtr.Zero) return handle;
            }
            return IntPtr.Zero;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
