using Microsoft.UI.Xaml;

namespace WinCaptionFlow;

public partial class App : Application
{
    private MainWindow? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new MainWindow();
        if (Environment.GetCommandLineArgs() is [_, "--smoke-test"])
        {
            ((FrameworkElement)window.Content).Loaded += (_, _) =>
                window.DispatcherQueue.TryEnqueue(() => window.Close());
        }
        window.Activate();
    }
}
