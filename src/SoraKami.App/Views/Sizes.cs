using Avalonia.Controls;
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

    public Sizes(GameHub hub, WidgetWindow small, MainWindow whole)
    {
        (_hub, _small, _whole) = (hub, small, whole);
        Game = () => App.OnWindows && hub.ActiveProcess is { } game ? FrontWindow.Of(game) : 0;
    }

    /// <summary>What the buttons do: brings it over a game in the size that the player wants, the whole window without one, and away with whichever is there.</summary>
    /// <returns>The one that has been brought, or null if it was to put it away.</returns>
    public Window? Call(CallFor what)
    {
        if (Bar is { IsShown: true }) // it is already there, only that inside Game Bar
        {
            if (what == CallFor.Talk) (_small.DataContext as WidgetModel)?.TalkNow();
            else PutGameBarAway();
            return null;
        }
        if (what == CallFor.Talk) // only the panel listens
        {
            Small(() => _small.Bring(FromWhole));
            (_small.DataContext as WidgetModel)?.TalkNow();
            return _small;
        }
        if (_small.IsVisible) { _small.Toggle(); return _small.IsVisible ? _small : null; }
        if (_whole is { IsVisible: true, IsActive: true }) { ToGame(); return null; }
        if (!Playing || _hub.OverGame.Whole) { Open(); return _whole; }
        Small(() => _small.Bring());
        Used(whole: false);
        return _small;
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
