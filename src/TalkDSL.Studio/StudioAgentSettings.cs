using System.Runtime.InteropServices;
using System.Text.Json;

namespace TalkDSL.Studio;

/// <summary>The Studio user's own model key. Stored only on this machine, never in the app project.</summary>
public sealed class StudioAgentSettings
{
    public string Provider { get; set; } = "cursor";
    public string CursorModel { get; set; } = "auto";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gpt-6-luna";
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    public bool HasKey => !string.IsNullOrWhiteSpace(ApiKey);
    public bool UseCursor => !string.Equals(Provider, "openai", StringComparison.OrdinalIgnoreCase);

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TalkDSL.Studio",
        "agent.json");

    public static StudioAgentSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new StudioAgentSettings();
            var loaded = JsonSerializer.Deserialize<StudioAgentSettings>(File.ReadAllText(FilePath));
            return loaded ?? new StudioAgentSettings();
        }
        catch
        {
            return new StudioAgentSettings();
        }
    }

    public void Save()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            try { File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
            catch { /* best effort on this filesystem */ }
        }
    }
}
