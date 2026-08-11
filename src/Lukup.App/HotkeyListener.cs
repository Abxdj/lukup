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

    private uint _modifiers;
    private Key _key;
    private bool _registered;
    private HwndSource? _source;
    private Window? _messageWindow;

    public event EventHandler? HotkeyPressed;

    public HotkeyListener(uint modifiers, Key key)
    {
        _modifiers = modifiers;
        _key = key;
    }

    /// <summary>
    /// Swaps the registered combination in place. Unregisters the old one first —
    /// RegisterHotKey does not replace an existing binding for the same id, so
    /// skipping the unregister leaks the previous hotkey for the process lifetime.
    /// Returns false and restores the previous binding if the new one is taken.
    /// </summary>
    public bool Rebind(uint modifiers, Key key)
    {
        var previousMods = _modifiers;
        var previousKey = _key;

        if (_messageWindow == null)
        {
            _modifiers = modifiers;
            _key = key;
            return true; // not started yet; Start() will pick these up
        }

        var handle = new WindowInteropHelper(_messageWindow).Handle;
        if (_registered)
        {
            UnregisterHotKey(handle, HOTKEY_ID);
            _registered = false;
        }

        _modifiers = modifiers;
        _key = key;

        if (TryRegister(handle)) return true;

        // Roll back so the app is never left with no working hotkey at all.
        _modifiers = previousMods;
        _key = previousKey;
        TryRegister(handle);
        return false;
    }

    private bool TryRegister(IntPtr handle)
    {
        int vk = KeyInterop.VirtualKeyFromKey(_key);
        _registered = RegisterHotKey(handle, HOTKEY_ID, _modifiers, (uint)vk);
        return _registered;
    }

    /// <summary>
    /// Parses a stored key name back to a Key, falling back to S if the settings
    /// file holds something unrecognised rather than leaving the app with no
    /// usable hotkey.
    /// </summary>
    public static Key ParseKey(string name) =>
        Enum.TryParse<Key>(name, ignoreCase: true, out var k) && k != Key.None ? k : Key.S;

    /// <summary>Human-readable form, e.g. "Ctrl + Alt + S".</summary>
    public static string Describe(uint modifiers, Key key)
    {
        var parts = new List<string>();
        if ((modifiers & MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((modifiers & MOD_ALT) != 0) parts.Add("Alt");
        if ((modifiers & MOD_SHIFT) != 0) parts.Add("Shift");
        if ((modifiers & MOD_WIN) != 0) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join(" + ", parts);
    }

    public static string Describe(uint modifiers, string keyName) =>
        Describe(modifiers, ParseKey(keyName));

    public string Describe() => Describe(_modifiers, _key);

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

        if (!TryRegister(helper.Handle))
        {
            // Most common cause: another app already owns this combo.
            throw new InvalidOperationException(
                $"Couldn't register {Describe()}. Another application may already use it.");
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
            if (_registered) UnregisterHotKey(helper.Handle, HOTKEY_ID);
            _registered = false;
            _source?.RemoveHook(WndProc);
            _messageWindow.Close();
        }
    }

    public void Dispose() => Stop();
}
