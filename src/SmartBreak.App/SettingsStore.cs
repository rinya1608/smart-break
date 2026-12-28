using System;
using System.IO;
using System.Text.Json;
using SmartBreak.Core;

namespace SmartBreak.App;

internal static class SettingsStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartBreak", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, IgnoreReadOnlyProperties = true };

    internal static BreakSettings Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<BreakSettings>(File.ReadAllText(FilePath), Options);
            if (saved is { IsValid: true })
            {
                return saved with { Language = AppText.NormalizeLanguage(saved.Language) };
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Defaults still let the tray app start if settings are missing or unreadable.
        }

        return new BreakSettings();
    }

    internal static void Save(BreakSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
