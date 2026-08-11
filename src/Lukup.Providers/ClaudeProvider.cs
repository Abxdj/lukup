using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Lukup.Providers;

/// <summary>
/// Cloud provider — only invoked when the user explicitly selects it in settings.
/// API key pulled from SecureStorage (DPAPI-encrypted), never hardcoded or logged.
/// </summary>
public sealed class ClaudeProvider : ILLMProvider
{
    public string DisplayName => "Claude (cloud)";

    private readonly string _apiKey;
    private readonly string _model;

    public ClaudeProvider(string apiKey, string model)
    {
        _apiKey = apiKey;
        _model = model;
    }

    public async IAsyncEnumerable<string> AnalyzeImageStreamingAsync(
        byte[] imageBytes, string? userPrompt,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var prompt = string.IsNullOrWhiteSpace(userPrompt)
            ? "Briefly explain or answer what is shown in this image. Be concise."
            : userPrompt;

        var body = new
        {
            model = _model,
            max_tokens = 4096,
            stream = true,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "image", source = new { type = "base64", media_type = "image/png", data = Convert.ToBase64String(imageBytes) } },
                        new { type = "text", text = prompt }
                    }
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = JsonContent.Create(body)
        };
        // Per request, not on the shared client — see OpenAIProvider.
        request.Headers.Add("x-api-key", _apiKey);
        request.Headers.Add("anthropic-version", "2023-06-01");

        using var response = await ProviderHttp.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await ProviderHttp.EnsureSuccessWithDetailAsync(response, ct);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        // SSE stream: lines prefixed "data: {...}". We only care about
        // content_block_delta events carrying text deltas.
        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data: ")) continue;

            var json = line["data: ".Length..];
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("type", out var type) && type.GetString() == "content_block_delta"
                && root.TryGetProperty("delta", out var delta)
                && delta.TryGetProperty("text", out var text))
            {
                yield return text.GetString() ?? string.Empty;
            }
        }
    }
}
