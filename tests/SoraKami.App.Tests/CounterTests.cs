using Avalonia;
using Avalonia.Headless.XUnit;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>The FPS in a corner while playing.</summary>
public sealed class CounterTests : IDisposable
{
    private readonly Stage _s = new();
    private readonly CounterModel _model;
    private readonly CounterWindow _window;
    private PixelRect? _game = new(0, 0, 1000, 700);
    private TimeSpan _now = TimeSpan.FromMinutes(1);
    private bool _covered;

    public CounterTests()
    {
        _model = new(_s.Hub, a => a(), () => _covered) { Clock = () => _now };
        _window = new() { Game = () => _game, DataContext = _model };
    }

    public void Dispose() { _window.Close(); _s.Dispose(); }

    private void On(Corner corner = Corner.TopLeft) => _s.Hub.OverGame = new(Counter: true, Corner: corner);
    private void Play(double seconds, double fps)
    {
        _s.Handheld.Capable = fps;
        foreach (var frame in _s.Handheld.Play(seconds)) _s.Handheld.Draw(frame);
    }

    private void Measure() { Play(1.1, 60); _window.Look(); }

    [AvaloniaFact]
    public void Nobody_sees_it_until_they_ask_for_it_and_only_with_a_game_open()
    {
        _s.StartGame("Full");
        Assert.False(_model.Looks || _window.IsVisible);
        On();
        Assert.Equal((true, false), (_model.Looks, _window.IsVisible)); // nobody knows yet whether the game would stand it
        Measure();
        Assert.True(_window.IsVisible);
        _s.CloseGame();
        Assert.False(_model.Looks || _window.IsVisible);
        _s.StartGame("Full");
        Assert.False(_window.IsVisible); // it may be another one now
        Measure();
        Assert.True(_window.IsVisible);
        _s.Hub.OverGame = _s.Hub.OverGame with { Counter = false };
        Assert.False(_model.Looks || _window.IsVisible);
    }

    [AvaloniaFact]
    public void It_goes_away_when_something_else_is_in_front()
    {
        On();
        _s.StartGame("Full");
        void Seen(bool seen) { _window.Look(); Assert.Equal(seen, _window.IsVisible); }
        Measure();
        Seen(true);
        _s.Handheld.Running.Add(new(99, "/browser.exe", 1, true, true));
        Seen(false);
        _s.Handheld.Running.RemoveAt(1);
        Seen(true);
        _covered = true; // the panel, though Windows may say that the game is still in front
        Seen(false);
        _covered = false;
        _game = null; // put away
        Seen(false);
        _game = new(0, 0, 1000, 700);
        Seen(true);
        _s.Handheld.Screen = ScreenMode.Exclusive;
        Measure();
        Seen(false);
        _s.CloseGame();
        _s.StartGame("Full"); // and it never comes over it, not even at first
        Seen(false);
        Measure();
        Seen(false);
    }

    [AvaloniaFact]
    public void It_says_the_last_second_and_the_limit_and_when_it_falls_short()
    {
        On();
        _s.StartGame("Full");
        _window.Look();
        Assert.Equal(("–", "", false), (_model.Fps, _model.Limit, _model.Short));
        var game = _s.Hub.Active!;
        _s.Hub.SetPlan(game, new GamePlan(60, Auto: false));
        Play(2, 80);
        Assert.Equal(("60", "/ 60", false), (_model.Fps, _model.Limit, _model.Short));
        Shot("counter");
        Play(2, 48);
        Assert.Equal(("48", "/ 60", true), (_model.Fps, _model.Limit, _model.Short));
        Shot("counter-short");
        _now += CounterModel.Stale + TimeSpan.FromSeconds(1); // a loading screen
        _window.Look();
        Assert.Equal(("–", "/ 60", false), (_model.Fps, _model.Limit, _model.Short));
    }

    [AvaloniaFact]
    public void What_is_measured_with_the_panel_there_says_nothing_of_the_screen()
    {
        On();
        _s.Handheld.Screen = ScreenMode.Exclusive;
        _s.StartGame("Full");
        Measure();
        _covered = true; // the game has put itself away, and some go on drawing
        _s.Handheld.Screen = ScreenMode.Window;
        Measure();
        _covered = false;
        _window.Look();
        Assert.False(_window.IsVisible);
        Measure(); // now it is really so
        Assert.True(_window.IsVisible);
    }

    private void Shot(string name)
    {
        _window.Look();
        Assert.True(_window.IsVisible);
        if (Environment.GetEnvironmentVariable("SORAKAMI_SHOTS") is { Length: > 0 } folder) Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(_window)!.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    [AvaloniaTheory]
    [InlineData(Corner.TopLeft, 112, 62), InlineData(Corner.TopRight, 772, 62), InlineData(Corner.BottomLeft, 112, 498), InlineData(Corner.BottomRight, 772, 498)]
    public void It_is_in_its_corner_of_the_game_and_not_out_of_it(Corner corner, int x, int y)
    {
        _game = new(100, 50, 800, 500);
        On(corner);
        _s.StartGame("Full");
        Measure();
        Assert.Equal(new PixelPoint(x, y), _window.Position);
        Assert.True(_game.Value.Contains(new PixelRect(_window.Position, new PixelSize((int)_window.Width, (int)_window.Height))));
    }

    [AvaloniaFact]
    public void It_takes_nothing_from_the_game()
    {
        On();
        _s.StartGame("Full");
        Measure();
        Assert.True(_window.IsVisible);
        Assert.False(_window.IsActive || _window.ShowActivated || _window.Focusable || _window.IsHitTestVisible || _window.ShowInTaskbar);
        Assert.True(_window.Topmost);
        Assert.IsNotAssignableFrom<PadWindow>(_window); // that one reads the gamepad
    }

    [AvaloniaFact]
    public void It_is_turned_on_and_moved_with_the_gamepad()
    {
        _s.Show();
        _s.Main.ToSettingsCommand.Execute(null);
        _s.Settle();
        _s.Tap("Contador de FPS: no");
        _s.Tap("Abajo a la derecha");
        _s.Shot("settings-counter");
        using var later = new GameHub(_s.Handheld, []);
        Assert.Equal((true, Corner.BottomRight, ""), (later.OverGame.Counter, later.OverGame.Corner, _s.Main.Settings.Problems));
        _s.Tap("Contador de FPS: sí");
        Assert.False(_s.Hub.OverGame.Counter);
        _s.Handheld.Allowed = Permission.Missing;
        _s.Tap("Contador de FPS: no");
        Assert.StartsWith("Me falta el permiso de Windows para medir.", _s.Main.Settings.Problems);
    }

    [AvaloniaTheory, InlineData("""{"How":7}"""), InlineData("""{"Corner":-1}"""), InlineData("nothing"), InlineData("null")]
    public void What_somebody_else_wrote_there_does_no_harm(string saved)
    {
        File.WriteAllText(Path.Combine(_s.Handheld.DataFolder, "over-game.json"), saved);
        Assert.Equal(new OverGame(), _s.Hub.OverGame);
    }
}
