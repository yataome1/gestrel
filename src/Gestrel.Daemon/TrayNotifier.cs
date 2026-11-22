using Gestrel.Core.Geometry;
using Gestrel.Core.Localization;
using Gestrel.Core.Platform;
using Gestrel.Core.Recognition;
using Gestrel.Platform.Windows.Tray;

namespace Gestrel.Daemon;

/// <summary>Notifications via the tray balloon. Thread-safe: marshals to the tray thread.</summary>
internal sealed class TrayNotifier(TrayHost tray) : INotifier
{
    private volatile double[]? _lastUnrecognized;
    private volatile bool _lastWasUnrecognized;

    /// <summary>The last unrecognised stroke, normalised (no screen coordinates). Memory only (NFR-06).</summary>
    public double[]? LastUnrecognized => _lastWasUnrecognized ? _lastUnrecognized : null;

    public void Unrecognized(IReadOnlyList<Point2> stroke)
    {
        if (stroke.Count < 2) return;
        _lastUnrecognized = StrokeMath.ToFlat(StrokeMath.NormalizeForStorage(stroke));
        tray.Invoke(() =>
        {
            _lastWasUnrecognized = true;
            tray.Notify(Loc.T("Notify.Unrecognized.Title"), Loc.T("Notify.Unrecognized.Body"));
        });
    }

    public void Info(string title, string message) => tray.Invoke(() =>
    {
        _lastWasUnrecognized = false;
        tray.Notify(title, message);
    });

    public void Warning(string title, string message) => tray.Invoke(() =>
    {
        _lastWasUnrecognized = false;
        tray.Notify(title, message, warning: true);
    });
}
