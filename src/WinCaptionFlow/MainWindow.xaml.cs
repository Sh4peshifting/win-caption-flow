using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace WinCaptionFlow;

public sealed partial class MainWindow : Window
{
    private readonly DispatcherTimer timer = new();
    private readonly Settings settings = Settings.Portable();
    private readonly GlobalShortcut shortcut;
    private readonly CaptionHistory history = new();
    private ScrollViewer? viewport;
    private readonly bool probing = Environment.GetCommandLineArgs() is [_, "--probe", ..];
    private LiveCaptionReader reader;
    private Snapshot? previous;
    private bool busy;
    private bool closed;
    private bool connected;

    public MainWindow()
    {
        InitializeComponent();
        reader = new(probing);
        Transcript.ItemsSource = history.Rows;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(940, 720));
        Navigation.SelectedItem = CaptionsTab;
        Navigation.SelectionChanged += (_, _) =>
        {
            bool showSettings = ReferenceEquals(Navigation.SelectedItem, SettingsTab);
            Preferences.CancelRecording();
            Preferences.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
            CaptionPage.Visibility = showSettings ? Visibility.Collapsed : Visibility.Visible;
        };
        shortcut = new(WinRT.Interop.WindowNative.GetWindowHandle(this));
        shortcut.Pressed += ToggleTyping;
        Closed += (_, _) => shortcut.Dispose();
        if (settings.Initialize() is string error)
        {
            Warning.Message = error;
            Warning.IsOpen = true;
        }

        var args = Environment.GetCommandLineArgs();
        bool diagnostics = args is [_, "--smoke-test" or "--check-list" or "--probe" or "--check-input" or "--check-binding", ..];
        string? registration = diagnostics ? null : shortcut.Change(settings.Binding);
        Preferences.ShowBinding(shortcut.Current, registration);
        ShowOff(registration);
        Preferences.Apply = value =>
        {
            StopTyping();
            var failure = shortcut.Change(value, settings);
            ShowOff(failure);
            return failure;
        };
        if (args is [_, "--smoke-test"]) return;
        if (args is [_, "--check-binding"])
        {
            ((FrameworkElement)Content).Loaded += (_, _) => DispatcherQueue.TryEnqueue(CheckBinding);
            return;
        }
        if (args is [_, "--check-list", ..])
        {
            ((FrameworkElement)Content).Loaded += (_, _) =>
                DispatcherQueue.TryEnqueue(() => CheckList(args is [_, _, "--clipboard"]));
            return;
        }

        timer.Interval = TimeSpan.FromMilliseconds(300);
        timer.Tick += Poll;
        timer.Start();
        Closed += (_, _) =>
        {
            closed = true;
            StopTyping();
            timer.Stop();
        };
        if (probing)
            RunProbe(args.ElementAtOrDefault(2));
        if (args is [_, "--check-input", ..])
            ((FrameworkElement)Content).Loaded += (_, _) =>
                DispatcherQueue.TryEnqueue(() => CheckInput(args.ElementAtOrDefault(2)));
    }

    private void ShowOff(string? reason = null)
    {
        string label = shortcut.Current?.ToString() ?? "请在设置页绑定快捷键";
        InputStatus.Text = $"实时输入已关闭　·　{label}" + (reason == null ? "" : $"　{reason}");
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        StopTyping();
        reader = new(probing);
        previous = null;
        Status.Text = "正在重新连接…";
        Poll(null, null);
    }

    private async void Poll(object? sender, object? args)
    {
        if (busy || closed || starting) return;
        busy = true;
        var source = reader;
        long token = generation;
        try
        {
            var result = await Task.Run(testSource ?? source.Read);
            if (closed || source != reader) return;
            await UpdateTyping(result, token);
            if (closed || source != reader) return;
            timer.Interval = TimeSpan.FromMilliseconds(target != null ? 250 :
                result.State == SourceState.Reading ? 300 : 900);
            if (previous == result) return;
            previous = result;
            Display(result);
        }
        finally { busy = false; }
    }

    private void Display(Snapshot result)
    {
        Status.Text = result.State switch
        {
            SourceState.Closed when connected => "连接已中断，等待系统实时字幕重新启动。",
            SourceState.Closed => "尚未打开 Windows 实时字幕",
            SourceState.WaitingForControl => "尚未找到字幕正文，请检查系统字幕的语言设置和下载状态。",
            SourceState.WaitingForSpeech => "已连接，等待语音…",
            SourceState.Reading => "正在读取 Windows 实时字幕",
            _ => $"字幕暂时无法读取，正在重试（{result.Method}）"
        };
        if (result.State is SourceState.WaitingForSpeech or SourceState.Reading)
            connected = true;
        if (result.State != SourceState.Reading)
        {
            if (result.State == SourceState.Closed) history.Disconnect();
            return;
        }

        bool follow = AtBottom;
        if (!history.Observe(result.Text, DateTime.Now, Environment.TickCount64)) return;
        Placeholder.Visibility = Visibility.Collapsed;
        Transcript.Visibility = Visibility.Visible;
        CountLabel.Text = $"共 {history.Rows.Count} 段";
        if (follow) DispatcherQueue.TryEnqueue(ScrollToLatest);
    }

    private bool AtBottom => viewport == null || viewport.ScrollableHeight - viewport.VerticalOffset < 4;

    private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T element) return element;
            if (FindChild<T>(child) is T nested) return nested;
        }
        return null;
    }

    private void ScrollToLatest()
    {
        if (closed || history.Rows.Count == 0) return;
        Transcript.ScrollIntoView(history.Rows[^1]);
        Transcript.UpdateLayout();
        if (viewport == null)
        {
            viewport = FindChild<ScrollViewer>(Transcript);
            if (viewport == null) return;
            viewport.ViewChanged += (_, _) =>
                Latest.Visibility = AtBottom ? Visibility.Collapsed : Visibility.Visible;
        }
        viewport.ChangeView(null, viewport.ScrollableHeight, null, true);
    }

    private void Latest_Click(object sender, RoutedEventArgs e) => ScrollToLatest();

    // Exercise the actual window and reader. Never emit transcript text.
    private async void RunProbe(string? marker)
    {
        int updates = 0;
        bool matched = false;
        Snapshot? last = null;
        for (int i = 0; i < 80; i++)
        {
            await Task.Delay(250);
            if (closed) return;
            if (previous is not { } current || current == last) continue;
            last = current;
            if (current.State == SourceState.Reading)
            {
                updates++;
                matched |= !string.IsNullOrEmpty(marker) &&
                    history.Rows.Any(row => row.Text.Contains(marker, StringComparison.OrdinalIgnoreCase));
            }
            Console.WriteLine($"{current.State} {current.Method} length={current.Text.Length} updates={updates} matched={matched} rows={history.Rows.Count} retained={history.Rows.Sum(row => row.Text.Length)}");
        }
        Environment.ExitCode = updates == 0 ? 2 : marker != null && !matched ? 3 : 0;
        Close();
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        int count = Transcript.SelectedItems.Count;
        CopyButton.IsEnabled = count != 0;
        CopyLabel.Text = count == 0 ? "复制所选" : $"复制所选 ({count})";
        Deselect.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Footer.Text = "";
    }

    private void Deselect_Click(object sender, RoutedEventArgs args) => Transcript.SelectedItems.Clear();

    private void CopyRow_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: CaptionRow row }) Copy([row]);
    }

    private void CopySelected_Click(object sender, RoutedEventArgs args) =>
        Copy(Transcript.SelectedItems.Cast<CaptionRow>().ToArray());

    private void Copy(CaptionRow[] rows)
    {
        if (rows.Length == 0) return;
        string text = CaptionRow.Format(rows);
        try
        {
            var data = new DataPackage();
            data.SetText(text);
            if (captureCopy) checkedPackage = data;
            else
            {
                Clipboard.SetContent(data);
                Clipboard.Flush();
            }
            Footer.Text = $"已复制 {rows.Length} 段";
        }
        catch (Exception)
        {
            Footer.Text = "无法写入剪贴板，请重试";
        }
    }
}
