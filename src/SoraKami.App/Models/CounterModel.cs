using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using SoraKami.Performance;

namespace SoraKami.App.Models;

/// <summary>The FPS in a corner while playing, and the limit. Only with a game in front, and never with SoraKami itself.</summary>
public sealed partial class CounterModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly Func<bool> _covered;
    private double? _fps;
    private ScreenMode? _screen; // null until it has been measured
    private TimeSpan _told;

    /// <summary>What there is while nothing is measured, as in a loading screen.</summary>
    private const string Nothing = "–";
    /// <summary>The game tells them once a second. After this long, the last ones say nothing.</summary>
    internal static readonly TimeSpan Stale = TimeSpan.FromSeconds(3);
    internal Func<TimeSpan> Clock { get; set; } = () => Stopwatch.GetElapsedTime(0);

    [ObservableProperty] public partial string Fps { get; private set; } = Nothing;
    [ObservableProperty] public partial string Limit { get; private set; } = "";
    /// <summary>It does not reach the limit.</summary>
    [ObservableProperty] public partial bool Short { get; private set; }
    /// <summary>It has to be on the screen now.</summary>
    public bool Seen { get; private set; }
    public Corner Corner => _hub.OverGame.Corner;

    /// <summary>There may be something to show, so <see cref="Look"/> has to be called often.</summary>
    public bool Looks => _hub.OverGame.Counter && _hub.Active is not null;
    /// <summary>That may have changed, or the corner.</summary>
    public event Action? Changed;

    /// <param name="covered">Whether SoraKami is over the game.</param>
    public CounterModel(GameHub hub, Action<Action> onScreen, Func<bool> covered)
    {
        (_hub, _covered) = (hub, covered);
        hub.Paced += (fps, screen) =>
        {
            if (!hub.OverGame.Counter) return;
            onScreen(() =>
            {
                if (_covered() || !hub.InFront) return; // put away, it does not have the screen as it will when it comes back
                (_fps, _screen, _told) = (fps, screen, Clock());
                Tell();
            });
        };
        hub.ActiveChanged += () => onScreen(Again);
        hub.OverGameChanged += () => onScreen(() => { if (Looks) Changed?.Invoke(); else Again(); });
    }

    private void Again()
    {
        (_fps, _screen) = (null, null);
        Changed?.Invoke();
    }

    public void Look()
    {
        // In exclusive full screen it would not be seen, and the game might put itself away. So first it is measured.
        Seen = Looks && !_covered() && _screen is not (null or ScreenMode.Exclusive) && _hub.InFront;
        Tell();
    }

    private void Tell()
    {
        if (Clock() - _told > Stale) _fps = null;
        var cap = _hub.Session?.State.Cap;
        (Fps, Limit, Short) = (_fps is { } fps ? $"{fps:0}" : Nothing, cap is { } most ? $"/ {most}" : "", _fps is { } now && cap is { } limit && !FrameStats.Reaches(now, limit));
    }
}
