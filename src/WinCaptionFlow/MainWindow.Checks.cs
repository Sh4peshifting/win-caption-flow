using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace WinCaptionFlow;

public sealed partial class MainWindow
{
    // Run against the published app, including the WinUI data template and actual
    // button events. Only the isolated CI runner opts into changing its clipboard.
    private DataPackage? checkedPackage;
    private bool captureCopy;

    private async void CheckList(bool systemClipboard)
    {
        Environment.ExitCode = 1;
        captureCopy = !systemClipboard;

        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine($"PASS {name}");
        }

        async Task Invoke(Button button)
        {
            checkedPackage = null;
            Footer.Text = "";
            var peer = new ButtonAutomationPeer(button);
            ((IInvokeProvider)peer).Invoke();
            for (int i = 0; i < 50 && Footer.Text == ""; i++) await Task.Delay(20);
        }

        async Task<string> ReadCopy()
        {
            var content = systemClipboard ? Clipboard.GetContent() : checkedPackage!.GetView();
            return await content.GetTextAsync();
        }

        try
        {
            Display(new(SourceState.Reading, "什么时候出发？稍等。上午三"));
            Transcript.UpdateLayout();
            Require(Transcript.Items.Count == 3 && !CopyButton.IsEnabled, "initial rows and disabled copy");
            var last = history.Rows[2];
            string time = last.Timestamp;
            Transcript.SelectedItems.Add(last);
            Transcript.SelectedItems.Add(history.Rows[0]);
            Navigation.SelectedItem = SettingsTab;
            Require(Preferences.Visibility == Visibility.Visible && CaptionPage.Visibility == Visibility.Collapsed,
                "independent settings page");
            Navigation.SelectedItem = CaptionsTab;
            Display(new(SourceState.Reading, "什么时候出发？稍等。上午九点。带伞吗？"));
            Transcript.UpdateLayout();
            Require(Transcript.Items.Count == 4 && CopyButton.IsEnabled &&
                Transcript.SelectedItems.Count == 2 && Transcript.SelectedItems.Contains(last) &&
                last.Timestamp == time && time.Length == 8, "selection and timestamp survive revision");

            var container = (ListViewItem)Transcript.ContainerFromIndex(2);
            var grid = (Grid)container.ContentTemplateRoot;
            Require(((TextBlock)grid.Children[0]).Text == time &&
                ((TextBlock)grid.Children[1]).Text == "上午九点。", "rendered time and revised text");

            var middle = (ListViewItem)Transcript.ContainerFromIndex(1);
            await Invoke(FindChild<Button>(middle.ContentTemplateRoot)!);
            Require(Footer.Text == "已复制 1 段" && await ReadCopy() == "稍等。" &&
                Transcript.SelectedItems.Count == 2, "individual button preserves selection");

            await Invoke(CopyButton);
            Require(Footer.Text == "已复制 2 段" && await ReadCopy() == "什么时候出发？\r\n上午九点。",
                "chronological multi-copy without time");
            Transcript.SelectedItems.Clear();
            Require(!CopyButton.IsEnabled, "clear selection");
            Transcript.SelectedItems.Add(last);
            Display(new(SourceState.Reading, "带伞吗？会下雨。"));
            Display(new(SourceState.Reading, "上午九点。带伞吗？会下雨。记得带伞！"));
            Transcript.UpdateLayout();
            Require(Transcript.Items.Count == 6 && Transcript.SelectedItems.Single() == last &&
                history.Rows[0].Text == "什么时候出发？" && history.Rows[^1].Text == "记得带伞！",
                "history and selection survive clipping and expansion");
            Console.WriteLine(systemClipboard ? "PASS Windows clipboard" : "PASS in-memory data package");
            Environment.ExitCode = 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {ex.GetType().Name}: {ex.Message}");
        }
        finally { Close(); }
    }
}
