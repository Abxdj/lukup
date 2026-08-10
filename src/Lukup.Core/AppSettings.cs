using System.Text.Json;

namespace Lukup.Core;

public enum ProviderKind { Ollama, Claude, OpenAI, Gemini }

/// <summary>
/// How the user draws a selection.
///   Lasso     — freehand, follows the cursor exactly
///   Rectangle — drag a box from corner to corner
///   Ellipse   — drag an oval inscribed in the drag box
/// All three produce the same downstream result (a bounding box plus an outline
/// path), so the crop and the tether drawing don't care which was used.
/// </summary>
public enum SelectionShape { Lasso, Rectangle, Ellipse }

/// <summary>System follows the Windows app theme; Light and Dark pin it.</summary>
public enum ThemeMode { System, Light, Dark }

public sealed class AppSettings
{
    public ProviderKind SelectedProvider { get; set; } = ProviderKind.Ollama;

    /// <summary>
    /// Starting shape for a selection. Tab cycles shapes mid-session without
    /// changing this saved default.
    /// </summary>
    public SelectionShape SelectionShape { get; set; } = SelectionShape.Lasso;

    public ThemeMode Theme { get; set; } = ThemeMode.System;

    public string OllamaBaseUrl { get; set; } = "http://localhost:11434";
    /// <summary>
    /// Defaults to the 3B vision model, not 7B, deliberately: qwen2.5vl:7b is
    /// ~6.0GB and the target machine (RTX 3060 laptop) has 6GB VRAM total — no
    /// headroom left for the desktop compositor, so it OOMs or spills to CPU.
    /// qwen2.5vl:3b is ~3.2GB and leaves room to actually use the machine.
    /// Bump to qwen2.5vl:7b only on an 8GB+ GPU.
    /// Note the tag is "qwen2.5vl", NOT "qwen2-vl".
    /// </summary>
    public string OllamaModel { get; set; } = "qwen2.5vl:3b";
    public string OllamaKeepAlive { get; set; } = "3m";

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Lukup", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
        }
        catch
        {
            // Corrupt/unreadable settings file — fall back to defaults rather than crash on startup.
        }
        return new AppSettings();
    }

    public void Save()
    {
        var dir = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
