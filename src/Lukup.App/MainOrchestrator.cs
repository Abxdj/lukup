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

    /// <summary>True only while overlays are up and the user is drawing.</summary>
    private bool _selecting;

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
        // Only an in-progress SELECTION blocks a new capture. Previously any
        // live session did, including one merely showing a result popup — so
        // pressing the hotkey to look up something else did nothing until the
        // popup was dismissed. Now a new capture supersedes the old result.
        if (_selecting) return;
        EndSession();

        _selecting = true;

        try
        {
            var (composite, virtualBounds) = ScreenCapture.CaptureVirtualScreen();
            _composite = composite;

            foreach (var monitor in MonitorEnumerator.GetMonitors())
            {
                var slice = ScreenCapture.ExtractMonitorSlice(composite, virtualBounds, monitor);
                FreezeOverlayWindow overlay;
                try
                {
                    // Takes ownership of the slice and disposes it once converted.
                    overlay = new FreezeOverlayWindow(slice, monitor, virtualBounds, _settings.SelectionShape);
                }
                catch
                {
                    slice.Dispose();
                    throw;
                }

                overlay.SelectionCompleted += result => _ = OnSelectionCompletedAsync(result);
                overlay.SelectionCancelled += EndSession;

                _overlays.Add(overlay);
                overlay.Show();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Session failed to start", ex);
            EndSession();
        }
    }

    private async Task OnSelectionCompletedAsync(SelectionResult result)
    {
        CloseAllOverlays();

        // Drawing is over; only the result popup remains. Clearing this here
        // rather than in EndSession is what lets the hotkey start a fresh
        // capture while an answer is still on screen.
        _selecting = false;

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
                Log.Warn("No monitor matched the selection; cannot place popup.");
                EndSession();
                return;
            }
            Log.Info($"Popup at {placement.PhysicalRect} on monitor {placement.Monitor.PhysicalBounds} scale {placement.Monitor.Scale}");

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

            await RunQueryAsync(userPrompt: null);
        }
        catch (Exception ex)
        {
            Log.Error("Selection handling failed", ex);

            if (_popup != null)
            {
                // Popup exists: report in place and let its Closed handler end
                // the session when the user dismisses it.
                _popup.ShowError(ex is InvalidOperationException ? ex.Message
                    : "Couldn't process that selection. Try again.");
            }
            else
            {
                // Nothing on screen to report through — most commonly a cloud
                // provider selected with no API key, which throws from
                // ProviderFactory before any window is created. Ending the
                // session here is essential: leaving it open would keep the
                // hotkey inert for the rest of the process's life.
                EndSession();
                ErrorReported?.Invoke(ex is InvalidOperationException
                    ? ex.Message
                    : "Lukup couldn't process that selection.");
            }
        }
    }

    /// <summary>Raised for failures that happen with no popup on screen, so the tray can surface them.</summary>
    public event Action<string>? ErrorReported;

    /// <summary>
    /// Runs one query against the current crop. Used for the initial automatic
    /// query and for every follow-up, so both paths share error handling.
    /// </summary>
    private async Task RunQueryAsync(string? userPrompt)
    {
        // Captured locally: EndSession can null the fields mid-stream (the user
        // dismissing the popup), and reading them per chunk would then throw.
        var popup = _popup;
        var crop = _cropBytes;
        if (crop == null || popup == null) return;

        _queryCts?.Cancel();
        _queryCts?.Dispose();
        _queryCts = new CancellationTokenSource();
        var ct = _queryCts.Token;

        try
        {
            var provider = ProviderFactory.Create(_settings);
            await foreach (var chunk in provider.AnalyzeImageStreamingAsync(crop, userPrompt, ct))
            {
                if (ct.IsCancellationRequested) return;
                popup.AppendText(chunk);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer question — not an error.
        }
        catch (HttpRequestException ex)
        {
            // This branch previously hardcoded the Ollama message regardless of
            // provider, which reported "check that Ollama is running" for a
            // failing cloud call. It also swallowed the status code, so a wrong
            // model name and an invalid key looked identical.
            popup.ShowError(DescribeHttpFailure(ex));
        }
        catch (InvalidOperationException ex)
        {
            // Thrown by ProviderFactory when a cloud provider has no stored key.
            popup.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            popup.ShowError("The model didn't return an answer. See the log for details.");
            Log.Error("Query failed", ex);
        }
    }

    /// <summary>
    /// Turns a transport or HTTP failure into something the user can act on,
    /// naming the provider that actually failed.
    /// </summary>
    private string DescribeHttpFailure(HttpRequestException ex)
    {
        var kind = _settings.SelectedProvider;
        var info = ProviderCatalog.Get(kind);

        // No status code means the request never reached a server: wrong URL,
        // service not running, or no network.
        if (ex.StatusCode == null)
        {
            return kind == ProviderKind.Ollama
                ? $"Couldn't reach Ollama at {_settings.OllamaBaseUrl}. Check that it's running."
                : $"Couldn't reach {info.DisplayName}. Check your internet connection.";
        }

        return (int)ex.StatusCode switch
        {
            401 or 403 => $"{info.DisplayName} rejected the API key. Check it in Settings.",
            404 => $"{info.DisplayName} doesn't recognise the model \"{_settings.GetModel(kind)}\". Pick another in Settings.",
            429 => $"{info.DisplayName} rate limit or quota reached. Try again later, or check your billing.",
            >= 500 => $"{info.DisplayName} had a server error. Try again shortly.",
            _ => $"{info.DisplayName} returned an error: {ex.Message}"
        };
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

    /// <summary>
    /// Tears down everything belonging to the current session. Safe to call
    /// repeatedly and from any of the paths that can end a session: cancel,
    /// popup close, failure, or a new capture superseding it.
    /// </summary>
    private void EndSession()
    {
        CloseAllOverlays();

        _queryCts?.Cancel();
        _queryCts?.Dispose();
        _queryCts = null;

        // Null the fields BEFORE closing the popup. Closing raises Closed, whose
        // handler calls back into this method — reading the fields first and
        // clearing them after would recurse and double-dispose.
        var popup = _popup;
        var tether = _tether;
        _popup = null;
        _tether = null;

        // The tether must never outlive the popup, or the user is left with an
        // un-dismissable stroke drawn over their desktop.
        if (tether != null) { try { tether.Close(); } catch { /* already closed */ } }
        if (popup != null) { try { popup.Close(); } catch { /* already closed */ } }

        _composite?.Dispose();
        _composite = null;
        _cropBytes = null;

        _selecting = false;
    }
}
