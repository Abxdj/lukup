using System;
using System.Windows.Shapes;

// UseWindowsForms puts System.Windows.Forms in scope via implicit usings, so
// event-arg types collide with their WPF counterparts. Alias to WPF's.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Text;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lukup.App.Overlay;
using Lukup.Core;
using Rectangle = System.Drawing.Rectangle;

namespace Lukup.App.Popup;

/// <summary>
/// The answer card. Positioned in physical pixels (WPF's Left/Top are DIPs and
/// would land wrong on a scaled monitor).
///
/// Dismissal: Esc, or clicking anywhere outside. This window IS activated —
/// unlike the freeze overlay, which deliberately isn't — because the follow-up
/// box needs keyboard focus. That also gives click-outside dismissal for free
/// via Deactivated.
/// </summary>
public partial class ResultPopupWindow : Window
{
    private readonly Rectangle _physicalRect;
    private readonly MonitorInfo _monitor;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _firstChunkArrived;

    // Raw markdown accumulates here; the TextBlock is re-rendered from the whole
    // buffer each chunk. TextBlock.Text can't express bold/italic, which is why
    // answers previously showed literal ** and * characters.
    private readonly StringBuilder _raw = new();

    // Click-outside dismissal is armed only once the window has actually been
    // activated, and only after a short grace period.
    //
    // Without both guards the popup closes itself before it is ever visible:
    // the freeze overlays tear down right before this window is shown, focus
    // returns to whatever app was underneath, and Deactivated fires on a window
    // that never got focus in the first place — so the popup and its tether
    // vanish instantly and nothing appears on screen.
    private bool _dismissArmed;
    private DispatcherTimer? _armTimer;

    /// <summary>Raised when the user submits a follow-up question about the same crop.</summary>
    public event Action<string>? FollowUpRequested;

    public ResultPopupWindow(PopupPlacement.Placement placement, string providerDisplayName,
                             ThemeMode themeMode = ThemeMode.System)
    {
        // Applied before InitializeComponent so the first render already has the
        // right palette — otherwise the popup flashes light before switching.
        ThemeManager.Apply(themeMode);

        InitializeComponent();

        _physicalRect = placement.PhysicalRect;
        _monitor = placement.Monitor;

        ProviderLabel.Text = providerDisplayName;
        FollowUpInput.Text = string.Empty;

        SourceInitialized += (_, _) => PositionPhysically();
        Loaded += (_, _) => { StartDotAnimation(); FollowUpInput.Focus(); };

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        Activated += (_, _) =>
        {
            if (_dismissArmed) return;
            _armTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _armTimer.Tick += (_, _) => { _dismissArmed = true; _armTimer?.Stop(); };
            _armTimer.Start();
        };
        Deactivated += (_, _) => { if (_dismissArmed) Close(); };

        FollowUpInput.KeyDown += OnFollowUpKeyDown;
        FollowUpInput.TextChanged += (_, _) =>
            FollowUpHint.Visibility = string.IsNullOrEmpty(FollowUpInput.Text)
                ? Visibility.Visible : Visibility.Collapsed;

        // Cold start on a local model can run several seconds. Swapping the
        // status line partway through tells the user it's still working, which
        // an unchanging spinner does not.
        _statusTimer.Tick += (_, _) =>
        {
            if (!_firstChunkArrived) LoadingStatus.Text = "Reading";
            _statusTimer.Stop();
        };
        _statusTimer.Start();

        // DispatcherTimers keep a reference to their target and go on ticking
        // after the window is gone unless stopped explicitly.
        Closed += (_, _) =>
        {
            _statusTimer.Stop();
            _armTimer?.Stop();
        };
    }

    private void OnFollowUpKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var text = FollowUpInput.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;

        ResetToLoading();
        FollowUpInput.Text = string.Empty;
        FollowUpRequested?.Invoke(text);
        e.Handled = true;
    }

    private void PositionPhysically()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST,
            _physicalRect.X, _physicalRect.Y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_SHOWWINDOW);
    }

    private void StartDotAnimation()
    {
        AnimateDot(Dot1, 0.0);
        AnimateDot(Dot2, 0.16);
        AnimateDot(Dot3, 0.32);
    }

    private static void AnimateDot(System.Windows.Shapes.Ellipse dot, double delaySeconds)
    {
        var anim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(1.1),
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = TimeSpan.FromSeconds(delaySeconds)
        };
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0.25, KeyTime.FromPercent(0.0)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.3)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0.25, KeyTime.FromPercent(0.6)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0.25, KeyTime.FromPercent(1.0)));
        dot.BeginAnimation(OpacityProperty, anim);
    }

    public void AppendText(string chunk)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_firstChunkArrived)
            {
                _firstChunkArrived = true;
                _statusTimer.Stop();
                LoadingPanel.Visibility = Visibility.Collapsed;
                ResultText.Visibility = Visibility.Visible;
            }
            _raw.Append(chunk);
            MarkdownRenderer.Render(ResultText, _raw.ToString());
        });
    }

    /// <summary>
    /// Shows a failure in the card itself. Previously these went only to
    /// Debug.WriteLine, which made a failed call look identical to a slow one.
    /// </summary>
    public void ShowError(string message)
    {
        Dispatcher.Invoke(() =>
        {
            _firstChunkArrived = true;
            _statusTimer.Stop();
            LoadingPanel.Visibility = Visibility.Collapsed;
            ResultText.Visibility = Visibility.Collapsed;
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        });
    }

    private void ResetToLoading()
    {
        _firstChunkArrived = false;
        _raw.Clear();
        ResultText.Inlines.Clear();
        ResultText.Visibility = Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
        LoadingStatus.Text = "Reading";
        LoadingPanel.Visibility = Visibility.Visible;
    }
}
