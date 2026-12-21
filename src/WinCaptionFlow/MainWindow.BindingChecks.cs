using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace WinCaptionFlow;

public sealed partial class MainWindow
{
    // Exercise the real recorder in the foreground without touching saved preferences.
    private async void CheckBinding()
    {
        Environment.ExitCode = 1;
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var scratch = new Settings(file);
            if (scratch.Initialize() != null) throw new IOException("test settings unavailable");
            Preferences.Apply = value => shortcut.Change(value, scratch);
            Navigation.SelectedItem = SettingsTab;
            await Task.Delay(700);
            nint hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var value = new Shortcut(6, 120);
            if (NativeInput.GetForegroundWindow() != hwnd || shortcut.Change(value) != null)
                throw new InvalidOperationException("test window not focused or Ctrl Shift F9 occupied");
            shortcut.Change(null);

            async Task Click(string name)
            {
                var button = (Button)Preferences.FindName(name);
                ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
                await Task.Delay(250);
            }
            await Click("Record");
            NativeInput.Input Key(ushort key, bool up = false) =>
                new() { Type = 1, Key = key, Flags = up ? 2u : 0 };
            if (!Preferences.Recording || !NativeInput.Send(hwnd,
                [Key(17), Key(16), Key(120), Key(120, true), Key(16, true), Key(17, true)]))
                throw new InvalidOperationException("recording unavailable");
            await Task.Delay(350);
            await Click("Save");
            var restored = new Settings(file);
            if (shortcut.Current != value || restored.Initialize() != null || restored.Binding != value)
                throw new InvalidOperationException("record, save or reload");
            Console.WriteLine("PASS record, register, persist and reload Ctrl Shift F9");
            await Click("Clear");
            var cleared = new Settings(file);
            if (shortcut.Current != null || cleared.Initialize() != null || cleared.Binding != null)
                throw new InvalidOperationException("clear failed");
            Console.WriteLine("PASS unregister and clear");
            Environment.ExitCode = 0;
        }
        catch (Exception ex) { Console.WriteLine($"FAIL {ex.GetType().Name}: {ex.Message}"); }
        finally
        {
            File.Delete(file);
            if (!closed) Close();
        }
    }
}
