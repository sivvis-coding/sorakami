using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>The panel that comes out on the right, over the game.</summary>
public partial class WidgetWindow : PadWindow
{
    private nint _game;
    private Func<bool>? _next;
    private int _times;

    // What Windows does with the game, for the tests to do without a real one.
    internal Func<nint> Front { get; init; } = () => App.OnWindows ? FrontWindow.Current() : 0;
    internal Func<nint, bool> IsPutAway { get; init; } = w => App.OnWindows && FrontWindow.IsPutAway(w);
    internal Func<nint, bool> IsHidden { get; init; } = w => App.OnWindows && FrontWindow.IsHidden(w);
    internal Func<nint, bool> IsShell { get; init; } = w => App.OnWindows && FrontWindow.IsShell(w);
    internal Action<nint> GiveBack { get; init; } = w => { if (App.OnWindows) FrontWindow.GiveBack(w); };
    /// <summary>What a game in exclusive full screen may take to put itself away.</summary>
    internal TimeSpan Fold { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>For how long the panel stands its ground.</summary>
    internal TimeSpan Settling { get; init; } = TimeSpan.FromSeconds(1);
    private PixelPoint? _place;

    private readonly DispatcherTimer _looks = new() { Interval = TimeSpan.FromSeconds(.25) };
    private int _untold, _seen;
    private bool _nobody; // was in front the last time
    private nint _under; // the window of the game, the last time that it was looked for

    public WidgetWindow()
    {
        InitializeComponent();
        _looks.Tick += (_, _) => Look();
        PositionChanged += (_, e) => { if (_place is { } place && e.Point != place) Position = place; };
        Deactivated += (_, _) => Model?.Away();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // Having listened, on to what the tab is for, and not to whatever is near a button that is no longer there.
        if (Model is { } model) model.PropertyChanged += (_, c) => { if (c.PropertyName == nameof(model.Hearing)) LastFocus = null; };
    }

    private WidgetModel? Model => DataContext as WidgetModel;
    protected override bool ChangeTab(int by) => Model?.MoveTab(by) == true;
    protected override bool Back() { if (Model?.Back() != true) Leave(); return true; }
    protected override void Talk() => Model?.NoteCommand.Execute(null);

    /// <param name="game">See <see cref="Bring"/>.</param>
    public void Toggle(Func<nint>? game = null)
    {
        if (!IsVisible) Bring(game);
        else if (IsActive) Leave();
        else TakeControls(); // something else has got in front, and then not even B gets here
    }
    private Func<nint>? _ask; // for the window of the game, if what was in front was not it
    /// <summary>Always there after this.</summary>
    /// <param name="game">Who gets the controls back, if it is not what is in front now. Asked when the panel goes away, because the game may not have been seen yet. 0 if there is none.</param>
    public void Bring(Func<nint>? game = null)
    {
        if (IsVisible) { if (!IsActive) TakeControls(); return; }
        Come();
        _ask = game;
    }
    /// <summary>Runs it when the panel is out of the way, which may be now.</summary>
    /// <param name="run">Whether something has come to the front. If not, who was there gets the controls back.</param>
    public void Afterwards(Func<bool> run) { if (IsVisible) _next = run; else run(); }

    private void Come()
    {
        _game = Front();
        Model?.Appear();
        LastFocus = null;
        // Where the game is, which may be a television.
        var over = App.OnWindows && FrontWindow.Middle(_game) is var (x, y) ? Screens.ScreenFromPoint(new(x, y)) : null;
        if ((over ?? Screens.ScreenFromVisual(this) ?? Screens.Primary) is { } screen)
        {
            Height = screen.Bounds.Height / screen.Scaling;
            _place = Position = new PixelPoint(screen.Bounds.Right - (int)Math.Ceiling(Width * screen.Scaling), screen.Bounds.Y);
        }
        bool already = IsPutAway(_game);
        Show();
        TakeControls();
        (_untold, _seen, _under, _nobody) = (0, 0, _game, false);
        _looks.Start();
        int mine = ++_times;
        // In Xbox mode something puts in the middle whatever comes to the front, some 30 ms later. If it insisted, it would have it.
        if (_place is { } place && Position != place) Position = place;
        DispatcherTimer.RunOnce(() => { if (mine == _times) _place = null; }, Settling);
        if (!already) DispatcherTimer.RunOnce(() => { if (IsVisible && mine == _times && IsPutAway(_ask?.Invoke() ?? _game)) Model?.PutAway(); }, Fold);
    }

    /// <summary>In Xbox mode Windows hides the game when the panel comes, and gives the controls to nobody. Then the gamepad is for the panel:
    /// the game does not get it. With the game in sight it would, so that is not done.</summary>
    internal void Look()
    {
        if (!IsVisible) return;
        nint front = Front();
        bool nobody = IsShell(front);
        if (_seen++ % 8 == 0 || _under == 0) _under = _ask?.Invoke() ?? _game; // looking for it takes a while
        bool hidden = IsHidden(_under);
        Model?.Hides(hidden && (nobody || IsActive));
        // The panel was never in front, so nothing else tells that the player has gone to another window, and the microphone may be open.
        if (_nobody && !nobody && front != 0 && front != TryGetPlatformHandle()?.Handle) Model?.Away();
        if (front != 0) _nobody = nobody;
        Overhears = nobody && hidden && Raw?.Invoke() is not null;
        if (!nobody || Overhears) _untold = 0;
        else if (++_untold == LooksToTell) Model?.CannotHear();
    }
    internal const int LooksToTell = 10; // what the panel has asked for may take a moment

    /// <summary>Goes away and gives the controls back to the game, unless there is something else to see: a game in exclusive full screen would come out only to go again.</summary>
    public void Leave()
    {
        if (!IsVisible) return;
        if (_ask is { } ask) (_game, _ask) = (ask(), null);
        _place = null;
        _looks.Stop();
        Overhears = false;
        Hide();
        Model?.Disappear();
        (_next, var next) = (null, _next);
        if (next?.Invoke() != true) GiveBack(_game);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Alt+F4 puts it away; it only ends with the app.
        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic) { e.Cancel = true; Leave(); }
        base.OnClosing(e);
    }
}
