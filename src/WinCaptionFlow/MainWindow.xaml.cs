using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;

namespace WinCaptionFlow;

public sealed partial class MainWindow : Window
{
    private readonly DispatcherTimer timer = new();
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
        AppWindow.Resize(new Windows.Graphics.SizeInt32(780, 510));
        if (Settings.Initialize() is string error)
        {
            Warning.Message = error;
            Warning.IsOpen = true;
        }

        var args = Environment.GetCommandLineArgs();
        if (args is [_, "--smoke-test"]) return;

        timer.Interval = TimeSpan.FromMilliseconds(300);
        timer.Tick += Poll;
        timer.Start();
        Closed += (_, _) =>
        {
            closed = true;
            timer.Stop();
        };
        if (probing)
            RunProbe(args.ElementAtOrDefault(2));
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        reader = new(probing);
        previous = null;
        Status.Text = "正在重新连接…";
        Poll(null, null);
    }

    private async void Poll(object? sender, object? args)
    {
        if (busy || closed) return;
        busy = true;
        var source = reader;
        try
        {
            var result = await Task.Run(source.Read);
            if (closed || source != reader || previous == result) return;
            previous = result;
            timer.Interval = TimeSpan.FromMilliseconds(result.State == SourceState.Reading ? 300 : 900);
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
        if (result.State != SourceState.Reading) return;

        Placeholder.Visibility = Visibility.Collapsed;
        Scroller.Visibility = Visibility.Visible;
        CopyButton.IsEnabled = true;
        Transcript.Text = result.Text;
        Footer.Text = $"最后更新　{DateTime.Now:HH:mm:ss}";
        DispatcherQueue.TryEnqueue(() => Scroller.ChangeView(null, Scroller.ScrollableHeight, null, true));
    }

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
                    Transcript.Text.Contains(marker, StringComparison.OrdinalIgnoreCase);
            }
            Console.WriteLine($"{current.State} {current.Method} length={current.Text.Length} updates={updates} matched={matched}");
        }
        Environment.ExitCode = updates == 0 ? 2 : marker != null && !matched ? 3 : 0;
        Close();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Transcript.Text)) return;
        try
        {
            var data = new DataPackage();
            data.SetText(Transcript.Text);
            Clipboard.SetContent(data);
            Clipboard.Flush();
            Footer.Text = "已复制当前字幕";
        }
        catch (Exception)
        {
            Footer.Text = "无法写入剪贴板，请重试";
        }
    }
}
