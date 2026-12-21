using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Runtime.InteropServices;

namespace WinCaptionFlow;

public sealed partial class SettingsPage : Page
{
    private Shortcut? proposed;
    internal bool Recording { get; private set; }
    internal Func<Shortcut?, string?>? Apply { get; set; }

    public SettingsPage() => InitializeComponent();

    internal void ShowBinding(Shortcut? active, string? error = null)
    {
        Active.Text = active == null ? "当前未绑定" : $"正在使用　{active}";
        if (error != null) Feedback(error);
    }

    private void Record_Click(object sender, RoutedEventArgs args)
    {
        proposed = null;
        Save.IsEnabled = Result.IsOpen = false;
        Recording = true;
        Record.Content = "请按组合键…";
        Record.Focus(FocusState.Programmatic);
    }

    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private static bool Down(int key) => GetKeyState(key) < 0;

    private void Record_KeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (!Recording) return;
        uint key = (uint)args.OriginalKey;
        if (key == 9) return;
        args.Handled = true;
        if (key == 27) { CancelRecording(); return; }
        if (key is 16 or 17 or 18 or >= 160 and <= 165) return;
        uint mods = (Down(18) ? 1u : 0) | (Down(17) ? 2u : 0) | (Down(16) ? 4u : 0);
        var value = new Shortcut(mods, key);
        if (!value.Valid || Down(91) || Down(92))
        {
            Feedback("请使用 Ctrl 或 Alt 搭配字母、数字或 F1–F11。");
            return;
        }
        proposed = value;
        Recording = Result.IsOpen = false;
        Record.Content = value.ToString();
        Save.IsEnabled = true;
    }

    private void Record_LostFocus(object sender, RoutedEventArgs args) => CancelRecording();

    internal void CancelRecording()
    {
        if (!Recording) return;
        Recording = false;
        Record.Content = "录制快捷键";
    }

    private void Save_Click(object sender, RoutedEventArgs args) => Commit(proposed);
    private void Clear_Click(object sender, RoutedEventArgs args) => Commit(null);
    private void Commit(Shortcut? value)
    {
        if (Apply == null) return;
        var error = Apply(value);
        if (error == null)
        {
            Save.IsEnabled = false;
            Record.Content = "录制快捷键";
            ShowBinding(value);
        }
        Feedback(error);
    }

    private void Feedback(string? error)
    {
        Result.Severity = error == null ? InfoBarSeverity.Success : InfoBarSeverity.Error;
        Result.Message = error ?? "设置已保存。";
        Result.IsOpen = true;
    }
}
