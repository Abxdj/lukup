using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Lukup.App;

/// <summary>
/// Registers a system-wide hotkey via the Win32 RegisterHotKey API.
/// Needs a message-only window (HwndSource) to receive WM_HOTKEY.
/// This is the correct approach — do not poll GetAsyncKeyState in a loop,
/// it's wasteful and flaky with modifier combos.
/// </summary>
public sealed class HotkeyListener : IDisposable
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;

    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID = 0x4A3B; // arbitrary unique id

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly uint _modifiers;
    private readonly Key _key;
    private HwndSource? _source;
    private Window? _messageWindow;

    public event EventHandler? HotkeyPressed;

    public HotkeyListener(uint modifiers, Key key)
    {
        _modifiers = modifiers;
        _key = key;
    }

    public void Start()
    {
        // A real (but invisible, zero-size) window is needed to host the
        // HwndSource that receives WM_HOTKEY messages.
        _messageWindow = new Window
        {
            Width = 0,
            Height = 0,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Visibility = Visibility.Hidden
        };
        _messageWindow.Show();

        var helper = new WindowInteropHelper(_messageWindow);
        _source = HwndSource.FromHwnd(helper.Handle);
        _source!.AddHook(WndProc);

        int vk = KeyInterop.VirtualKeyFromKey(_key);
        if (!RegisterHotKey(helper.Handle, HOTKEY_ID, _modifiers, (uint)vk))
        {
            // Most common cause: another app already owns this combo.
            // Surface this to the user via the tray icon / a toast, don't fail silently.
            throw new InvalidOperationException(
                "Failed to register global hotkey. It may already be in use by another application.");
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Stop()
    {
        if (_messageWindow != null)
        {
            var helper = new WindowInteropHelper(_messageWindow);
            UnregisterHotKey(helper.Handle, HOTKEY_ID);
            _source?.RemoveHook(WndProc);
            _messageWindow.Close();
        }
    }

    public void Dispose() => Stop();
}
