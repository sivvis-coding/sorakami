namespace SoraKami.Performance;

public enum KeeperAction { None, Lower, Raise }

public readonly record struct KeeperDecision(KeeperAction Action, int? Cap, string Reason);

/// <summary>
/// Keeps the frame rate even. If the game cannot hold what the player asked for, it moves the cap
/// down to what it does hold, among the steps that divide the screen's refresh rate (120 → 60 → 40 → 30 on 120 Hz) and 90, which these
/// screens follow too, and back up when there is clear room. It never goes above the player's choice.
/// </summary>
public sealed class TargetKeeper
{
    public const int Floor = 30;
    // A window that falls far short counts as two. One that nearly gets there may be only a heavy place, and 40 is seen more than 55.
    private const int BadToLower = 6, GoodWindowsToRaise = 3, WindowsToTrust = 60, MissedRoom = 6, LongestWait = 64; // times GoodWindowsToRaise: a quarter of an hour
    private const double HoldRatio = .93, FarRatio = .8, RaiseMargin = 1.15;

    private readonly int[] _steps; // highest first
    private int _step, _bad, _good, _raisePenalty = 1, _sinceRaise = WindowsToTrust;

    public int? Chosen { get; }
    public int? Cap => Chosen is null ? null : _steps[_step];
    /// <summary>There has been room for a while, so it may be about to go up.</summary>
    public bool Rising => _good >= Math.Min(3, ToRaise - 1);
    private int ToRaise => GoodWindowsToRaise * _raisePenalty;

    /// <param name="chosen">FPS wanted, or null for no limit.</param>
    public TargetKeeper(int? chosen, int refreshHz = 120)
    {
        if (chosen is < 1) throw new ArgumentOutOfRangeException(nameof(chosen));
        Chosen = chosen;
        _steps = chosen is not { } want ? [] :
            [want, .. Enumerable.Range(1, refreshHz).Where(d => refreshHz % d == 0).Select(d => refreshHz / d)
                .Where(f => f >= Floor && f <= 60).Append(90).Where(f => f < want && f <= refreshHz).OrderDescending()];
    }

    /// <summary>Feed one window of a few seconds with the game in front. It may be a menu or a loading screen, and nobody can tell: that is
    /// why the way back is short.</summary>
    public KeeperDecision Observe(FrameStats window)
    {
        if (Cap is not { } cap || window.Frames < 20) return new(KeeperAction.None, Cap, "");

        // Average alone hides unevenness: the slowest 1 % must not be far below either. But with power to spare it is the game that stops
        // for a moment, as when it reads the next place, and it would with any limit.
        bool holds = window.AvgFps >= cap * HoldRatio && (window.Low1Fps >= cap * .7 || window.CapableFps >= cap * RaiseMargin);
        _bad = holds || HoldsItself(window, cap) ? 0 : _bad + (window.AvgFps < cap * FarRatio ? 2 : 1);
        _good = holds && _step > 0 && window.CapableFps >= _steps[_step - 1] * RaiseMargin ? _good + 1 : Math.Max(0, _good - MissedRoom); // after a long wait, one heavy moment does not begin it again
        _sinceRaise++;

        if (_bad >= BadToLower && _step < _steps.Length - 1)
        {
            // Failing soon after going up means the room was not real: wait longer before trying again.
            _raisePenalty = _sinceRaise < WindowsToTrust ? Math.Min(_raisePenalty * 2, LongestWait) : Math.Max(_raisePenalty / 2, 1);
            // Above 60 there are too many steps to go down one by one while the player waits.
            do _step++; while (cap > 60 && _step < _steps.Length - 1 && _steps[_step] > window.AvgFps / HoldRatio);
            _bad = _good = 0;
            return new(KeeperAction.Lower, Cap,
                $"No llega a {cap} de forma estable (va a {window.AvgFps:0}). Lo fijo en {Cap}: se nota más suave.");
        }
        if (_good >= ToRaise)
        {
            // At once to the highest with room: after a loading screen there may be four steps to climb.
            do _step--; while (_step > 0 && window.CapableFps >= _steps[_step - 1] * RaiseMargin);
            _bad = _good = _sinceRaise = 0;
            return new(KeeperAction.Raise, Cap, $"Hay margen de sobra: subo a {Cap}.");
        }
        return new(KeeperAction.None, Cap, "");
    }

    /// <summary>
    /// It goes even and slower than it could, so it is the game that wants it so, as in some menus, and a lower limit would make nothing
    /// smoother. One that waits by itself may look as if the processor were busy: then 30 or 60 sharp gives it away.
    /// </summary>
    private static bool HoldsItself(FrameStats window, int cap) =>
        window.Low1Fps >= window.AvgFps * .7 && window.CapableFps >= cap * RaiseMargin
        || window.Low1Fps >= window.AvgFps * .9 && window.GpuShare < .9 && (Sharp(window.AvgFps, 30) || Sharp(window.AvgFps, 60));
    private static bool Sharp(double fps, int at) => Math.Abs(fps - at) <= at * .015;
}
