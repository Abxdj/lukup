using System.Net.Http.Json;
using System.Text.Json;

namespace Lukup.Providers;

/// <summary>
/// Talks to a local Ollama instance. Defaults to localhost since inference
/// runs on the same machine (RTX 3060 laptop) as the app itself — no Tailscale
/// hop, no dependency on aizen (which does not have the VRAM for a VLM).
/// Requires a vision-capable model pulled locally, e.g.:
///   ollama pull qwen2.5vl:3b   (~3.2GB — the right default for a 6GB GPU)
///   ollama pull qwen2.5vl:7b   (~6.0GB — needs 8GB+ VRAM to be usable)
///   ollama pull moondream      (fastest, weakest — for quick text-only crops)
/// The tag is "qwen2.5vl", not "qwen2-vl".
/// </summary>
public sealed class OllamaProvider : ILLMProvider
{
    public string DisplayName => "Local (Ollama)";

    private readonly string _baseUrl;
    private readonly string _model;
    private readonly string _keepAlive;

    public OllamaProvider(string baseUrl, string model, string keepAlive)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _model = model;
        _keepAlive = keepAlive;
    }

    public async IAsyncEnumerable<string> AnalyzeImageStreamingAsync(
        byte[] imageBytes, string? userPrompt,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var prompt = string.IsNullOrWhiteSpace(userPrompt)
            ? "Briefly explain or answer what is shown in this image. Be concise."
            : userPrompt;

        var requestBody = new
        {
            model = _model,
            prompt,
            images = new[] { Convert.ToBase64String(imageBytes) },
            stream = true,
            keep_alive = _keepAlive
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/api/generate")
        {
            Content = JsonContent.Create(requestBody)
        };

        using var response = await ProviderHttp.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await ProviderHttp.EnsureSuccessWithDetailAsync(response, ct);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        // Ollama streams newline-delimited JSON objects, each with a "response" chunk.
        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line)) continue;

            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("response", out var chunk))
                yield return chunk.GetString() ?? string.Empty;

            if (doc.RootElement.TryGetProperty("done", out var done) && done.GetBoolean())
                yield break;
        }
    }
}
