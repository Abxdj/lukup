using Lukup.Core;
using Lukup.Providers;

namespace Lukup.App;

/// <summary>
/// Lives in the App project, not Lukup.Providers, deliberately.
///
/// This is the only place that knows about BOTH settings/secure-storage
/// (Lukup.Core) and the provider implementations (Lukup.Providers). Keeping
/// it here means Lukup.Providers stays free of any dependency on Core — and
/// therefore free of Core's Windows-only TFM (DPAPI forces net8.0-windows).
/// That keeps the provider library plain net8.0 and unit-testable without
/// dragging in Windows-specific dependencies.
/// </summary>
public static class ProviderFactory
{
    public static ILLMProvider Create(AppSettings settings)
    {
        return settings.SelectedProvider switch
        {
            ProviderKind.Ollama => new OllamaProvider(settings.OllamaBaseUrl, settings.OllamaModel, settings.OllamaKeepAlive),
            ProviderKind.Claude => new ClaudeProvider(SecureStorage.GetKey("claude") ?? throw new InvalidOperationException("No Claude API key stored.")),
            // OpenAIProvider / GeminiProvider: same shape as ClaudeProvider, not
            // scaffolded yet — add once the Ollama + Claude path is verified working
            // end-to-end. No reason to write three untested cloud clients at once.
            _ => throw new NotSupportedException($"Provider {settings.SelectedProvider} not yet implemented.")
        };
    }
}
