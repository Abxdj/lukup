using Xunit;

namespace Lukup.Core.Tests;

public class AppSettingsTests
{
    [Fact]
    public void DefaultsAreOllamaLocal()
    {
        var settings = new AppSettings();
        Assert.Equal(ProviderKind.Ollama, settings.SelectedProvider);
        Assert.Equal("http://localhost:11434", settings.OllamaBaseUrl);
    }

    // TODO: test Save()/Load() round-trip against a temp path. AppSettings
    // currently hardcodes %AppData%\Lukup\settings.json — needs the path
    // made injectable/overridable to test this without touching the real
    // user profile.
}
