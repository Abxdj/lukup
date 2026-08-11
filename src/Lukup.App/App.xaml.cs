using System.Windows;
using System.Windows.Input;
using Lukup.App.Settings;
using Lukup.Core;

namespace Lukup.App;

/// <summary>
/// Background/tray host. No window is shown at startup; the tray icon is the
/// only persistent UI. ShutdownMode is OnExplicitShutdown (see App.xaml) so the
/// repeated create/destroy of overlay and popup windows never ends the process —
/// only the tray's Quit does.
/// </summary>
public partial class App : Application
{
    private HotkeyListener? _hotkeyListener;
    private MainOrchestrator? _orchestrator;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private AppSettings _settings = new();

    // Held for the process lifetime; releasing it is what lets the next launch
    // start. Must be a field, not a local — a garbage-collected Mutex releases
    // its handle and the guard silently stops working.
    private static Mutex? _singleInstanceMutex;
    private static bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A startup-registered tray app is easy to launch twice — once by
        // Windows at sign-in, once by hand. Two instances means two tray icons
        // and a second hotkey registration that fails, which looks like the
        // hotkey being broken rather than a duplicate process.
        _singleInstanceMutex = new Mutex(initiallyOwned: true, "Lukup.SingleInstance", out bool isFirst);
        _ownsMutex = isFirst;
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        _settings = AppSettings.Load();
        ThemeManager.Apply(_settings.Theme);

        _orchestrator = new MainOrchestrator(_settings);
        // Failures that happen before any popup exists (e.g. a cloud provider
        // selected with no API key) have nowhere on-screen to report; route
        // them to a tray balloon so they aren't silent.
        _orchestrator.ErrorReported += message => _tray?.Notify("Lukup", message);

        _hotkeyListener = new HotkeyListener(_settings.HotkeyModifiers, HotkeyListener.ParseKey(_settings.HotkeyKey));
        _hotkeyListener.HotkeyPressed += (_, _) => _orchestrator.OnHotkeyTriggered();

        _tray = new TrayIcon(HotkeyListener.Describe(_settings.HotkeyModifiers, _settings.HotkeyKey));
        _tray.CaptureRequested += () => _orchestrator.OnHotkeyTriggered();
        _tray.SettingsRequested += ShowSettings;
        _tray.QuitRequested += Shutdown;

        try
        {
            _hotkeyListener.Start();
        }
        catch (InvalidOperationException ex)
        {
            // A taken hotkey is recoverable: the tray icon still works, and the
            // user can pick a different combination in settings. Starting
            // without a hotkey beats refusing to start.
            _tray.Notify("Lukup", $"{ex.Message} Use the tray icon, or pick another combination in Settings.");
        }
    }

    private void ShowSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings);
        _settingsWindow.Saved += OnSettingsSaved;
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void OnSettingsSaved(AppSettings settings)
    {
        ThemeManager.Apply(settings.Theme);

        if (_hotkeyListener != null &&
            !_hotkeyListener.Rebind(settings.HotkeyModifiers, HotkeyListener.ParseKey(settings.HotkeyKey)))
        {
            _tray?.Notify("Lukup",
                $"{HotkeyListener.Describe(settings.HotkeyModifiers, settings.HotkeyKey)} is already in use. Keeping the previous hotkey.");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeyListener?.Stop();
        _tray?.Dispose();

        // Only the owning instance may release; calling this from the duplicate
        // instance's shutdown path throws ApplicationException.
        if (_ownsMutex) _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();

        base.OnExit(e);
    }
}
