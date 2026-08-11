using System.Net.Http.Json;
using System.Text.Json;

namespace Lukup.Providers;

/// <summary>
/// Google Gemini vision provider.
///
/// Differs from the other two in three ways worth knowing: the API key goes in
/// the query string rather than a header, images are an inlineData blob rather
/// than a typed content block, and streaming needs an explicit alt=sse — without
/// it streamGenerateContent returns a JSON array that only completes at the end,
/// which would defeat the streaming UI entirely.
/// </summary>
public sealed class GeminiProvider : ILLMProvider
{
    public string DisplayName => "Gemini";

    private readonly string _model;
    private readonly string _apiKey;

    public GeminiProvider(string apiKey, string model)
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
            contents = new object[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { inline_data = new { mime_type = "image/png", data = Convert.ToBase64String(imageBytes) } }
                    }
                }
            },
            // 4096, not 1024. Gemini 3.x models reason internally before
            // answering and those thinking tokens count against this budget, so
            // a limit that looks generous for an 80-word answer was being spent
            // on reasoning and truncating the reply mid-sentence.
            generationConfig = new { maxOutputTokens = 4096 }
        };

        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:streamGenerateContent?alt=sse&key={_apiKey}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body)
        };

        using var response = await ProviderHttp.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await ProviderHttp.EnsureSuccessWithDetailAsync(response, ct);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data: ")) continue;

            string? text = null;
            bool truncated = false;
            try
            {
                using var doc = JsonDocument.Parse(line["data: ".Length..]);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates)
                    && candidates.GetArrayLength() > 0)
                {
                    var candidate = candidates[0];

                    if (candidate.TryGetProperty("content", out var content)
                        && content.TryGetProperty("parts", out var parts)
                        && parts.GetArrayLength() > 0
                        && parts[0].TryGetProperty("text", out var t))
                    {
                        text = t.GetString();
                    }

                    if (candidate.TryGetProperty("finishReason", out var reason)
                        && reason.GetString() == "MAX_TOKENS")
                    {
                        truncated = true;
                    }
                }
            }
            catch (JsonException)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(text)) yield return text;
            if (truncated) yield return ProviderHttp.TruncationNotice;
        }
    }
}
