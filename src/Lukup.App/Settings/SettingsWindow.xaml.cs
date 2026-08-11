using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Windows.Documents;
using System.Windows.Input;
using Lukup.Core;

namespace Lukup.App.Settings;

/// <summary>
/// Editor for everything previously only reachable by hand-editing
/// %AppData%\Lukup\settings.json or calling SecureStorage from code.
///
/// The API key box is write-only by design: the stored key is never read back
/// into the UI, only its presence is reported. A settings screen that renders a
/// secret into a control is a secret sitting in process memory and on screen for
/// no benefit — the user already has their key if they need it.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    private uint _pendingModifiers;
    private Key _pendingKey;
    private bool _capturingHotkey;

    /// <summary>Raised after a successful save, so the host can re-register the hotkey and re-apply the theme.</summary>
    public event Action<AppSettings>? Saved;

    public SettingsWindow(AppSettings settings)
    {
        ThemeManager.Apply(settings.Theme);
        InitializeComponent();

        _settings = settings;
        _pendingModifiers = settings.HotkeyModifiers;
        _pendingKey = HotkeyListener.ParseKey(settings.HotkeyKey);

        // Title bar is non-client area; WPF can't style it, so it has to be set
        // through DWM once the handle exists.
        SourceInitialized += (_, _) => WindowChrome.ApplyTitleBarTheme(this, ThemeManager.IsDark);

        PopulateCombos();
        BindCurrentValues();

        ProviderCombo.SelectionChanged += OnProviderChanged;
        GetKeyLink.Click += OnGetKeyLinkClick;
        SaveKeyButton.Click += OnSaveKey;
        HotkeyButton.Click += (_, _) => BeginHotkeyCapture();
        PreviewKeyDown += OnPreviewKeyDown;
        CancelButton.Click += (_, _) => Close();
        SaveButton.Click += OnSave;

        UpdateProviderSections();
    }

    private void PopulateCombos()
    {
        // Only providers that actually have an implementation. Listing OpenAI
        // and Gemini here would let the user select a provider that throws
        // NotSupportedException on the next query — a settings screen should not
        // offer choices that break the app.
        foreach (var p in ProviderFactory.Implemented) ProviderCombo.Items.Add(p);
        foreach (var s in Enum.GetValues<SelectionShape>()) ShapeCombo.Items.Add(s);
        foreach (var t in Enum.GetValues<ThemeMode>()) ThemeCombo.Items.Add(t);
    }

    private void BindCurrentValues()
    {
        ProviderCombo.SelectedItem = _settings.SelectedProvider;
        ShapeCombo.SelectedItem = _settings.SelectionShape;
        ThemeCombo.SelectedItem = _settings.Theme;
        KeepAliveBox.Text = _settings.OllamaKeepAlive;
        UpdateHotkeyLabel();
        BindStartupState();
    }

    /// <summary>
    /// Startup registration only works for a published executable — under
    /// `dotnet run` the process path is dotnet.exe. Rather than let the user
    /// tick a box that silently does nothing, the control is disabled and says
    /// why.
    /// </summary>
    private void BindStartupState()
    {
        if (!StartupManager.IsSupported)
        {
            StartupCheck.IsEnabled = false;
            StartupCheck.IsChecked = false;
            StartupNote.Text = "Available once Lukup is published as an executable. "
                             + "Running via 'dotnet run' can't be registered.";
            return;
        }

        StartupCheck.IsChecked = StartupManager.IsEnabled();
        StartupNote.Text = "You can also turn this off in Windows Settings under Startup Apps.";
    }

    private void OnProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        // Persist the model for the provider being navigated away from, so
        // switching back and forth doesn't discard an edit that was never saved.
        if (e.RemovedItems.Count > 0 && e.RemovedItems[0] is ProviderKind previous)
            StashModel(previous);

        UpdateProviderSections();
    }

    private void StashModel(ProviderKind kind)
    {
        var typed = ModelCombo.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(typed)) _settings.SetModel(kind, typed);
    }

    private void UpdateProviderSections()
    {
        if (ProviderCombo.SelectedItem is not ProviderKind provider) return;

        var info = ProviderCatalog.Get(provider);

        ProviderNotes.Text = info.Notes;

        ModelCombo.Items.Clear();
        foreach (var m in info.SuggestedModels) ModelCombo.Items.Add(m);
        ModelCombo.Text = _settings.GetModel(provider);

        // Keep-alive is an Ollama concept — how long the model stays resident in
        // VRAM. It has no meaning for a hosted API.
        KeepAlivePanel.Visibility = info.RequiresApiKey ? Visibility.Collapsed : Visibility.Visible;
        ApiKeySection.Visibility = info.RequiresApiKey ? Visibility.Visible : Visibility.Collapsed;

        if (info.RequiresApiKey)
        {
            bool hasKey = SecureStorage.GetKey(info.KeyName) != null;
            KeyStatus.Text = hasKey
                ? "A key is stored for this provider. Entering a new one replaces it."
                : "No key stored. Lukup can't reach this provider until you add one.";
        }
    }

    private void OnGetKeyLinkClick(object sender, RoutedEventArgs e)
    {
        if (ProviderCombo.SelectedItem is not ProviderKind provider) return;
        var url = ProviderCatalog.Get(provider).KeyUrl;
        if (string.IsNullOrEmpty(url)) return;

        try
        {
            // UseShellExecute is required to hand a URL to the default browser;
            // without it .NET tries to execute the string as a program.
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            KeyStatus.Text = $"Couldn't open the browser. Visit {url}";
        }
    }

    private void OnSaveKey(object sender, RoutedEventArgs e)
    {
        if (ProviderCombo.SelectedItem is not ProviderKind provider) return;

        var key = ApiKeyBox.Password;
        if (string.IsNullOrWhiteSpace(key))
        {
            KeyStatus.Text = "Enter a key first.";
            return;
        }

        try
        {
            SecureStorage.SetKey(ProviderCatalog.Get(provider).KeyName, key.Trim());
            ApiKeyBox.Clear();
            KeyStatus.Text = "Key saved and encrypted for your Windows account.";
        }
        catch (Exception ex)
        {
            KeyStatus.Text = $"Couldn't save the key: {ex.Message}";
        }
    }

    private void BeginHotkeyCapture()
    {
        _capturingHotkey = true;
        HotkeyButton.Content = "Press a key combination…";
        HotkeyStatus.Text = "Include at least one modifier (Ctrl, Alt, Shift, or Win).";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return; // wait for a non-modifier

        e.Handled = true;

        uint mods = 0;
        var m = Keyboard.Modifiers;
        if (m.HasFlag(ModifierKeys.Control)) mods |= HotkeyListener.MOD_CONTROL;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= HotkeyListener.MOD_ALT;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= HotkeyListener.MOD_SHIFT;
        if (m.HasFlag(ModifierKeys.Windows)) mods |= HotkeyListener.MOD_WIN;

        if (mods == 0)
        {
            // A bare key would fire globally on every keystroke, everywhere.
            HotkeyStatus.Text = "That needs a modifier. Try Ctrl or Alt with it.";
            return;
        }

        _pendingModifiers = mods;
        _pendingKey = key;
        _capturingHotkey = false;
        UpdateHotkeyLabel();
        HotkeyStatus.Text = "Applied when you save.";
    }

    private void UpdateHotkeyLabel() =>
        HotkeyButton.Content = HotkeyListener.Describe(_pendingModifiers, _pendingKey);

    private void OnSave(object sender, RoutedEventArgs e)
    {
        _settings.SelectedProvider = (ProviderKind)ProviderCombo.SelectedItem;
        _settings.SelectionShape = (SelectionShape)ShapeCombo.SelectedItem;
        _settings.Theme = (ThemeMode)ThemeCombo.SelectedItem;
        _settings.HotkeyModifiers = _pendingModifiers;
        _settings.HotkeyKey = _pendingKey.ToString();

        StashModel(_settings.SelectedProvider);
        if (!string.IsNullOrWhiteSpace(KeepAliveBox.Text))
            _settings.OllamaKeepAlive = KeepAliveBox.Text.Trim();

        if (StartupManager.IsSupported)
        {
            bool wantStartup = StartupCheck.IsChecked == true;
            if (wantStartup != StartupManager.IsEnabled() && !StartupManager.SetEnabled(wantStartup))
            {
                MessageBox.Show(this,
                    "Couldn't update the startup setting. Everything else was saved.",
                    "Lukup", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        try
        {
            _settings.Save();
            Saved?.Invoke(_settings);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't save settings: {ex.Message}", "Lukup",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
