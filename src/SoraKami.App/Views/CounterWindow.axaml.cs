using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SoraKami.App.Models;
using SoraKami.Windows;

namespace SoraKami.App.Views;

/// <summary>
/// The FPS in a corner of the game. It is only to be looked at: it never comes to the front, and what is pressed or clicked is for the
/// game under it. It is not inside of the game either, which is what those who look for cheats do not like.
/// </summary>
public partial class CounterWindow : Window
{
    private readonly DispatcherTimer _looks = new() { Interval = TimeSpan.FromSeconds(.5) };
    private CounterModel? Model => DataContext as CounterModel;

    /// <summary>Where the game draws.</summary>
    internal Func<PixelRect?> Game { get; init; } = () => OperatingSystem.IsWindows() && FrontWindow.Inside(FrontWindow.Current()) is var (left, top, right, bottom)
        ? new PixelRect(left, top, right - left, bottom - top) : null;

    public CounterWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsWindows()) Win32Properties.AddWindowStylesCallback(this, (style, more) => (style, more | FrontWindow.OnlyToLookAt));
        _looks.Tick += (_, _) => Look();
        Closed += (_, _) => { if (Model is { } model) model.Changed -= Follow; _looks.Stop(); };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is not { } model) return;
        model.Changed += Follow;
        Follow();
    }

    private void Follow()
    {
        _looks.IsEnabled = Model?.Looks == true;
        Look();
    }

    internal void Look()
    {
        Model?.Look();
        if (Model is not { Seen: true } model || Game() is not { } game) { if (IsVisible) Hide(); return; }
        Place(game, model.Corner);
        if (IsVisible) return;
        Show();
        if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } me) FrontWindow.Reveal(me.Handle);
        Place(game, model.Corner); // it may have come out somewhere else
    }

    private void Place(PixelRect game, Corner corner)
    {
        if ((Screens.ScreenFromPoint(game.Center) ?? Screens.Primary) is not { } screen) return;
        game = game.Intersect(screen.Bounds); // a window may be bigger than what is seen of it
        int Pixels(double size) => (int)Math.Ceiling(size * screen.Scaling);
        int gap = Pixels(12);
        var at = new PixelPoint(
            corner is Corner.TopLeft or Corner.BottomLeft ? game.X + gap : game.Right - gap - Pixels(Width),
            corner is Corner.TopLeft or Corner.TopRight ? game.Y + gap : game.Bottom - gap - Pixels(Height));
        if (Position != at) Position = at;
    }
}
