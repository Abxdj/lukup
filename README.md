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

No window appears on launch — Lukup lives in the system tray. Right-click the
tray icon for Capture, Settings, and Quit; double-click it to capture.

### Building a standalone executable

```bash
dotnet publish src/Lukup.App -p:PublishProfile=win-x64
```

Produces a single `Lukup.exe` in
`src/Lukup.App/bin/Release/publish/win-x64/`, requiring the
[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) on
the target machine. For a fully standalone build, set `SelfContained` to `true`
in `Properties/PublishProfiles/win-x64.pubxml`.

"Start Lukup when I sign in" in Settings registers the executable under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. It's disabled when
running via `dotnet run`, because the process path in that case is `dotnet.exe`
and registering it would be meaningless. Windows' own Startup Apps settings can
turn it off independently.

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
| `SelectedProvider` | `Ollama`, `Claude`, `OpenAI`, `Gemini` | `Ollama` |
| `Models` | model per provider, e.g. `{"Gemini":"gemini-3.6-flash"}` | catalog defaults |
| `OllamaKeepAlive` | how long the local model stays in VRAM | `3m` |
| `OpenAIBaseUrl` | any Chat Completions-compatible endpoint | `https://api.openai.com` |
| `SelectionShape` | `Lasso`, `Rectangle`, `Ellipse` | `Lasso` |
| `Theme` | `System`, `Light`, `Dark` | `System` |
| `HotkeyModifiers` | Win32 modifier flags (Ctrl 2, Alt 1, Shift 4, Win 8) | `3` |
| `HotkeyKey` | key name, e.g. `S`, `F2` | `S` |

Cloud API keys are encrypted with Windows DPAPI, scoped to your user account,
and stored outside the settings file — never in plaintext, never in the repo:

```csharp
SecureStorage.SetKey("claude", "sk-ant-...");
```

## Providers

| Provider | Default model | Key needed |
| --- | --- | --- |
| Ollama (local) | `qwen2.5vl:3b` | no |
| Claude | `claude-haiku-4-5` | yes |
| OpenAI | `gpt-5.6-luna` | yes |
| Gemini | `gemini-3.6-flash` | yes |

Cloud providers default to each vendor's fast/cheap tier — Lukup sends one small
screenshot crop and wants an answer in seconds, so a frontier model costs more
and answers slower for no visible gain. The model field is editable, so a name
Lukup has never heard of still works.

`OpenAIBaseUrl` accepts any Chat Completions-compatible endpoint, which makes
OpenRouter, LM Studio, vLLM and similar work through the OpenAI provider without
code changes.

## Roadmap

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
