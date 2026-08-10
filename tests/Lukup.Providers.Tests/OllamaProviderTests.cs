using Xunit;

namespace Lukup.Providers.Tests;

// TODO (priority item from README #6/streaming parsing risk): feed a canned
// multi-line NDJSON response through OllamaProvider's parsing path and assert
// the yielded chunks match. Needs OllamaProvider's HttpClient to accept an
// injected HttpMessageHandler (currently constructs its own internally) —
// small refactor required before this is testable. Placeholder only for now.
public class OllamaProviderTests
{
    [Fact(Skip = "Requires HttpMessageHandler injection refactor — see comment above")]
    public void ParsesStreamedChunks()
    {
    }
}
