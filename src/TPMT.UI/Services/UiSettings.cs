using System;
using System.IO;
using System.Text.Json;

namespace TPMT.UI.Services;

public sealed class UiSettings
{
    public bool AutoElevate { get; set; } = true;
    public bool ServicePromptShown { get; set; }
    public string LastMode { get; set; } = "TrustedInstaller";
    public string? LastProgram { get; set; }
    public string? LastBrowseDirectory { get; set; }
    public double WindowWidth { get; set; } = 1220;
    public double WindowHeight { get; set; } = 800;

    private static string PathFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TPMT", "ui-settings.json");

    public static UiSettings Load()
    {
        try
        {
            var file = PathFile;
            if (!File.Exists(file)) return new UiSettings();
            return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(file)) ?? new UiSettings();
        }
        catch
        {
            return new UiSettings();
        }
    }

    public void Save()
    {
        try
        {
            var file = PathFile;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}