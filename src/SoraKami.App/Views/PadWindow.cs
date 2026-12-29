using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>A window that can be used with nothing but a gamepad.</summary>
public abstract class PadWindow : Window, IPadPlace
{
    private readonly Gamepad _pad = new();
    private readonly DispatcherTimer _padTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly PadKeys _keys;
    protected Point? LastFocus { get => _keys.LastFocus; set => _keys.LastFocus = value; }

    /// <returns>False if there is nowhere to go now.</returns>
    protected abstract bool ChangeTab(int by);
    /// <summary>False if there is nowhere to go back to.</summary>
    protected abstract bool Back();
    /// <summary>What Y is for: the player wants to say something.</summary>
    protected abstract void Talk();
    /// <summary>What X is for: the player wants to play.</summary>
    protected virtual void Play() { }
    /// <summary>What is pressed now is to choose it.</summary>
    protected virtual bool Deaf => false;

    protected PadWindow()
    {
        _keys = new(this, this);
        _padTimer.Tick += (_, _) => Poll();
        // The gamepad belongs to the game unless this window is in front.
        Activated += (_, _) => { Overhears = false; _pad.Reset(); _padTimer.Start(); Dispatcher.UIThread.Post(_keys.KeepFocus, DispatcherPriority.Background); };
        Deactivated += (_, _) => { if (!Overhears) _padTimer.Stop(); };
    }

    internal void Poll()
    {
        _keys.Tick(Overhears ? _pad.Poll(Raw?.Invoke() ?? 0) : App.OnWindows ? _pad.Poll() : []);
        if (_pad.Scroll != 0) _keys.Scroll(_pad.Scroll * 18);
    }

    /// <summary>What the gamepads have down, whoever is in front. Null if there is no telling.</summary>
    internal Func<ushort?>? Raw { get; set; }
    /// <summary>The gamepad is for this window although it is not in front, because nobody else is.</summary>
    internal bool Overhears
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            _pad.Reset(); // what is already down is for whoever was there
            if (value) _padTimer.Start(); else if (!IsActive) _padTimer.Stop();
        }
    }

    /// <summary>To the front, as far as Windows lets it.</summary>
    internal void TakeControls()
    {
        Activate();
        if (App.OnWindows && TryGetPlatformHandle() is { } me) FrontWindow.Take(me.Handle);
    }

    bool IPadPlace.ChangeTab(int by) => ChangeTab(by);
    bool IPadPlace.Back() => Back();
    void IPadPlace.Talk() => Talk();
    void IPadPlace.Play() => Play();
    bool IPadPlace.Deaf => Deaf;

    internal Func<TimeSpan> Clock { get => _keys.Clock; set => _keys.Clock = value; }
    internal void Tick(params IEnumerable<Pad> pressed) => _keys.Tick(pressed);
    internal void Press(Pad button) => _keys.Press(button);
    internal void Scroll(double by) => _keys.Scroll(by);
    /// <summary>What is on the screen is for something else now, even if there are buttons that are still there.</summary>
    public void StartOver() => _keys.StartOver();
}
