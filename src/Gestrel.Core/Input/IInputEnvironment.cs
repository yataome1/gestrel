namespace Gestrel.Core.Input;

/// <summary>
/// What the hook-thread state machine needs to know about the outside world. Implementations
/// run on the hook thread and must be fast (cached), non-blocking and allocation-free in the
/// steady state.
/// </summary>
public interface IInputEnvironment
{
    /// <summary>
    /// Whether a gesture may start at this physical point, and the DPI scale of the monitor there
    /// (1.0 = 96 DPI) used to convert the DIP movement threshold to pixels (FR-01, FR-05).
    /// </summary>
    TargetVerdict QueryTarget(int x, int y, out double dpiScale);

    /// <summary>
    /// Queries target eligibility, monitor DPI scale, and the bitmask of Right+* chord gestures
    /// actually bound for the window at <paramref name="x"/>, <paramref name="y"/> (FR-07).
    /// </summary>
    TargetVerdict QueryTarget(int x, int y, out double dpiScale, out RockerMask targetRockers)
    {
        targetRockers = RockerMask.All;
        return QueryTarget(x, y, out dpiScale);
    }
}
