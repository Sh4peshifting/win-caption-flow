using System.ComponentModel;
using System.Globalization;

namespace WinCaptionFlow;

public sealed class CaptionRow(long id, DateTime observed, string text) : INotifyPropertyChanged
{
    public long Id { get; } = id;
    public string Timestamp { get; } = observed.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    public string Text { get; private set; } = text;
    public string CopyLabel => $"复制第 {Id} 段字幕";
    public event PropertyChangedEventHandler? PropertyChanged;

    internal void Revise(string value)
    {
        if (Text == value) return;
        Text = value;
        PropertyChanged?.Invoke(this, new(nameof(Text)));
    }

    public static string Format(IEnumerable<CaptionRow> selected) =>
        string.Join("\r\n", selected.Distinct().OrderBy(row => row.Id).Select(row => row.Text));
}
