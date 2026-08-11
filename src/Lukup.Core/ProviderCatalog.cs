namespace Lukup.Core;

/// <summary>
/// Everything the UI and factory need to know about a provider, as data rather
/// than scattered constants.
///
/// Model names change often — every entry here has already been wrong once
/// during development. Keeping them in one place, and letting the user type a
/// model the app has never heard of, means a new release isn't required every
/// time a vendor renames something.
/// </summary>
/// <param name="DisplayName">Shown in the settings dropdown.</param>
/// <param name="DefaultModel">Used when the user hasn't chosen one.</param>
/// <param name="SuggestedModels">Offered as a dropdown, but the field stays editable.</param>
/// <param name="RequiresApiKey">False only for local providers.</param>
/// <param name="KeyName">Identifier under which the key is stored by SecureStorage.</param>
/// <param name="KeyUrl">Where a user goes to obtain a key.</param>
/// <param name="Notes">One line shown under the provider dropdown.</param>
public sealed record ProviderInfo(
    string DisplayName,
    string DefaultModel,
    string[] SuggestedModels,
    bool RequiresApiKey,
    string KeyName,
    string? KeyUrl,
    string Notes);

public static class ProviderCatalog
{
    public static ProviderInfo Get(ProviderKind kind) => kind switch
    {
        ProviderKind.Ollama => new ProviderInfo(
            "Ollama (local)",
            "qwen2.5vl:3b",
            new[] { "qwen2.5vl:3b", "qwen2.5vl:7b", "moondream" },
            RequiresApiKey: false,
            KeyName: "",
            KeyUrl: "https://ollama.com/download",
            Notes: "Runs on your machine. Nothing leaves your computer."),

        // Cheap/fast tiers are the defaults across all three cloud providers.
        // Lukup sends one small screenshot crop and wants an answer in seconds;
        // a frontier model costs more and answers slower for no visible gain on
        // "what is this on my screen".
        ProviderKind.Claude => new ProviderInfo(
            "Claude",
            "claude-haiku-4-5",
            new[] { "claude-haiku-4-5", "claude-sonnet-5", "claude-opus-5" },
            RequiresApiKey: true,
            KeyName: "claude",
            KeyUrl: "https://console.anthropic.com/settings/keys",
            Notes: "Selections are uploaded to Anthropic."),

        ProviderKind.OpenAI => new ProviderInfo(
            "OpenAI",
            "gpt-5.6-luna",
            new[] { "gpt-5.6-luna", "gpt-5.6-terra", "gpt-5.6-sol" },
            RequiresApiKey: true,
            KeyName: "openai",
            KeyUrl: "https://platform.openai.com/api-keys",
            Notes: "Selections are uploaded to OpenAI."),

        ProviderKind.Gemini => new ProviderInfo(
            "Gemini",
            "gemini-3.6-flash",
            new[] { "gemini-3.6-flash", "gemini-3.5-flash" },
            RequiresApiKey: true,
            KeyName: "gemini",
            KeyUrl: "https://aistudio.google.com/apikey",
            Notes: "Selections are uploaded to Google."),

        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
