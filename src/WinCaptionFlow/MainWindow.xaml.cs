using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;

namespace WinCaptionFlow;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(780, 510));
        if (Settings.Initialize() is string error)
        {
            Warning.Message = error;
            Warning.IsOpen = true;
        }
    }

    private void Retry_Click(object sender, RoutedEventArgs e) { }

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
