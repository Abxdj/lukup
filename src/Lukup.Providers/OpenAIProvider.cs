using System.Net.Http.Json;
using System.Text.Json;

namespace Lukup.Providers;

/// <summary>
/// OpenAI-compatible vision provider.
///
/// Uses Chat Completions rather than the Responses API deliberately: the Chat
/// Completions request shape is a de-facto standard implemented by OpenRouter,
/// LM Studio, vLLM, Groq and others, so a configurable base URL turns this one
/// class into support for most of the ecosystem. The Responses API would tie it
/// to OpenAI alone for no benefit at this call's complexity.
/// </summary>
public sealed class OpenAIProvider : ILLMProvider
{
    public string DisplayName => "OpenAI";

    private readonly string _baseUrl;
    private readonly string _apiKey;
    private readonly string _model;

    public OpenAIProvider(string apiKey, string model, string baseUrl = "https://api.openai.com")
    {
        _baseUrl = baseUrl.TrimEnd('/');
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
            stream = true,
            max_completion_tokens = 4096,  // reasoning tokens count against this on newer models
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        // Images go inline as a data URL here, unlike Anthropic's
                        // separate base64 source block.
                        new
                        {
                            type = "image_url",
                            image_url = new { url = $"data:image/png;base64,{Convert.ToBase64String(imageBytes)}" }
                        }
                    }
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v1/chat/completions")
        {
            Content = JsonContent.Create(body)
        };
        // Per request, not on the shared client's DefaultRequestHeaders — that
        // would leak this key into every other provider's calls.
        request.Headers.Add("Authorization", $"Bearer {_apiKey}");

        using var response = await ProviderHttp.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await ProviderHttp.EnsureSuccessWithDetailAsync(response, ct);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data: ")) continue;

            var json = line["data: ".Length..];
            if (json == "[DONE]") yield break;   // OpenAI's explicit terminator

            string? text = null;
            bool truncated = false;
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("choices", out var choices)
                    && choices.GetArrayLength() > 0)
                {
                    if (choices[0].TryGetProperty("delta", out var delta)
                        && delta.TryGetProperty("content", out var content))
                    {
                        text = content.GetString();
                    }

                    if (choices[0].TryGetProperty("finish_reason", out var finish)
                        && finish.GetString() == "length")
                    {
                        truncated = true;
                    }
                }
            }
            catch (JsonException)
            {
                // Keep-alive comments and partial frames appear in some
                // compatible implementations; skipping beats aborting the stream.
                continue;
            }

            if (!string.IsNullOrEmpty(text)) yield return text;
            if (truncated) yield return ProviderHttp.TruncationNotice;
        }
    }
}
