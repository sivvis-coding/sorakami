using Avalonia.Controls;
using Avalonia.Threading;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>
/// SoraKami has two sizes: the panel beside the game and the whole window. Only one is there at a time, so everything that brings one
/// goes through here, and the other is put away.
/// </summary>
public sealed class Sizes
{
    private readonly GameHub _hub;
    private readonly WidgetWindow _small;
    private readonly MainWindow _whole;

    /// <summary>The window of the open game, for when what is in front is SoraKami itself.</summary>
    internal Func<nint> Game { get; init; }
    private bool Playing => _hub.Active is not null;

    /// <summary>What Game Bar may take to come with the panel. The first time it has to be opened, and so has the widget.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);
    private readonly DispatcherTimer _bar = new() { Interval = Patience };
    private Action? _then;
    private bool _advised, _failed; // and until it is seen there, nobody waits for it again
    /// <summary>The panel has come inside Game Bar, as the player had asked.</summary>
    public event Action? CameInBar;

    public Sizes(GameHub hub, WidgetWindow small, MainWindow whole)
    {
        (_hub, _small, _whole) = (hub, small, whole);
        _bar.Tick += (_, _) => GiveUp("Game Bar no me ha sacado. Ábrela con el botón Xbox y elige el widget de SoraKami.");
        Game = () => App.OnWindows && hub.ActiveProcess is { } game ? FrontWindow.Of(game) : 0;
    }

    /// <summary>What the buttons do: brings it over a game in the size that the player wants, the whole window without one, and away with whichever is there.</summary>
    /// <returns>The one that has been brought, or null if it was to put it away.</returns>
    public Window? Call(CallFor what)
    {
        if (Bar is { IsShown: true }) // it is already there, only that inside Game Bar
        {
            if (what == CallFor.Talk) Talk();
            else Bar.GoAway();
            return null;
        }
        if (what == CallFor.Talk) // only the panel listens
        {
            if (BarIsBetter && !_small.IsVisible) { InBar(Talk); return null; }
            Small(() => _small.Bring(FromWhole));
            Talk();
            return _small;
        }
        if (_small.IsVisible) { _small.Toggle(); return _small.IsVisible ? _small : null; }
        if (_whole is { IsVisible: true, IsActive: true }) { ToGame(); return null; }
        if (!Playing || _hub.OverGame.Whole) { Open(); return _whole; }
        if (BarIsBetter) { InBar(); return null; }
        Small(() => _small.Bring());
        Used(whole: false);
        if (_hub.Handheld.InXboxMode && !_failed && !_advised)
        {
            _advised = true; // once: they may not want it
            Beside?.HidesTheGame("Para ver el juego detrás, pon el widget de Game Bar al día en «Ajustes» y deja «Abrirme desde Game Bar» en «sí».");
        }
        return _small;
    }
    private WidgetModel? Beside => _small.DataContext as WidgetModel;
    private void Talk() => Beside?.TalkNow();

    /// <summary>In Xbox mode a window of ours hides the game, and what is in Game Bar does not.</summary>
    private bool BarIsBetter => Bar is not null && !_failed && Playing && _hub.Handheld is { InXboxMode: true, OpensFromGameBar: true, Widget: { } there } && there >= GameBarWidget.WithPanel;

    /// <summary>Has Game Bar bring the panel. If it does not come, the window does: whoever calls always gets one.</summary>
    /// <param name="then">What it has been called for.</param>
    private void InBar(Action? then = null)
    {
        _then = then ?? _then;
        if (_bar.IsEnabled) return; // it is on its way, and asking again could close it
        if (_whole.IsVisible) ToGame();
        Bar!.Came = () =>
        {
            _failed = false;
            if (!_bar.IsEnabled) return; // they have opened it themselves
            _bar.Stop();
            (_then, var now) = (null, _then);
            Used(whole: false);
            now?.Invoke();
            CameInBar?.Invoke();
        };
        _bar.Start();
        try { _hub.Handheld.ShowWidget(); }
        catch (Exception e) when (Trouble.Expected(e)) { GiveUp(Trouble.Text(e)); }
    }

    private void GiveUp(string why)
    {
        _bar.Stop();
        _failed = true;
        (_then, var now) = (null, _then);
        if (!Playing) return;
        Small(() => _small.Bring(Game));
        Beside?.HidesTheGame(why);
        now?.Invoke();
    }

    /// <summary>Always there after this, as from Game Bar: who was in front may be that one, and the controls do not go back to it.</summary>
    public void Bring()
    {
        // Its game may not have been seen yet. With the whole window and nothing to be beside of, that one is what they are at.
        if (!_small.IsVisible && (_hub.OverGame.Whole || !Playing && _whole.IsVisible)) { Open(); Claim.For(_whole); return; }
        Small(() => _small.Bring(Game));
        Used(whole: false);
        Claim.For(_small);
    }
    internal Claim Claim { get; init; } = new();

    /// <summary>The panel inside Game Bar.</summary>
    internal GameBarPanel? Bar { get; set; }
    internal void PutGameBarAway() => Claim.PutGameBarAway();

    /// <summary>The panel, or away with it, whatever they have chosen for when they call.</summary>
    public void Toggle() => Small(() => _small.Toggle(FromWhole), _whole is { IsVisible: true, WindowState: not WindowState.Minimized }); // by the clock, whose menu is what is in front

    public void Open()
    {
        if (_small.IsVisible) { _small.Afterwards(Show); _small.Leave(); } // and the game does not come out in between
        else Show();
        Used(whole: true);
    }

    /// <summary>There is something to look at in the whole window. Whoever is in the panel goes on with it first.</summary>
    public void OpenLater() => _small.Afterwards(Show);

    /// <summary>From the panel to the whole window, in the same place.</summary>
    public void Grow()
    {
        var place = (_small.DataContext as WidgetModel)?.Place;
        bool over = Bar is { IsShown: true };
        Open();
        if (over) Claim.For(_whole); // Game Bar is still in front of it
        (_whole.DataContext as MainModel)?.Go(place);
    }

    /// <summary>And back.</summary>
    public void Shrink()
    {
        var place = (_whole.DataContext as MainModel)?.Place;
        if (BarIsBetter) { InBar(() => Beside?.Go(place)); return; }
        Small(() => _small.Bring(Game));
        (_small.DataContext as WidgetModel)?.Go(place);
        Used(whole: false);
    }

    /// <summary>From the whole window. One in exclusive full screen has put itself away, and does not come back alone.</summary>
    public void ToGame()
    {
        _whole.Hide();
        if (Playing) _small.GiveBack(Game());
    }

    private Func<nint>? FromWhole => _whole.IsActive ? Game : null;

    /// <param name="there">The whole window is where they are, and they go back to it.</param>
    private void Small(Action come, bool? there = null)
    {
        there ??= _whole.IsActive;
        come();
        if (!_small.IsVisible || !_whole.IsVisible) return;
        _whole.Hide(); // the panel is already in front, so nothing else comes out in between
        if (Playing) return;
        _small.Afterwards(() => // as it was, unless a game has been opened meanwhile
        {
            if (Playing) { _small.GiveBack(Game()); return true; }
            if (there == true) return Show();
            (_whole.ShowActivated, var takes) = (false, _whole.ShowActivated); // it was behind something, or put away
            _whole.Show();
            _whole.ShowActivated = takes;
            return false;
        });
    }

    private bool Show()
    {
        _whole.Show();
        if (_whole.WindowState == WindowState.Minimized) _whole.WindowState = WindowState.Normal;
        _whole.TakeControls();
        return true;
    }

    private void Used(bool whole)
    {
        if (!Playing) return;
        try { _hub.OverGame = _hub.OverGame with { LastWhole = whole }; }
        catch (Exception e) when (Trouble.Expected(e)) { } // the next time it comes as the one before
    }
}
