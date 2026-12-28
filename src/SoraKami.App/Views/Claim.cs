using Avalonia.Threading;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>
/// The controls, for what Game Bar has opened. Game Bar goes away later than that comes, or in Xbox mode does not go at all, and then
/// Windows gives them to somebody else: the panel is seen and the gamepad does not move it. So they are asked for until they have stayed.
/// </summary>
internal sealed class Claim
{
    internal static readonly TimeSpan Each = TimeSpan.FromSeconds(.25);
    /// <summary>In looks: how long they have to stay, how long Game Bar has to go by itself, how often the same one is asked for them, and when to give up.</summary>
    internal const int Stayed = 8, Patience = 4, Tries = 8, Enough = 240;

    private readonly DispatcherTimer _timer = new() { Interval = Each };
    private PadWindow? _window;
    private int _looks, _mine, _bar, _tries;
    private nint _other;

    // What Windows does, for the tests to do without it.
    internal Func<nint> Front { get; init; } = () => App.OnWindows ? FrontWindow.Current() : 0;
    internal Func<PadWindow, nint> Handle { get; init; } = w => App.OnWindows && w.TryGetPlatformHandle() is { } me ? me.Handle : 0;
    internal Func<nint, bool> IsGameBar { get; init; } = w => App.OnWindows && FrontWindow.IsGameBar(w);
    internal Func<nint, bool> IsShell { get; init; } = w => App.OnWindows && FrontWindow.IsShell(w);
    internal Action PutGameBarAway { get; init; } = () => { if (App.OnWindows) FrontWindow.PutGameBarAway(); };
    internal Action<PadWindow> Take { get; init; } = w => w.TakeControls();

    public Claim() => _timer.Tick += (_, _) => Look();

    /// <summary>It goes on until somebody has to be asked no more.</summary>
    internal bool Goes => _timer.IsEnabled;

    public void For(PadWindow window)
    {
        (_window, _looks, _mine, _bar, _tries, _other) = (window, 0, 0, 0, 0, 0);
        _timer.Start();
    }

    internal void Look()
    {
        if (_window is not { IsVisible: true } window || ++_looks > Enough) { _timer.Stop(); return; }
        nint front = Front();
        if (front == Handle(window))
        {
            if (++_mine == Stayed) _timer.Stop();
            return;
        }
        _mine = 0;
        if (IsGameBar(front))
        {
            if (++_bar == Patience) PutGameBarAway(); // only once: it is the same key that opens it
            return;
        }
        if (front != _other) (_other, _tries) = (front, 0);
        // Windows itself may keep them for longer, and there is nobody there that the player has gone to.
        if (_tries++ < Tries || IsShell(front) && _tries % Tries == 0) Take(window);
    }
}
