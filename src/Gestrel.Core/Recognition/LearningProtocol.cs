namespace Gestrel.Core.Recognition;

/// <summary>One candidate match returned during Learning Mode (FR-14).</summary>
public sealed class LearnCandidate
{
    public string Name { get; set; } = "";

    public double Score { get; set; }
}

/// <summary>
/// Message pushed from the daemon to the Settings Learning Mode window over a local named pipe
/// whenever the user draws a stroke anywhere on screen (FR-14, NFR-06: normalized coordinates only).
/// </summary>
public sealed class LearnStrokeMessage
{
    /// <summary>Flat normalized stroke [x0, y0, x1, y1, ...] in 0..100 coordinates.</summary>
    public double[] Stroke { get; set; } = [];

    public bool Accepted { get; set; }

    public string? RecognizedName { get; set; }

    public double BestScore { get; set; }

    public List<LearnCandidate> Candidates { get; set; } = new();
}
