using System.Windows;
using Lukup.Core;

// UseWindowsForms is enabled (for SystemInformation.VirtualScreen), which puts
// System.Windows.Forms.Application in scope alongside System.Windows.Application.
// Alias to the WPF one explicitly — this is a WPF app.

namespace Lukup.App;

/// <summary>
/// No main window shown at startup — this is a tray/background app.
/// ShutdownMode is set in App.xaml to OnExplicitShutdown so closing the
/// overlay/popup windows doesn't kill the whole process.
/// </summary>
public partial class App : Application
{
    private HotkeyListener? _hotkeyListener;
    private MainOrchestrator? _orchestrator;
    private AppSettings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _settings = AppSettings.Load();
        _orchestrator = new MainOrchestrator(_settings);

        // Ctrl+Alt+S default. Registered as a global hotkey via Win32 RegisterHotKey,
        // not a polling loop — see HotkeyListener.cs for why that matters.
        _hotkeyListener = new HotkeyListener(modifiers: HotkeyListener.MOD_CONTROL | HotkeyListener.MOD_ALT, key: System.Windows.Input.Key.S);
        _hotkeyListener.HotkeyPressed += (_, _) => _orchestrator.OnHotkeyTriggered();
        _hotkeyListener.Start();

        // TODO: tray icon (NotifyIcon) for settings access + quit. Not scaffolded
        // yet — WPF has no built-in tray icon, you'll want System.Windows.Forms.NotifyIcon
        // referenced from this WPF project (works fine, just needs the WinForms ref added).
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeyListener?.Stop();
        base.OnExit(e);
    }
}
