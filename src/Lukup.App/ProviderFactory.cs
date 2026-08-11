using Lukup.Core;
using Lukup.Providers;

namespace Lukup.App;

/// <summary>
/// Lives in the App project, not Lukup.Providers, deliberately: it's the only
/// place that needs both settings/secure-storage (Lukup.Core) and the provider
/// implementations. Keeping it here lets Lukup.Providers stay plain net8.0 with
/// no project references, free of Core's Windows-only TFM.
/// </summary>
public static class ProviderFactory
{
    /// <summary>
    /// Providers with a working implementation. The settings UI lists only
    /// these. Add to this list in the same commit that adds the provider class.
    /// </summary>
    public static readonly ProviderKind[] Implemented =
    {
        ProviderKind.Ollama,
        ProviderKind.Claude,
        ProviderKind.OpenAI,
        ProviderKind.Gemini,
    };

    public static ILLMProvider Create(AppSettings settings)
    {
        var kind = settings.SelectedProvider;
        var info = ProviderCatalog.Get(kind);
        var model = settings.GetModel(kind);

        if (info.RequiresApiKey)
        {
            var key = SecureStorage.GetKey(info.KeyName);
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException(
                    $"No API key saved for {info.DisplayName}. Add one in Settings.");

            return kind switch
            {
                ProviderKind.Claude => new ClaudeProvider(key, model),
                ProviderKind.OpenAI => new OpenAIProvider(key, model, settings.OpenAIBaseUrl),
                ProviderKind.Gemini => new GeminiProvider(key, model),
                _ => throw new NotSupportedException($"Provider {kind} is not implemented.")
            };
        }

        return kind switch
        {
            ProviderKind.Ollama => new OllamaProvider(settings.OllamaBaseUrl, model, settings.OllamaKeepAlive),
            _ => throw new NotSupportedException($"Provider {kind} is not implemented.")
        };
    }
}
