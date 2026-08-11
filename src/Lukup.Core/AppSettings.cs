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

    /// <summary>
    /// Hotkey modifiers as raw Win32 flags (MOD_CONTROL 0x2 | MOD_ALT 0x1 = 3),
    /// and the key as its NAME rather than its numeric value.
    ///
    /// The name matters. This was previously an int, defaulted to 51 on the
    /// assumption that it was Key.S — but WPF's Key enum starts letters at A=44,
    /// so 51 is Key.H, and the app silently registered the wrong hotkey. A
    /// numeric key code is unverifiable by eye both here and in settings.json;
    /// a name is not. Lukup.Core deliberately has no WPF reference, so the
    /// string is parsed back to a Key in Lukup.App where that type is available.
    /// </summary>
    public uint HotkeyModifiers { get; set; } = 3;
    public string HotkeyKey { get; set; } = "S";

    public string OllamaBaseUrl { get; set; } = "http://localhost:11434";
    public string OllamaKeepAlive { get; set; } = "3m";

    /// <summary>
    /// Base URL for the OpenAI provider. Exposed because the Chat Completions
    /// shape is a de-facto standard — pointing this at OpenRouter, LM Studio,
    /// or any other compatible endpoint makes those work with no code change.
    /// </summary>
    public string OpenAIBaseUrl { get; set; } = "https://api.openai.com";

    /// <summary>
    /// Chosen model per provider, keyed by provider name. A single shared model
    /// field can't work once several providers exist — switching from Ollama to
    /// Gemini would carry "qwen2.5vl:3b" across and fail. Unset entries fall
    /// back to the catalog default.
    /// </summary>
    public Dictionary<string, string> Models { get; set; } = new();

    public string GetModel(ProviderKind kind) =>
        Models.TryGetValue(kind.ToString(), out var m) && !string.IsNullOrWhiteSpace(m)
            ? m
            : ProviderCatalog.Get(kind).DefaultModel;

    public void SetModel(ProviderKind kind, string model) =>
        Models[kind.ToString()] = model;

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
