# Lukup

Circle-to-search for Windows. Press a hotkey, the screen freezes, circle
anything, and a vision model answers about it in a popup tethered to what you
circled. Runs against a local model by default; cloud providers are opt-in.

![platform](https://img.shields.io/badge/platform-Windows%2010%2F11-blue)
![dotnet](https://img.shields.io/badge/.NET-8.0-512BD4)

## How it works

1. **Ctrl+Alt+S** freezes every monitor behind a dimmed overlay.
2. Draw a selection — freehand lasso, rectangle, or ellipse (**Tab** cycles).
3. The freeze lifts. Your stroke stays drawn over the live desktop, connected
   by a leader line to a popup containing the streamed answer.
4. Ask a follow-up in the popup to re-query the same region. **Esc** or a click
   outside dismisses everything.

## Requirements

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download) with the Windows desktop workload
- For local inference: [Ollama](https://ollama.com) with a vision model

```bash
ollama pull qwen2.5vl:3b
```

The 3B model (~3.2 GB) is the default because it fits comfortably on a 6 GB GPU
with room left for the desktop compositor. On 8 GB or more, `qwen2.5vl:7b`
(~6.0 GB) is a straight upgrade — change `OllamaModel` in settings.

## Running

```bash
dotnet build Lukup.sln
dotnet run --project src/Lukup.App
```

Nothing appears on launch: it's a background process that waits for the hotkey.

## Architecture

```
Lukup/
├── src/
│   ├── Lukup.App/          WPF host — overlay, popup, orchestration
│   │   ├── Overlay/        screen capture, monitor geometry, selection
│   │   └── Popup/          result card, tether, markdown rendering
│   ├── Lukup.Providers/    ILLMProvider + backends (plain net8.0)
│   └── Lukup.Core/         settings + DPAPI key storage (net8.0-windows)
└── tests/
```

**`Lukup.Providers` has no project references at all.** Provider logic is HTTP
calls and stream parsing — no UI, no Windows-only dependency — so it targets
plain `net8.0` and stays usable outside the WPF app. The wiring that does need
both settings and providers, `ProviderFactory`, lives in `Lukup.App` instead.
`Lukup.Core` targets `net8.0-windows` because DPAPI is Windows-only.

Adding a provider means one class implementing `ILLMProvider` and one line in
`ProviderFactory`.

### Multi-monitor and DPI

Correct capture across monitors with different scale factors needs three things
together; omitting any one produces a stretched, misaligned screenshot:

- **PerMonitorV2 DPI awareness** declared in `app.manifest`. Without it Windows
  virtualizes coordinates process-wide and every measurement is wrong.
- **Monitor geometry via P/Invoke** (`MonitorEnumerator`), not
  `SystemInformation.VirtualScreen`, which reports in the primary monitor's
  scaled coordinate space.
- **One overlay window per monitor.** A WPF window has a single DPI context, so
  a window spanning a 100% and a 150% display is necessarily wrong on one of
  them regardless of coordinate math.

Physical pixels and DIPs are converted in exactly one place per window, and
`Point`/`Rectangle` are aliased per file so the distinction stays visible.

## Configuration

Settings live in `%AppData%\Lukup\settings.json`:

| Key | Values | Default |
| --- | --- | --- |
| `SelectedProvider` | `Ollama`, `Claude` | `Ollama` |
| `OllamaModel` | any Ollama vision tag | `qwen2.5vl:3b` |
| `OllamaKeepAlive` | duration | `3m` |
| `SelectionShape` | `Lasso`, `Rectangle`, `Ellipse` | `Lasso` |
| `Theme` | `System`, `Light`, `Dark` | `System` |

Cloud API keys are encrypted with Windows DPAPI, scoped to your user account,
and stored outside the settings file — never in plaintext, never in the repo:

```csharp
SecureStorage.SetKey("claude", "sk-ant-...");
```

## Roadmap

- [ ] Tray icon and settings UI — configuration currently means editing JSON
- [ ] Published executable and startup registration
- [ ] OpenAI and Gemini providers
- [ ] OCR-first path for text-only selections, to skip VLM latency
- [ ] `HttpMessageHandler` injection in `OllamaProvider` so stream parsing is testable
- [ ] Shape-aware cropping — selections crop to the bounding box, so an ellipse
      and a rectangle around the same region currently send an identical image

### Known limitation

A selection dragged *across* the boundary between two monitors with different
scale factors converts points past the boundary using the originating monitor's
scale, so the bounding box can be slightly off. Selections within one display
are unaffected.

## License

MIT