using System.Text.Json;

namespace WinCaptionFlow;

internal static class Settings
{
    // The single-file runtime extracts dependencies outside the portable app folder.
    public static string? Initialize()
    {
        var file = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "settings.json");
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
                return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "无法读写 settings.json。请将程序放入可写目录。";
        }
        catch (JsonException) { }

        return "settings.json 已损坏或版本不兼容。已保留原文件并使用默认设置。";
    }
}
