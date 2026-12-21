using Microsoft.UI.Xaml;

namespace WinCaptionFlow;

public sealed partial class MainWindow
{
    private long generation;
    private bool starting;
    private EditorTarget? target;
    private LiveTail? tail;
    private nint sourceWindow;
    private Func<Snapshot>? testSource;
    private nint testWindow;

    private void StopTyping(string? reason = null)
    {
        generation++;
        starting = false;
        target = null;
        tail = null;
        if (!closed) ShowOff(reason);
    }

    private async void ToggleTyping()
    {
        if (closed) return;
        if (starting || target != null)
        {
            StopTyping();
            return;
        }

        if (Preferences.Recording) return;
        nint window = NativeInput.GetForegroundWindow();
        if (window == WinRT.Interop.WindowNative.GetWindowHandle(this))
        {
            ShowOff("请先将光标放在目标应用的输入框中。");
            return;
        }
        if (testWindow != 0 && window != testWindow) return;
        long token = ++generation;
        starting = true;
        InputStatus.Text = "正在检查目标输入框…";
        try
        {
            // Take a fresh baseline instead of the preceding timer tick. Never
            // share the polling reader's cached COM element across concurrent calls.
            var baseline = Task.Run(testSource ?? new LiveCaptionReader().Read);
            var editor = await Task.Run(() => EditorTarget.Capture(window, testWindow != 0));
            var initial = await baseline;
            if (generation != token) return;
            if (editor == null || window != NativeInput.GetForegroundWindow())
            {
                StopTyping("请将光标放在可编辑的普通文本框内，并取消选区。");
                return;
            }
            if (initial.State is not (SourceState.Reading or SourceState.WaitingForSpeech))
            {
                StopTyping("请先打开 Windows 实时字幕并确认字幕可用。");
                return;
            }
            sourceWindow = initial.Window;
            tail = new(initial.Text);
            target = editor;
            starting = false;
            InputStatus.Text = $"● 实时输入已开启　·　按 {shortcut.Current} 停止";
            timer.Interval = TimeSpan.FromMilliseconds(250);
        }
        catch (Exception)
        {
            if (generation == token) StopTyping("无法验证输入框或字幕来源。");
        }
    }

    private async Task UpdateTyping(Snapshot result, long token)
    {
        if (token != generation || target is not { } editor || tail == null) return;
        if (sourceWindow != result.Window || result.State is not (SourceState.Reading or SourceState.WaitingForSpeech))
        {
            StopTyping("字幕来源已断开或切换。");
            return;
        }
        try
        {
            var now = Environment.TickCount64;
            if (result.State == SourceState.Reading && !tail.Observe(result.Text, now))
            {
                StopTyping("无法确定新旧字幕边界，请核对后重新开启。");
                return;
            }
            var focused = await Task.Run(() => EditorTarget.Capture(editor.Window, testWindow != 0));
            if (token != generation || tail == null) return;
            if (!editor.Matches(focused) || NativeInput.GetForegroundWindow() != editor.Window)
            {
                StopTyping("焦点或编辑状态已改变。");
                return;
            }
            if (result.State != SourceState.Reading || NativeInput.ModifiersDown) return;
            string text = tail.TakeStable(now);
            if (text.Length > 0 && !NativeInput.Write(editor.Window, text))
                StopTyping("输入未完成，请核对目标应用中的文字。");
        }
        catch (Exception)
        {
            if (token == generation) StopTyping("无法继续验证输入框，请核对目标应用。");
        }
    }
}
