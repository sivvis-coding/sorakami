using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>What the buttons that are not for moving do in a place.</summary>
public interface IPadPlace
{
    /// <returns>False if there is nowhere to go now.</returns>
    bool ChangeTab(int by);
    /// <summary>False if there is nowhere to go back to.</summary>
    bool Back();
    /// <summary>What Y is for: the player wants to say something.</summary>
    void Talk();
    /// <summary>What X is for: the player wants to play.</summary>
    void Play() { }
    /// <summary>What is pressed now is to choose it.</summary>
    bool Deaf => false;
}

/// <summary>Moves through what is on a screen with nothing but a gamepad, wherever its buttons come from.</summary>
public sealed class PadKeys
{
    private readonly TopLevel _on;
    private readonly IPadPlace _place;
    private IFocusManager? FocusManager => _on.FocusManager;
    /// <summary>There is one for the whole program, and it may be in another place: then it is as if there were none.</summary>
    private IInputElement? Focused => FocusManager?.GetFocusedElement() is Visual v && Mine(TopLevel.GetTopLevel(v)) ? (IInputElement)v : null;
    // The menu of a text box is a place of its own, on top of this one.
    private bool Mine(TopLevel? place) => place == _on || place is PopupRoot menu && menu.ParentTopLevel == _on;
    /// <summary>Null means "start at the top".</summary>
    internal Point? LastFocus { get; set; }
    private ScrollViewer? _page; // the one that was on, if it was on any
    private (object?, object?) _there; // what A would press
    private TimeSpan? _changed; // when that became another thing by itself, and not because the player went to it

    /// <summary>Two quick presses are one decision: the second must not fall on what the first has put there.</summary>
    internal static readonly TimeSpan Blink = TimeSpan.FromSeconds(.4);

    static PadKeys()
    {
        static void WithHalo(Control _, RequestBringIntoViewEventArgs e) => e.TargetRect = e.TargetRect.Inflate(16);
        Control.RequestBringIntoViewEvent.AddClassHandler<Button>(WithHalo);
        Control.RequestBringIntoViewEvent.AddClassHandler<TextBox>(WithHalo);
    }

    public PadKeys(TopLevel on, IPadPlace place)
    {
        (_on, _place) = (on, place);
        on.AddHandler(InputElement.KeyDownEvent, Shortcuts, RoutingStrategies.Tunnel);
        on.AddHandler(InputElement.GotFocusEvent, (_, e) => { if (e.Source is Visual v) (LastFocus, _page) = (Center(v), Page(v)); }, RoutingStrategies.Bubble, handledEventsToo: true);
        // A long message at the bottom takes its place from the page, and what was chosen may be right there.
        on.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) => { if (e.ViewportDelta.Y < 0) Dispatcher.UIThread.Post(() => (Focused as Control)?.BringIntoView()); });
        // Lists are rebuilt after each action. Never leave the gamepad without a place to be.
        on.LayoutUpdated += (_, _) => KeepFocus();
    }

    internal Func<TimeSpan> Clock { get; set; } = () => Stopwatch.GetElapsedTime(0);

    internal void Tick(params IEnumerable<Pad> pressed)
    {
        var now = Clock();
        (object?, object?) There() => Focused is var here ? (here, (here as ContentControl)?.Content) : default;
        void Look() { if (There() is var there && !Equals(there, _there)) (_there, _changed) = (there, now); }
        Look();
        foreach (var button in pressed)
        {
            if (button == Pad.A && now - _changed < Blink) continue;
            Press(button);
            if (button == Pad.A) Look(); else (_there, _changed) = (There(), null);
        }
    }

    internal void Press(Pad button)
    {
        if (_place.Deaf) return;
        KeepFocus();
        switch (button)
        {
            case Pad.LB: MoveTab(-1); return;
            case Pad.RB: MoveTab(1); return;
            case Pad.B: _place.Back(); return;
            // On the keyboard that Windows puts on the screen, these two are the space and the one that deletes.
            case Pad.Y: if (!Writing) _place.Talk(); return;
            case Pad.X: if (!Writing) _place.Play(); return;
        }
        // On a list the choice is already made by being there: A goes on to what can be done with it.
        if (button == Pad.A && Focused is ListBoxItem chosen)
        {
            chosen.FindAncestorOfType<UserControl>()?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("main") && b.IsEffectivelyVisible)?.Focus(NavigationMethod.Directional);
            return;
        }
        // Everything else becomes the same key a keyboard would send, so there is only one way in.
        Key? key = button switch { Pad.Up => Key.Up, Pad.Down => Key.Down, Pad.Left => Key.Left, Pad.Right => Key.Right, Pad.A => Key.Enter, _ => null };
        if (key is not { } k) return;
        var target = Focused as Interactive ?? _on;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = k, Source = target });
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = k, Source = target });
    }

    /// <summary>What the right stick does: moves what does not fit, there where the gamepad is or, if that is all in sight, in the biggest place.</summary>
    internal void Scroll(double by)
    {
        static bool Moves(ScrollViewer s) => s.IsEffectivelyVisible && s.Extent.Height > s.Viewport.Height + 1;
        var place = (Focused as Visual)?.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(Moves)
            ?? _on.GetVisualDescendants().OfType<ScrollViewer>().Where(Moves).MaxBy(s => s.Bounds.Width * s.Bounds.Height);
        if (place is not null) place.Offset += new Vector(0, by);
    }

    private bool Writing => Focused is TextBox { IsReadOnly: false };

    private void Shortcuts(object? sender, KeyEventArgs e)
    {
        if (_place.Deaf) { e.Handled = true; return; }
        bool writing = Writing;
        if (e.Key == Key.Escape) e.Handled = _place.Back();
        else if (!writing && e.Key is Key.Q or Key.PageUp) { MoveTab(-1); e.Handled = true; }
        else if (!writing && e.Key is Key.E or Key.PageDown) { MoveTab(1); e.Handled = true; }
        else if (!writing && e.Key is Key.Y) { _place.Talk(); e.Handled = true; }
        else if (!writing && e.Key is Key.X) { _place.Play(); e.Handled = true; }
        // The rest of a page that does not fit goes before the buttons that are always there below it, though they are nearer.
        else if (e.Key is Key.Up or Key.Down && Focused is Button at && at.FindAncestorOfType<ScrollViewer>() is { } page
            && FocusManager!.FindNextElement(e.Key == Key.Up ? NavigationDirection.Up : NavigationDirection.Down, new() { SearchRoot = page, IgnoreOcclusivity = true }) is { } next && next != at)
            e.Handled = next.Focus(NavigationMethod.Directional);
    }

    private void MoveTab(int by)
    {
        if (_place.ChangeTab(by)) StartOver();
    }

    /// <summary>What is on the screen is for something else now, even if there are buttons that are still there.</summary>
    public void StartOver()
    {
        LastFocus = null;
        if (Focused is not null) FocusManager?.Focus(null);
        Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Background); // even if nothing has moved
    }

    internal void KeepFocus()
    {
        if (Focused is InputElement { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } and not TopLevel and var here)
        {
            (LastFocus, _page) = (Center(here), Page(here)); // it may have moved
            return;
        }
        var nearest = _on.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or ListBoxItem or TextBox && c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && c.Bounds.Width > 0)
            .Where(c => c is not Button { TemplatedParent: not null }) // parts of scroll bars and the like
            .OrderBy(c => LastFocus is not null && _page is not null && Page(c) != _page) // the tabs may be closer than what is left on it
            .ThenBy(c => LastFocus is { } last ? Distance(Center(c), last) : Top(c)).ThenBy(c => Center(c).X).FirstOrDefault();
        nearest?.Focus(NavigationMethod.Directional);
    }

    private static ScrollViewer? Page(Visual v) => v.GetVisualAncestors().OfType<ScrollViewer>().LastOrDefault();
    private Point Center(Visual v) => v.TranslatePoint(new(v.Bounds.Width / 2, v.Bounds.Height / 2), _on) ?? default;
    // The tabs are at the top of everything, but nobody comes to press them. Nor what is only there to read more.
    private double Top(Control c) => c.Classes.Contains("aside") || c.GetVisualAncestors().OfType<Control>().Any(a => a.Classes.Contains("tabs")) ? double.MaxValue : Math.Round(Center(c).Y / 20);
    private static double Distance(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
