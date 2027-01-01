using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>
/// The panel inside Game Bar, on one page: in Xbox mode a window of ours hides the game, and what is in there does not. Here it is painted where
/// nobody sees it, the widget shows the pictures, and what is pressed there arrives through <see cref="Say"/>.
/// </summary>
public sealed class GameBarPanel : IPadPlace
{
    private static readonly TimeSpan Each = TimeSpan.FromMilliseconds(50);
    /// <summary>In units. The panel is made for this width, and the widget may have another.</summary>
    internal const double Wide = 470;
    internal static readonly TimeSpan Hurry = TimeSpan.FromSeconds(1);
    internal Func<TimeSpan> Clock { get; set; } = () => System.Diagnostics.Stopwatch.GetElapsedTime(0);
    private const int Least = 100; // dots: with less nothing can be seen

    private readonly Func<int, int, ReadOnlyMemory<byte>, Task> _show;
    private readonly Func<TopLevel> _new;
    private readonly DispatcherTimer _timer = new() { Interval = Each };
    private TopLevel? _root;
    private PadKeys? _keys;
    private RenderTargetBitmap? _picture;
    private byte[] _last = [], _now = [];
    private readonly LayoutTransformControl _size = new();
    private BarView? _view;
    private bool _sent; // and the widget has yet to say that it has it
    private TimeSpan? _left;
    private TimeSpan _came;
    /// <summary>Game Bar takes the focus from what it has just brought, some 85 ms later, although the buttons still get there. That is not the player leaving.</summary>
    internal static readonly TimeSpan Settling = TimeSpan.FromSeconds(1);

    /// <param name="show">Takes a picture to the widget.</param>
    public GameBarPanel(Func<int, int, ReadOnlyMemory<byte>, Task> show, Func<TopLevel>? root = null)
    {
        (_show, _new) = (show, root ?? Hidden);
        _timer.Tick += (_, _) => Look();
    }

    public required WidgetModel Model { get; init; }
    /// <summary>The player is looking at it.</summary>
    public bool IsShown { get; private set; }
    /// <summary>The window of the panel has to go, because there is only one panel.</summary>
    public required Action Coming { get; init; }
    /// <summary>It is there: the player sees it.</summary>
    internal Action? Came { get; set; }
    /// <summary>Closes Game Bar, and the game is there. See <see cref="GoAway"/>.</summary>
    public required Action Leave { get; init; }
    internal TopLevel? Root => _root;
    internal PadKeys? Keys => _keys;

    // With a parent that is never shown, so neither is this, and Windows gives it nothing.
    private static TopLevel Hidden() => Ready(new());
    internal static TopLevel Ready(EmbeddableControlRoot root)
    {
        root.Prepare();
        root.StartRendering();
        return root;
    }

    /// <summary>What the widget says. On the thread of the screen.</summary>
    public void Say(PanelAct act)
    {
        switch (act.What)
        {
            case PanelSays.Size: Fit(act.A, act.B, act.C / 100.0); break;
            case PanelSays.Shown: Come(); break;
            case PanelSays.Hidden: Go(); break;
            case PanelSays.Got: _sent = false; break;
            case var _ when !IsShown || _root is null: break;
            case PanelSays.Away: if (Clock() - _came >= Settling) Model.Away(); break;
            case PanelSays.Press when Enum.IsDefined((Pad)act.A): _keys!.Tick((Pad)act.A); Look(); break;
            case PanelSays.Scroll: _keys!.Scroll(act.A); Look(); break;
            case PanelSays.Tap: Touch(new(act.A, act.B)); Look(); break;
        }
    }

    private void Fit(int width, int height, double scale)
    {
        if (width is < Least or > PanelPicture.Most || height is < Least or > PanelPicture.Most || !(scale is >= .5 and <= 8)) return;
        Begin();
        // Each unit of the root is a dot, and what grows is what is in it: painted with more dots for each unit, Avalonia puts the letters
        // of the buttons somewhere else. In a narrower one it is all smaller, and nothing is cut.
        scale = Math.Min(scale, width / Wide);
        _size.LayoutTransform = new ScaleTransform(scale, scale);
        (_root!.Width, _root.Height) = (width, height);
        double Whole(int dots) => Math.Ceiling(dots * _root.RenderScaling) / _root.RenderScaling; // Windows leaves out what is less than one
        (_root.PlatformImpl as IWindowImpl)?.Resize(new(Whole(width), Whole(height)), WindowResizeReason.Application); // or what does not fit in the place it was born with is cut
        _picture?.Dispose();
        _picture = new(new(width, height));
        (_last, _now) = ([], new byte[width * height * 4]);
    }

    private void Begin()
    {
        if (_root is not null) return;
        _root = _new();
        XYFocus.SetNavigationModes(_root, XYFocusNavigationModes.Enabled);
        (_root.DataContext, _root.Content, _size.Child) = (Model, _size, _view = new() { IsVisible = IsShown });
        _keys = new(_root, this);
        Model.PropertyChanged += (_, c) =>
        {
            if (c.PropertyName == nameof(Model.Hearing)) _keys.LastFocus = null;
            if (c.PropertyName == nameof(Model.Tab)) _keys.StartOver(); // another page, and what was pressed to come has gone
        };
    }

    private void Come()
    {
        if (IsShown) return; // it is said again and again
        Coming();
        IsShown = true;
        (_last, _sent, _left, _came) = ([], false, null, Clock());
        Model.InGameBar(true);
        Model.Appear();
        _view?.IsVisible = true;
        _keys?.StartOver();
        _timer.Start();
        Came?.Invoke();
    }

    /// <summary>Back to the game. Pressed twice in a hurry it is once: what closes Game Bar opens it too.</summary>
    public void GoAway()
    {
        if (!IsShown || Clock() - _left < Hurry) return;
        _left = Clock();
        Leave();
    }

    private void Go()
    {
        if (!IsShown) return;
        IsShown = false;
        _timer.Stop();
        _view?.IsVisible = false; // or it would go on asking for the focus, which is for the window now
        Model.Disappear();
        Model.InGameBar(false);
    }

    /// <summary>A finger presses what is under it. On nothing it does nothing.</summary>
    private void Touch(Point at)
    {
        if ((_root!.InputHitTest(at) as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not { IsEffectivelyEnabled: true } button) return;
        if (button.Focusable) button.Focus(NavigationMethod.Pointer);
        button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = button });
        button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Enter, Source = button });
    }

    /// <summary>Sends how it is now, if it is not as the last time and that one has arrived.</summary>
    internal void Look()
    {
        if (!IsShown || _picture is null) return;
        _keys!.Tick(); // what changes by itself is noticed when it does, and not at the next press
        if (_sent) return;
        _root!.UpdateLayout();
        _picture.Render(_root);
        var (width, height) = (_picture.PixelSize.Width, _picture.PixelSize.Height);
        var there = GCHandle.Alloc(_now, GCHandleType.Pinned);
        try { _picture.CopyPixels(new(_picture.PixelSize), there.AddrOfPinnedObject(), _now.Length, width * 4); }
        finally { there.Free(); }
        if (_now.AsSpan().SequenceEqual(_last)) return;
        if (_last.Length != _now.Length) _last = new byte[_now.Length];
        (_last, _now) = (_now, _last);
        _sent = true;
        _ = _show(width, height, _last);
    }

    bool IPadPlace.ChangeTab(int by) => Model.MoveTab(by);
    bool IPadPlace.Back() { Model.GoBackCommand.Execute(null); return true; }
    void IPadPlace.Play() { if (!Model.Hearing) Model.OpenAppCommand.Execute(null); }
    void IPadPlace.Talk() => Model.NoteCommand.Execute(null);
}
