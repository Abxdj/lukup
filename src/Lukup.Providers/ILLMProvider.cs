namespace Lukup.Providers;

/// <summary>
/// Every provider (local Ollama, Claude, OpenAI, Gemini, ...) implements this.
/// This is the seam that makes provider choice a user setting instead of a
/// hardcoded decision. Keep it minimal — resist adding provider-specific
/// options here; put those in each provider's own config instead.
/// </summary>
public interface ILLMProvider
{
    string DisplayName { get; }

    /// <param name="imageBytes">PNG bytes of the cropped selection.</param>
    /// <param name="userPrompt">Optional free-text prompt; null/empty means "just tell me what this is / answer what's shown".</param>
    IAsyncEnumerable<string> AnalyzeImageStreamingAsync(
        byte[] imageBytes, string? userPrompt, CancellationToken ct);
}
