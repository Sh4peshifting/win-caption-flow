using System.Text.Json;

namespace WinCaptionFlow;

internal sealed record Shortcut(uint Modifiers, uint Key)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Modifiers is >= 1 and <= 7 && (Modifiers & 3) != 0 &&
        Key is >= 48 and <= 57 or >= 65 and <= 90 or >= 112 and <= 122;

    public override string ToString() =>
        ((Modifiers & 2) != 0 ? "Ctrl + " : "") + ((Modifiers & 1) != 0 ? "Alt + " : "") +
        ((Modifiers & 4) != 0 ? "Shift + " : "") + (Key >= 112 ? $"F{Key - 111}" : ((char)Key).ToString());
}

internal sealed class Settings(string file)
{
    public static Settings Portable() =>
        new(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "settings.json"));

    public Shortcut? Binding { get; private set; }
    private bool invalid;
    private const string FileError = "无法读写 settings.json。请将程序放入可写目录。";
    private const string Invalid = "配置已损坏或版本不兼容。请备份后移走 settings.json 并重启。";

    public string? Initialize()
    {
        try
        {
            if (!File.Exists(file))
            {
                using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
                stream.Write("""{"schemaVersion":1,"hotkey":null}"""u8);
                return null;
            }

            using var json = JsonDocument.Parse(File.ReadAllBytes(file));
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("schemaVersion", out var version) &&
                version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var v) && v == 1)
            {
                if (!root.TryGetProperty("hotkey", out var key) || key.ValueKind == JsonValueKind.Null)
                    return null;
                if (key.Deserialize<Shortcut>() is { Valid: true } saved)
                {
                    Binding = saved;
                    return null;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FileError;
        }
        catch (JsonException) { }

        invalid = true;
        return Invalid;
    }

    public string? Save(Shortcut? binding)
    {
        if (invalid) return Invalid;
        if (binding is { Valid: false }) return "请选择有效的组合键。";
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, hotkey = binding }));
            File.Move(temp, file, overwrite: true);
            Binding = binding;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return FileError;
        }
    }
}
