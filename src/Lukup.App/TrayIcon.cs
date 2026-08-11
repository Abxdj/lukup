using System.Windows.Forms;
using Drawing = System.Drawing;

namespace Lukup.App;

/// <summary>
/// The tray icon is this app's only persistent UI. Everything else — the
/// overlay, the popup — is transient, so without this there is no way to reach
/// settings or quit short of killing the process.
///
/// Uses WinForms NotifyIcon because WPF has no tray equivalent. This is the
/// remaining justification for UseWindowsForms in the csproj; see GlobalUsings.cs
/// for the type-ambiguity cost that carries.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;

    public event Action? CaptureRequested;
    public event Action? SettingsRequested;
    public event Action? QuitRequested;

    public TrayIcon(string hotkeyDescription)
    {
        var menu = new ContextMenuStrip();

        var capture = new ToolStripMenuItem($"Capture  ({hotkeyDescription})");
        capture.Click += (_, _) => CaptureRequested?.Invoke();

        var settings = new ToolStripMenuItem("Settings…");
        settings.Click += (_, _) => SettingsRequested?.Invoke();

        var quit = new ToolStripMenuItem("Quit Lukup");
        quit.Click += (_, _) => QuitRequested?.Invoke();

        menu.Items.Add(capture);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(settings);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(quit);

        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Lukup",           // tooltip; Windows truncates past 63 chars
            Visible = true,
            ContextMenuStrip = menu
        };

        // Double-click is the conventional "do the main thing" gesture for a
        // tray app, and costs nothing to support alongside the hotkey.
        _icon.DoubleClick += (_, _) => CaptureRequested?.Invoke();
    }

    /// <summary>
    /// Pulls the icon out of the executable itself rather than shipping a
    /// separate file next to it, so a published single-file build has nothing
    /// extra to lose.
    /// </summary>
    private static Drawing.Icon LoadIcon()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (exePath != null)
            {
                var extracted = Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null) return extracted;
            }
        }
        catch
        {
            // Fall through to the system default rather than failing startup
            // over an icon.
        }
        return Drawing.SystemIcons.Application;
    }

    /// <summary>Shows a transient balloon. Used for errors that occur with no popup on screen.</summary>
    public void Notify(string title, string message)
    {
        _icon.BalloonTipTitle = title;
        _icon.BalloonTipText = message;
        _icon.ShowBalloonTip(4000);
    }

    public void Dispose()
    {
        // Explicit Visible=false matters: without it the icon can linger in the
        // tray as a ghost until the user hovers over it.
        _icon.Visible = false;
        _icon.Dispose();
    }
}
