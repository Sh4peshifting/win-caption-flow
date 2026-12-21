using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinCaptionFlow;

public sealed partial class MainWindow
{
    // Interactive checks use only this process's disposable editor. Never send
    // the test chord to another window, or print editor or caption contents.
    private async void CheckInput(string? marker)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Environment.ExitCode = 1;
        var box = new TextBox { Header = "实时输入测试", Text = "原文", AcceptsReturn = true };
        var other = new TextBox { Header = "切换焦点测试" };
        var readOnly = new TextBox { Header = "只读", IsReadOnly = true };
        var password = new PasswordBox { Header = "密码框测试（请勿输入）" };
        var done = new Button { Content = "验证结束", IsTabStop = false };
        var host = new Window
        {
            Title = "Win Caption Flow · 输入验证",
            Content = new StackPanel
            {
                Padding = new Thickness(24), Spacing = 12,
                Children = { box, other, readOnly, password, done }
            }
        };
        host.AppWindow.Resize(new Windows.Graphics.SizeInt32(640, 540));
        testWindow = WinRT.Interop.WindowNative.GetWindowHandle(host);
        bool hostClosed = false;
        host.Closed += (_, _) => { hostClosed = true; StopTyping(); };
        string sample = "旧句。请问";
        if (marker == null) testSource = () => new(SourceState.Reading, sample);

        static void Assert(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS " + name);
        }
        async Task Until(Func<bool> condition, string label, int timeout = 3500)
        {
            long start = Environment.TickCount64;
            while (!condition() && Environment.TickCount64 - start < timeout && !hostClosed && !closed)
                await Task.Delay(50);
            if (!condition()) throw new InvalidOperationException(label + " / " + InputStatus.Text);
        }
        async Task Press()
        {
            NativeInput.Input Key(ushort key, bool up = false) =>
                new() { Type = 1, Key = key, Flags = up ? 2u : 0 };
            long prior = generation;
            if (hostClosed || closed || shortcut.Current != new Shortcut(7, 120) ||
                !NativeInput.Send(testWindow, [Key(17), Key(18), Key(16), Key(120),
                    Key(120, true), Key(16, true), Key(18, true), Key(17, true)]))
                throw new InvalidOperationException("test editor not foreground or keys busy");
            await Until(() => generation != prior && !starting, "WM_HOTKEY");
        }

        try
        {
            host.Activate();
            await Until(() => NativeInput.GetForegroundWindow() == testWindow, "test focus", 10000);
            await Until(() => box.IsLoaded, "editor load");
            await Task.Delay(600);
            Assert(box.Focus(FocusState.Programmatic), "editor focus");
            await Task.Delay(200);
            box.Select(box.Text.Length, 0);
            await Task.Delay(250);
            Assert(box.SelectionLength == 0 && box.FocusState != FocusState.Unfocused, "caret without selection");
            Assert(shortcut.Change(new(7, 120)) == null, "register Ctrl Alt Shift F9");
            using (var competing = new GlobalShortcut(testWindow))
            {
                Assert(competing.Change(new(7, 119)) == null && shortcut.Change(new(7, 119)) != null &&
                    shortcut.Current == new Shortcut(7, 120), "conflict retains active chord");
            }
            await Press();
            if (target == null) throw new InvalidOperationException(InputStatus.Text);
            Assert(true, "background hotkey activated with focused edit control");
            if (marker != null)
            {
                Console.WriteLine("READY");
                await Until(() => box.Text.Contains(marker, StringComparison.OrdinalIgnoreCase), "live marker", 20000);
                await Press();
                Assert(target == null && box.Text.StartsWith("原文") && !box.Text.Contains('\r') &&
                    !box.Text.Contains('\n'), "live captions entered editor without submitting");
            }
            else
            {
                sample += "明天三";
                await Task.Delay(350);
                sample = "旧句。请问明天四点？";
                await Until(() => box.Text == "原文明天四点？", "corrected suffix");
                Assert(target != null, "mid-sentence Unicode suffix without old text");
                sample += "取消";
                await Task.Delay(320);
                await Press();
                sample += "停用期间";
                await Task.Delay(950);
                Assert(target == null && box.Text == "原文明天四点？", "stop cancels pending text");
                await Press();
                sample += "Next";
                await Until(() => box.Text == "原文明天四点？Next", "resume");
                Assert(target != null, "restart skips disabled interval");
                sample += "不要写入";
                other.Focus(FocusState.Programmatic);
                await Until(() => target == null, "focus loss");
                await Task.Delay(800);
                Assert(other.Text.Length == 0 && box.Text == "原文明天四点？Next", "same-window focus loss");
                foreach (Control control in new Control[] { readOnly, password, box })
                {
                    if (!control.Focus(FocusState.Programmatic)) throw new InvalidOperationException("test control focus");
                    if (control == box) box.Select(0, 1);
                    await Task.Delay(180);
                    await Press();
                    Assert(target == null, control == box ? "reject active selection" :
                        control == password ? "reject password" : "reject read-only");
                }
            }
            Environment.ExitCode = 0;
        }
        catch (Exception ex) { Console.WriteLine($"FAIL {ex.GetType().Name}: {ex.Message}"); }
        finally
        {
            timer.Stop();
            StopTyping();
            shortcut.Change(null);
            for (int i = 0; busy && i < 60; i++) await Task.Delay(50);
            if (!hostClosed)
            {
                // Release edit focus and UIA providers while the native XAML
                // controls are still alive. This is specific to in-process tests.
                box.Select(0, 0);
                done.IsTabStop = true;
                done.Focus(FocusState.Programmatic);
                await Task.Delay(300);
                await Task.Run(() =>
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                });
                if (!hostClosed) host.Close();
            }
            await Task.Delay(350);
            if (!closed) Close();
        }
    }
}
