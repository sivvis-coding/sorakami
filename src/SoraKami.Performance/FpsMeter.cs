namespace SoraKami.Performance;

/// <summary>
/// The frames per second as they go, for whoever wants to see them while playing. What is decided comes from <see cref="FrameWindows"/>,
/// which looks at more of them. Generated frames do not count here either.
/// </summary>
public sealed class FpsMeter
{
    private int _frames;
    private double _ms;

    /// <summary>Returns the FPS of the last second when this frame ends it.</summary>
    public double? Add(Frame frame)
    {
        if (frame.Generated) return null;
        if (frame.FrameMs >= FrameWindows.GapMs) { (_frames, _ms) = (0, 0); return null; }
        (_frames, _ms) = (_frames + 1, _ms + frame.FrameMs);
        if (_ms < 1000) return null;
        double fps = 1000 * _frames / _ms;
        (_frames, _ms) = (0, 0);
        return fps;
    }
}
