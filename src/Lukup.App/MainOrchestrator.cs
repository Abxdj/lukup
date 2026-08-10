using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO; // not in the implicit-usings set when UseWindowsForms is enabled
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Lukup.App.Overlay;
using Lukup.App.Popup;
using Lukup.Providers;
using Lukup.Core;
using Rectangle = System.Drawing.Rectangle;

namespace Lukup.App;

/// <summary>
/// Owns the full lifecycle for a single circle-to-search session.
///
/// A session spans ALL monitors: one FreezeOverlayWindow per monitor (see that
/// class for why a single spanning window can't work on mixed-DPI setups).
/// Whichever window the user draws on completes the session; the others are torn
/// down at the same moment, or the un-drawn monitors stay frozen and topmost.
///
/// After a selection the session stays alive while the popup is open, because
/// the cropped image is needed again for any follow-up question. It's released
/// when the popup closes, not when the first answer finishes.
/// </summary>
public sealed class MainOrchestrator
{
    private readonly AppSettings _settings;
    private bool _sessionActive;

    private readonly List<FreezeOverlayWindow> _overlays = new();
    private Bitmap? _composite;
    private byte[]? _cropBytes;
    private ResultPopupWindow? _popup;
    private TetherWindow? _tether;
    private CancellationTokenSource? _queryCts;

    public MainOrchestrator(AppSettings settings)
    {
        _settings = settings;
    }

    public void OnHotkeyTriggered()
    {
        if (_sessionActive) return;
        _sessionActive = true;

        try
        {
            var (composite, virtualBounds) = ScreenCapture.CaptureVirtualScreen();
            _composite = composite;

            foreach (var monitor in MonitorEnumerator.GetMonitors())
            {
                var slice = ScreenCapture.ExtractMonitorSlice(composite, virtualBounds, monitor);
                var overlay = new FreezeOverlayWindow(slice, monitor, virtualBounds, _settings.SelectionShape);

                overlay.SelectionCompleted += result => _ = OnSelectionCompletedAsync(result);
                overlay.SelectionCancelled += EndSession;

                _overlays.Add(overlay);
                overlay.Show();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Lukup session failed to start: {ex}");
            EndSession();
        }
    }

    private async Task OnSelectionCompletedAsync(SelectionResult result)
    {
        CloseAllOverlays();

        try
        {
            if (_composite == null) { EndSession(); return; }

            using (var cropped = ScreenCapture.CropToBounds(_composite, result.BitmapRect))
            using (var ms = new MemoryStream())
            {
                cropped.Save(ms, ImageFormat.Png);
                _cropBytes = ms.ToArray();
            }

            // Composite is no longer needed once the crop exists — release the
            // full-screen bitmap rather than holding it for the popup's lifetime.
            _composite.Dispose();
            _composite = null;

            var placement = PopupPlacement.Compute(result.ScreenRect);
            if (placement == null)
            {
                System.Diagnostics.Debug.WriteLine("No monitor matched the selection; cannot place popup.");
                EndSession();
                return;
            }
            System.Diagnostics.Debug.WriteLine(
                $"Placing popup at {placement.PhysicalRect} on monitor {placement.Monitor.PhysicalBounds} scale {placement.Monitor.Scale}");

            var provider = ProviderFactory.Create(_settings);

            // Tether first: it is non-activating, so showing it after the popup
            // would be a needless extra focus event for the popup to survive.
            _tether = new TetherWindow(result.LassoPath, result.ScreenRect,
                                       placement.PhysicalRect, placement.Monitor);
            _tether.Show();

            _popup = new ResultPopupWindow(placement, provider.DisplayName, _settings.Theme);
            _popup.FollowUpRequested += prompt => _ = RunQueryAsync(prompt);
            _popup.Closed += (_, _) => EndSession();
            _popup.Show();
            _popup.Activate(); // claim focus explicitly so the follow-up box is usable
            System.Diagnostics.Debug.WriteLine("Popup shown.");

            await RunQueryAsync(userPrompt: null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Selection handling failed: {ex}");
            _popup?.ShowError("Couldn't process that selection. Try again.");
        }
    }

    /// <summary>
    /// Runs one query against the current crop. Used for the initial automatic
    /// query and for every follow-up, so both paths share error handling.
    /// </summary>
    private async Task RunQueryAsync(string? userPrompt)
    {
        if (_cropBytes == null || _popup == null) return;

        _queryCts?.Cancel();
        _queryCts = new CancellationTokenSource();
        var ct = _queryCts.Token;

        try
        {
            var provider = ProviderFactory.Create(_settings);
            await foreach (var chunk in provider.AnalyzeImageStreamingAsync(_cropBytes, userPrompt, ct))
            {
                if (ct.IsCancellationRequested) return;
                _popup.AppendText(chunk);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer question — not an error.
        }
        catch (HttpRequestException)
        {
            _popup.ShowError($"Couldn't reach the local model at {_settings.OllamaBaseUrl}. Check that Ollama is running.");
        }
        catch (InvalidOperationException ex)
        {
            // Thrown by ProviderFactory when a cloud provider has no stored key.
            _popup.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            _popup.ShowError("The model didn't return an answer. See the console for details.");
            System.Diagnostics.Debug.WriteLine($"Query failed: {ex}");
        }
    }

    private void CloseAllOverlays()
    {
        foreach (var overlay in _overlays)
        {
            try { overlay.Teardown(); }
            catch { /* already closed by its own completion path */ }
        }
        _overlays.Clear();
    }

    private void EndSession()
    {
        CloseAllOverlays();

        _queryCts?.Cancel();
        _queryCts = null;

        // The tether is tied to the popup — it must never outlive it, or the
        // user is left with an un-dismissable stroke drawn over their desktop.
        if (_tether != null) { try { _tether.Close(); } catch { } _tether = null; }
        _popup = null;

        _composite?.Dispose();
        _composite = null;
        _cropBytes = null;

        _sessionActive = false;
    }
}
