using System.Text.Json;

namespace Lukup.Providers;

/// <summary>
/// Turns a failed HTTP response into an exception that says what went wrong.
///
/// HttpResponseMessage.EnsureSuccessStatusCode throws a message containing only
/// the status code, so a wrong model name (404), an invalid key (401), and an
/// exhausted quota (429) are indistinguishable to the caller — and every vendor
/// puts the actual explanation in the response body, which that method discards.
/// </summary>
public static class ProviderHttp
{
    /// <summary>
    /// One HttpClient for the whole process.
    ///
    /// A provider instance is created per query (and per follow-up), so a
    /// per-instance client meant a new socket pool per query, none of them ever
    /// disposed — the textbook way to exhaust socket handles in a long-running
    /// process. Headers that vary by provider are set per request instead of on
    /// DefaultRequestHeaders, which is what makes sharing safe.
    /// </summary>
    public static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(180)
    };

    /// <summary>
    /// Appended when a provider reports it stopped because it hit the token
    /// limit. Silent truncation is the worst outcome here — the answer just ends
    /// mid-sentence and looks like the model being poor rather than a budget
    /// being exhausted. Written as markdown italics so it renders as a note
    /// rather than as part of the answer.
    /// </summary>
    public const string TruncationNotice = "\n\n*(cut off at the token limit)*";

    public static async Task EnsureSuccessWithDetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;

        var body = string.Empty;
        try
        {
            body = await response.Content.ReadAsStringAsync(ct);
        }
        catch
        {
            // Body unreadable; fall back to the status line alone.
        }

        throw new HttpRequestException(
            $"{(int)response.StatusCode} {response.ReasonPhrase}: {ExtractMessage(body)}",
            inner: null,
            statusCode: response.StatusCode);
    }

    /// <summary>
    /// Digs the human-readable message out of a vendor error payload. All three
    /// cloud providers nest it differently, so each shape is tried before giving
    /// up and returning the raw body.
    /// </summary>
    private static string ExtractMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "no details returned";

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            // OpenAI and Gemini: { "error": { "message": "..." } }
            if (root.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.Object
                    && error.TryGetProperty("message", out var msg))
                    return msg.GetString() ?? body;
                if (error.ValueKind == JsonValueKind.String)
                    return error.GetString() ?? body;
            }

            // Anthropic: { "type": "error", "error": { "message": "..." } }
            // (covered above), and Ollama: { "error": "..." } (also covered).
        }
        catch (JsonException)
        {
            // Not JSON — an HTML error page from a proxy, most likely.
        }

        return body.Length > 300 ? body[..300] + "…" : body;
    }
}
