using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Games;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>The panel inside Game Bar, with a widget that only counts what it is sent.</summary>
public sealed class GameBarTests
{
    private sealed class Bar : IDisposable
    {
        public Stage S { get; } = new();
        public GameBarPanel Panel { get; }
        public WidgetModel Model { get; }
        public List<(int Width, int Height, byte[] Picture)> Pictures { get; } = [];
        public int Left, Came, Opened;
        public Action? Coming;
        public bool Answers = true;
        private readonly Window _root = new() { WindowDecorations = WindowDecorations.None, Width = 640, Height = 480 };

        /// <param name="window">Painted in a window, which is seen, to compare.</param>
        public Bar(bool game = true, bool window = false, bool claude = false)
        {
            if (claude) SafeFile.Write(Path.Combine(S.Handheld.DataFolder, "assistant.json"), new AssistantChoice(Agreed: true));
            if (game) S.StartGame("Full");
            GameBarPanel? panel = null;
            Model = new(S.Hub, S.Voice, a => Avalonia.Threading.Dispatcher.UIThread.Post(a), () => panel!.GoAway(), () => Opened++);
            Panel = panel = new((w, h, p) => { Pictures.Add((w, h, p.ToArray())); return Task.CompletedTask; }, () =>
            {
                _root.Show();
                return window ? _root : GameBarPanel.Ready(new(_root.PlatformImpl!)); // with a place of 640 × 480, as in Windows
            }) { Model = Model, Coming = () => { Came++; Coming?.Invoke(); }, Leave = () => Left++ };
        }
        public void Say(PanelSays what, int a = 0, int b = 0, int c = 0) { Panel.Say(new(what, (short)a, (short)b, (short)c)); S.Settle(); Look(); }
        public void Look() { if (Answers) Panel.Say(new(PanelSays.Got)); Panel.Look(); }
        public void Come() { Say(PanelSays.Size, 705, 1080, 150); Say(PanelSays.Shown); }
        public void Press(params Pad[] pads) { foreach (var p in pads) Say(PanelSays.Press, (int)p); }
        public T Find<T>(Func<T, bool> which) where T : Control => Panel.Root!.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && which(c));
        public Button Button(string says) => Find<Button>(b => b.Content as string == says);
        public object? Focused => (Panel.Root!.FocusManager!.GetFocusedElement() as Button)?.Content;
        public void Touch(Control c)
        {
            Point At() => c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), Panel.Root!)!.Value;
            S.Until(() => Panel.Root!.InputHitTest(At()) is Visual hit && (hit == c || c.IsVisualAncestorOf(hit))); // what has just come is not there to be touched until it has been painted
            Say(PanelSays.Tap, (int)At().X, (int)At().Y);
        }
        private readonly List<Window> _others = [];
        /// <summary>In Xbox mode, with the two windows.</summary>
        /// <param name="late">Game Bar has no time to come. If not it has plenty, because the first picture is slow.</param>
        public (Sizes Sizes, WidgetWindow Small, MainWindow Whole) Xbox(MainWindow? whole = null, bool late = false)
        {
            (S.Handheld.InXboxMode, S.Handheld.OpensFromGameBar) = (true, true);
            var small = new WidgetWindow { DataContext = Model, Front = () => 5, GiveBack = _ => { } };
            _others.Add(small);
            if (whole is null) _others.Add(whole = new());
            var sizes = new Sizes(S.Hub, small, whole) { Bar = Panel, Game = () => 5, Patience = late ? TimeSpan.FromMilliseconds(50) : TimeSpan.FromMinutes(5) };
            Coming = sizes.GiveWay;
            return (sizes, small, whole);
        }
        public void Dispose() { Say(PanelSays.Hidden); _others.ForEach(w => w.Close()); _root.Close(); S.Dispose(); }
    }

    [AvaloniaFact]
    public void It_is_the_same_panel_and_is_sent_when_it_changes()
    {
        using var b = new Bar();
        b.Come();
        var (width, height, picture) = b.Pictures[^1];
        Assert.Equal((705, 1080, 705 * 1080 * 4), (width, height, picture.Length));
        Assert.All(Enumerable.Range(0, 705 * 1080).Where(i => i % 997 == 0), i => Assert.Equal(255, picture[i * 4 + 3])); // nothing of the game shows through
        Assert.True(picture.Chunk(4).Select(p => (p[0], p[1], p[2])).Distinct().Count() > 20);
        b.Button("Abrir SoraKami");
        int sent = b.Pictures.Count;
        for (int i = 0; i < 5; i++) b.Look();
        Assert.Equal(sent, b.Pictures.Count);
        b.Press(Pad.Down);
        Assert.True(b.Pictures.Count > sent); // another button is lit
    }

    /// <summary>What is changed while playing is there without moving anything, in the size that the widget asks for.</summary>
    [AvaloniaFact]
    public void The_first_page_is_all_in_sight()
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, 720, 516, 150); // 480 × 400, less the button for Claude
        b.Say(PanelSays.Shown);
        var page = b.Find<ScrollViewer>(_ => true);
        Assert.True(page.Extent.Height <= page.Viewport.Height, $"{page.Extent.Height} in {page.Viewport.Height}");
        foreach (var what in new[] { "Rendimiento", "Calidad", "30", "60", "Trofeos", "Voz", "Contador: no", "Abrir SoraKami" }) b.Button(what);
        Assert.Equal("Rendimiento", b.Focused);
        b.Press(Pad.Down, Pad.Down, Pad.Down);
        Assert.Equal("Abrir SoraKami", b.Focused);
    }

    [AvaloniaFact]
    public void B_goes_from_a_page_to_the_first_one_and_then_to_the_game()
    {
        using var b = new Bar();
        b.Come();
        b.Touch(b.Button("Trofeos"));
        Assert.True(b.Model.OnTrophies);
        b.Press(Pad.B);
        Assert.Equal((true, 0), (b.Model.OnHome, b.Left));
        b.Press(Pad.B);
        Assert.Equal(1, b.Left);
    }

    /// <summary>What has been pressed to go to a page is not there any more, and what is near is for something else.</summary>
    [AvaloniaTheory, InlineData("Trofeos", "Ya lo tengo"), InlineData("Voz", "Hablar")]
    public void Each_page_starts_on_what_it_is_for(string page, string on)
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, 720, 516, 150);
        b.Say(PanelSays.Shown);
        for (int i = 0; i < 10 && b.Focused as string != page; i++) b.Press(b.Focused as string == "Trofeos" ? Pad.Right : Pad.Down);
        Assert.Equal(page, b.Focused);
        b.Press(Pad.A);
        Assert.Equal(on, b.Focused);
        b.Press(Pad.B);
        Assert.Equal("Rendimiento", b.Focused);
    }

    /// <summary>As with B: it does not go on by itself, and is not said over the game.</summary>
    [AvaloniaFact]
    public void Going_back_with_a_finger_stops_what_is_going_on()
    {
        using var b = new Bar(claude: true);
        using var answer = new ManualResetEventSlim();
        b.S.Handheld.Voice.Says = "¿Por qué va a tirones?";
        b.S.Handheld.ClaudeWrites = _ => { answer.Wait(); return DemoHandheld.Answering("Por la gráfica."); };
        b.Model.Assistant.Blink = TimeSpan.Zero; // or a quick test touches before its time
        b.Come();
        b.Touch(b.Button("Voz"));
        b.Touch(b.Button("Hablar"));
        b.S.Until(() => b.Model.Assistant.Thinking);
        b.Look();
        b.Touch(b.Button("Volver"));
        Assert.Equal((false, true, 0), (b.Model.Assistant.Thinking, b.Model.OnAssistant, b.Left));
        answer.Set();
        b.S.Until(() => b.S.Handheld.Claudes == 0);
        Assert.Empty(b.S.Handheld.Mouth.Said);
        b.Look();
        b.Touch(b.Button("Volver"));
        Assert.True(b.Model.OnHome);
    }

    [AvaloniaFact]
    public void What_is_wrong_is_said_there_and_can_be_read_whole()
    {
        using var b = new Bar();
        b.S.Handheld.Allowed = Permission.Missing;
        b.Say(PanelSays.Size, 720, 516, 150);
        b.Say(PanelSays.Shown);
        var fps = b.Model.Game!.Performance;
        Assert.StartsWith("Me falta el permiso de Windows", fps.Short);
        b.Find<TextBlock>(t => t.Text == fps.Short);
        (b.S.Handheld.Allowed, b.S.Handheld.Deaf, b.S.Handheld.Screen, b.S.Handheld.Capable) = (Permission.Granted, true, ScreenMode.Window, 110);
        b.S.Hub.SetPlan(b.Model.Game.Game, new(60));
        b.S.Hub.PanelOpen = false;
        b.S.Hub.Session!.Here();
        foreach (var f in b.S.Handheld.Play(20)) b.S.Hub.Session.Add(f);
        b.S.Settle(); b.Look();
        Assert.Equal(("Este juego no hace caso al límite", $"{fps.Detail} {fps.ModeText}"), (fps.Headline, fps.Short)); // what is wrong does not take the place of what to press
        b.Touch(b.Button("Ver más"));
        Assert.Equal(fps.Short, b.Model.Toast);
        b.Say(PanelSays.Hidden);
        b.Say(PanelSays.Shown);
        b.Button("Ver más");
        Assert.Equal("Rendimiento", b.Focused); // nobody comes to press that one
    }

    /// <summary>It comes by itself, and somebody may be about to touch what is below.</summary>
    [AvaloniaFact]
    public void Putting_the_limit_back_moves_nothing()
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, 720, 516, 150);
        b.Say(PanelSays.Shown);
        b.Touch(b.Button("60"));
        double Place(string says) => b.Button(says).TranslatePoint(default, b.Panel.Root!)!.Value.Y;
        var before = (Place("Rendimiento"), Place("Abrir SoraKami"));
        b.S.Handheld.Amd.State = b.S.Handheld.Amd.State with { Cap = new(true, 200) };
        foreach (var f in b.S.Handheld.Play(20)) b.S.Hub.Session!.Add(f);
        b.S.Settle(); b.Look();
        var back = b.Button("Volver a ponerlo");
        Assert.Equal(before, (Place("Rendimiento"), Place("Abrir SoraKami")));
        b.Touch(back);
        Assert.Equal(60, b.S.Hub.Session!.State.Cap);
    }

    /// <summary>The corner with the FPS goes and comes at once, and is remembered.</summary>
    [AvaloniaFact]
    public void The_counter_is_taken_off_from_there()
    {
        using var b = new Bar();
        b.S.Hub.OverGame = new(Counter: true);
        b.Come();
        b.Touch(b.Button("Contador: sí"));
        Assert.False(b.S.Hub.OverGame.Counter);
        b.Touch(b.Button("Contador: no"));
        Assert.True(b.S.Hub.OverGame.Counter);
    }

    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public void SoraKami_is_one_press_away(bool touch)
    {
        using var b = new Bar();
        b.Come();
        if (touch) b.Touch(b.Button("Abrir SoraKami")); else b.Press(Pad.X);
        Assert.Equal(1, b.Opened);
    }

    /// <summary>Whatever the size of the letters in Windows, it is what would be seen in a window.</summary>
    [AvaloniaTheory, InlineData(100), InlineData(150), InlineData(200)]
    public void The_picture_is_what_would_be_seen(int scale)
    {
        using var b = new Bar(window: true);
        b.Say(PanelSays.Size, 470 * scale / 100, 600 * scale / 100, scale);
        b.Say(PanelSays.Shown);
        b.Press(Pad.Down);
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var seen = b.Panel.Root is Window w ? Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)! : throw new InvalidOperationException();
        var (width, height, picture) = b.Pictures[^1];
        Assert.Equal(new(width, height), seen.PixelSize);
        var window = new byte[picture.Length];
        using (var bits = seen.Lock()) for (int y = 0; y < height; y++) System.Runtime.InteropServices.Marshal.Copy(bits.Address + y * bits.RowBytes, window, y * width * 4, width * 4);
        int apart = Enumerable.Range(0, width * height).Count(i => Math.Abs(window[i * 4 + 1] - picture[i * 4 + 1]) > 40); // green is in the middle in any order
        Assert.True(apart < width * height / 200, $"{apart} of {width * height}");
    }

    /// <summary>A slow widget is not left behind with old pictures.</summary>
    [AvaloniaFact]
    public void The_next_picture_waits_for_the_last_one_to_arrive()
    {
        using var b = new Bar { Answers = false };
        b.Come();
        Assert.Single(b.Pictures);
        b.Press(Pad.Down, Pad.Down);
        Assert.Single(b.Pictures);
        b.Answers = true;
        b.Look();
        Assert.Equal(2, b.Pictures.Count);
    }

    [AvaloniaFact]
    public void The_gamepad_picks_the_FPS_and_B_goes_back_to_the_game()
    {
        using var b = new Bar();
        b.Come();
        var now = TimeSpan.Zero;
        b.Panel.Keys!.Clock = () => now += TimeSpan.FromSeconds(1); // without hurry
        string[] pace = ["30", "40", "60", "120"];
        for (int i = 0; i < 10 && !pace.Contains(b.Focused); i++) b.Press(Pad.Down);
        for (int i = 0; i < 4 && b.Focused as string != "40"; i++) b.Press(Array.IndexOf(pace, b.Focused) < 1 ? Pad.Right : Pad.Left);
        Assert.Equal("40", b.Focused);
        b.Press(Pad.A);
        Assert.Equal(40, b.S.Hub.Session!.State.Plan.Target);
        Assert.Equal(0, b.Left);
        b.Press(Pad.B);
        Assert.Equal(1, b.Left);
    }

    [AvaloniaFact]
    public void The_tabs_change_as_in_the_window()
    {
        using var b = new Bar();
        b.Come();
        b.Press(Pad.RB);
        Assert.True(b.Model.OnTrophies);
        b.Press(Pad.LB, Pad.LB);
        Assert.True(b.Model.OnAssistant);
    }

    [AvaloniaFact]
    public void A_finger_presses_what_is_under_it_and_nothing_else()
    {
        using var b = new Bar();
        b.Come();
        b.Say(PanelSays.Tap, 1, 1);
        b.Say(PanelSays.Tap, -500, 30000);
        Assert.Null(b.S.Hub.Session!.State.Plan.Target);
        b.Touch(b.Button("60"));
        Assert.Equal(60, b.S.Hub.Session.State.Plan.Target);
        b.Touch(b.Button("Trofeos"));
        b.Touch(b.Button("Volver"));
        Assert.Equal((true, 0), (b.Model.OnHome, b.Left));
    }

    [AvaloniaFact]
    public void What_does_not_fit_is_reached_by_scrolling()
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, 480, 200, 100);
        b.Say(PanelSays.Shown);
        var page = b.Panel.Root!.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.IsEffectivelyVisible && s.Extent.Height > s.Viewport.Height + 1);
        b.Say(PanelSays.Scroll, 120);
        Assert.Equal(120, page.Offset.Y, 1.0);
    }

    /// <summary>In a narrow one it is smaller, and not cut.</summary>
    [AvaloniaTheory, InlineData(705, 1080, 150, 470), InlineData(300, 600, 100, 470), InlineData(900, 900, 150, 600)]
    public void It_takes_the_size_of_the_widget(int width, int height, int scale, double units)
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, width, height, scale);
        b.Say(PanelSays.Shown);
        Assert.Equal((width, height), (b.Pictures[^1].Width, b.Pictures[^1].Height));
        Assert.Equal(units, b.Panel.Root!.GetVisualDescendants().OfType<BarView>().Single().Bounds.Width, 1.5); // whole dots
    }

    [AvaloniaTheory, InlineData(0, 0, 100), InlineData(-5, 900, 100), InlineData(30000, 900, 100), InlineData(700, 900, 0), InlineData(700, 900, -100)]
    public void A_size_that_cannot_be_is_not_heeded(int width, int height, int scale)
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, width, height, scale);
        b.Say(PanelSays.Shown);
        b.Press(Pad.A, Pad.Down);
        Assert.Empty(b.Pictures);
        b.Come();
        Assert.NotEmpty(b.Pictures);
    }

    [AvaloniaFact]
    public void It_comes_once_and_the_window_goes()
    {
        using var b = new Bar();
        b.Come();
        b.Say(PanelSays.Shown);
        b.Say(PanelSays.Shown);
        Assert.Equal((1, true, true), (b.Came, b.S.Hub.PanelOpen, b.S.Hub.InGameBar));
        b.Say(PanelSays.Hidden);
        Assert.Equal((false, false, false), (b.Panel.IsShown, b.S.Hub.PanelOpen, b.S.Hub.InGameBar));
        int sent = b.Pictures.Count;
        b.Press(Pad.Down, Pad.A);
        Assert.Equal(sent, b.Pictures.Count);
        b.Say(PanelSays.Shown); // and here it is again, as it is now
        Assert.True(b.Pictures.Count > sent);
    }

    [AvaloniaFact]
    public void What_Game_Bar_does_as_it_brings_it_does_not_cut_who_has_called_it_to_talk()
    {
        using var b = new Bar();
        var now = TimeSpan.Zero;
        b.Panel.Clock = () => now;
        b.S.Handheld.Voice.Speed = 1;
        foreach (var later in new[] { TimeSpan.Zero, TimeSpan.FromMinutes(1) }) // and each time that it comes
        {
            now = later;
            b.Come();
            b.Press(Pad.Y);
            b.S.Until(() => b.S.Handheld.Voice.IsOpen);
            now += TimeSpan.FromMilliseconds(85);
            b.Say(PanelSays.Away);
            Assert.True(b.Model.Hearing);
            now += GameBarPanel.Settling;
            b.Say(PanelSays.Away); // now they have gone
            Assert.False(b.Model.Hearing);
            b.Say(PanelSays.Hidden);
        }
    }

    [AvaloniaTheory, InlineData(PanelSays.Hidden), InlineData(PanelSays.Away)]
    public void Nobody_is_listened_to_once_it_is_not_looked_at(PanelSays goes)
    {
        using var b = new Bar();
        var now = TimeSpan.Zero;
        b.Panel.Clock = () => now;
        b.Come();
        now += GameBarPanel.Settling;
        b.S.Handheld.Voice.Speed = 1;
        b.Press(Pad.Y);
        b.S.Until(() => b.S.Handheld.Voice.IsOpen);
        Assert.True(b.Model.Hearing);
        b.Say(goes);
        Assert.False(b.Model.Hearing);
        b.S.Until(() => !b.S.Handheld.Voice.IsOpen);
        Assert.Empty(b.S.Hub.Reports.Pending());
    }

    /// <summary>Whatever place Windows has for it.</summary>
    [AvaloniaFact]
    public void Nothing_in_it_is_cut()
    {
        using var b = new Bar();
        b.Come();
        Assert.Equal(new(705, 1080), b.Panel.Root!.Bounds.Size);
        foreach (var t in b.Panel.Root.GetVisualDescendants().OfType<TextBlock>().Where(t => t is { IsEffectivelyVisible: true, TextWrapping: Avalonia.Media.TextWrapping.NoWrap }))
            Assert.True(t.TextLayout.Width <= t.Bounds.Width + 1, $"{t.Text}: {t.TextLayout.Width} in {t.Bounds.Width}");
    }

    /// <summary>What was there before was not pressed by mistake: it has been there for a while.</summary>
    [AvaloniaFact]
    public void The_first_press_counts()
    {
        using var b = new Bar();
        b.Come();
        var now = b.Panel.Keys!.Clock();
        b.Panel.Keys!.Clock = () => now;
        b.Look();
        now += TimeSpan.FromSeconds(1);
        var pressed = 0;
        ((Button)b.Panel.Root!.FocusManager!.GetFocusedElement()!).Click += (_, _) => pressed++;
        b.Press(Pad.A);
        Assert.Equal(1, pressed);
    }

    /// <summary>The widget may have been there before, or be there still, out of sight.</summary>
    [AvaloniaFact]
    public void The_window_has_the_focus_when_this_is_not_seen()
    {
        using var b = new Bar();
        b.Say(PanelSays.Size, 705, 1080, 150);
        b.Say(PanelSays.Shown);
        b.Say(PanelSays.Hidden);
        var window = new WidgetWindow { DataContext = b.Model };
        window.Bring();
        b.S.Settle();
        b.S.Handheld.Voice.Speed = 1;
        foreach (var pad in new[] { Pad.RB, Pad.RB, Pad.A, Pad.Y, Pad.B, Pad.LB, Pad.Down })
        {
            window.Press(pad);
            b.S.Settle();
            b.Panel.Look();
            TopLevel? Where() => window.FocusManager!.GetFocusedElement() is Visual v ? TopLevel.GetTopLevel(v) : null;
            b.S.Until(() => Where() is not null); // a page that has just come takes a moment
            Assert.Same(window, Where());
        }
        window.Leave();
        b.Say(PanelSays.Shown);
        b.Press(Pad.Down);
        Assert.Same(b.Panel.Root, TopLevel.GetTopLevel(b.Panel.Root!.FocusManager!.GetFocusedElement() as Visual));
        window.Close();
    }

    /// <summary>There is one panel: the buttons that call it find it there.</summary>
    [AvaloniaFact]
    public void Calling_it_is_for_the_one_that_is_seen()
    {
        using var b = new Bar();
        var (small, whole) = (new WidgetWindow { DataContext = b.Model }, new MainWindow());
        var sizes = new Sizes(b.S.Hub, small, whole) { Bar = b.Panel };
        b.Come();
        Assert.Null(sizes.Call(CallFor.Talk));
        Assert.True(b.Model.OnAssistant);
        Assert.Equal((0, false), (b.Left, small.IsVisible));
        Assert.Null(sizes.Call(CallFor.Open));
        Assert.Equal((1, false), (b.Left, small.IsVisible));
        b.Say(PanelSays.Hidden);
        Assert.Same(small, sizes.Call(CallFor.Open));
        Assert.True(small.IsVisible);
        small.Close();
        whole.Close();
    }

    /// <summary>The clocks only go on while nobody holds the thread of the screen, which <see cref="Stage.Until"/> does.</summary>
    private static async Task Wait(Bar b, Func<bool> done, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(done))] string? what = null)
    {
        for (var clock = System.Diagnostics.Stopwatch.StartNew(); !done(); b.S.Settle())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(20)) Assert.Fail($"It never came to be: {what}");
            await Task.Delay(10);
        }
    }

    /// <summary>There a window of ours hides the game, so the buttons ask Game Bar for the panel (#68).</summary>
    [AvaloniaTheory, InlineData(CallFor.Open), InlineData(CallFor.Talk)]
    public void In_Xbox_mode_the_buttons_bring_it_inside_Game_Bar(CallFor what)
    {
        using var b = new Bar();
        var (sizes, small, whole) = b.Xbox();
        int asked = 0, came = 0;
        b.S.Handheld.ShowsWidget = () => asked++;
        sizes.CameInBar += () => came++;
        b.Say(PanelSays.Size, 705, 1080, 150);
        Assert.Null(sizes.Call(what));
        Assert.Null(sizes.Call(what)); // in a hurry: asking twice could close it
        Assert.Equal((1, 0, false, false), (asked, came, small.IsVisible, b.Model.OnAssistant));
        b.Come();
        Assert.Equal((1, false, what == CallFor.Talk), (came, small.IsVisible, b.Model.OnAssistant));
        if (what == CallFor.Talk) return;
        Assert.Null(sizes.Call(what)); // and away with it
        Assert.Equal((1, 1), (asked, b.Left));
        b.Say(PanelSays.Hidden);
        b.Say(PanelSays.Shown); // by themselves, with the button of Xbox
        Assert.Equal(1, came);
    }

    /// <summary>Whoever calls gets one, and knows why the game is not seen.</summary>
    [AvaloniaFact]
    public void If_Game_Bar_does_not_bring_it_the_window_comes()
    {
        using var b = new Bar();
        var (sizes, small, whole) = b.Xbox();
        int asked = 0;
        b.S.Handheld.ShowsWidget = () => { asked++; throw new SoraKami.Games.PlayerException("Falta Game Bar."); };
        sizes.Call(CallFor.Open);
        Assert.True(small.IsVisible);
        Assert.StartsWith("Falta Game Bar. En modo Xbox, Windows esconde el juego", b.Model.Toast);
        small.Leave();
        Assert.Same(small, sizes.Call(CallFor.Open)); // without waiting for it again
        small.Leave();
        b.Come(); // by themselves: it does work
        Assert.Equal((1, 1), (asked, b.Came));
        b.Say(PanelSays.Hidden);
        b.S.Handheld.ShowsWidget = () => asked++;
        Assert.Null(sizes.Call(CallFor.Open));
        Assert.Equal((2, false), (asked, small.IsVisible));
    }

    [AvaloniaTheory, InlineData(false, true, "0.5.0.0", false), InlineData(true, false, "0.5.0.0", true), InlineData(true, true, "0.4.2.0", true), InlineData(true, true, null, true)]
    public void Without_it_or_on_the_desktop_the_window_comes_as_always(bool xbox, bool wanted, string? widget, bool told)
    {
        using var b = new Bar();
        var (sizes, small, whole) = b.Xbox();
        (b.S.Handheld.InXboxMode, b.S.Handheld.OpensFromGameBar, b.S.Handheld.Widget) = (xbox, wanted, widget is null ? null : new(widget));
        b.S.Handheld.ShowsWidget = () => Assert.Fail("It has been asked for");
        for (int i = 0; i < 2; i++)
        {
            Assert.Same(small, sizes.Call(CallFor.Open));
            Assert.Equal(told && i == 0, b.Model.Toast.StartsWith("Para ver el juego detrás")); // once is enough
            small.Leave();
        }
    }

    /// <summary>What they called for is done wherever it comes, they know why it is there, and if Game Bar comes late they go on.</summary>
    [AvaloniaFact]
    public async Task If_Game_Bar_takes_too_long_the_window_does_what_they_called_for()
    {
        using var b = new Bar();
        var (sizes, small, whole) = b.Xbox(late: true);
        var instead = new List<Window>();
        sizes.CameInstead += instead.Add;
        b.S.Hub.OverGame = new(Comes.Small, LastWhole: true);
        sizes.Call(CallFor.Talk);
        Assert.False(small.IsVisible);
        await Wait(b, () => small.IsVisible);
        Assert.Equal((small, true), (Assert.Single(instead), b.Model.OnAssistant));
        Assert.StartsWith("Game Bar no me ha sacado.", b.Model.Toast);
        Assert.True(b.S.Hub.OverGame.LastWhole); // to talk says nothing of the size that they like
        b.Model.Go(new(true, null));
        Assert.True(b.Model.OnTrophies);
        b.Come();
        Assert.Equal((false, true), (small.IsVisible, b.Model.OnTrophies));
    }

    /// <summary>That is not Game Bar failing: with the next game it is asked again.</summary>
    [AvaloniaFact]
    public async Task If_the_game_closes_meanwhile_the_whole_window_comes()
    {
        using var b = new Bar();
        var (sizes, small, whole) = b.Xbox(late: true);
        int asked = 0;
        b.S.Handheld.ShowsWidget = () => asked++;
        sizes.Call(CallFor.Open);
        b.S.CloseGame();
        await Wait(b, () => whole.IsVisible);
        Assert.Equal((true, false), (whole.IsVisible, small.IsVisible));
        whole.Hide();
        b.S.StartGame("Full");
        Assert.Null(sizes.Call(CallFor.Open));
        Assert.Equal(2, asked);
        b.Come();
    }

    [AvaloniaFact]
    public void The_words_of_Windows_go_last()
    {
        using var b = new Bar();
        b.Model.HidesTheGame("Ábrela con el botón Xbox. Detalle técnico: Access denied");
        Assert.EndsWith("Con «Volver» lo recuperas. Detalle técnico: Access denied", b.Model.Toast);
    }

    /// <summary>From the whole window, on where they were.</summary>
    [AvaloniaFact]
    public void Making_it_small_in_Xbox_mode_is_for_Game_Bar_too()
    {
        using var b = new Bar();
        b.S.Show();
        var (sizes, small, _) = b.Xbox((MainWindow)b.S.Window!);
        var asked = 0;
        b.S.Handheld.ShowsWidget = () => asked++;
        sizes.CameInBar += () => Assert.Fail("Nobody has called with the buttons");
        b.S.Hub.OverGame = new(Comes.Small, LastWhole: true);
        sizes.Shrink();
        Assert.Equal((1, false, false), (asked, small.IsVisible, b.S.Window!.IsVisible));
        b.Come();
        Assert.Equal((true, false), (b.Panel.IsShown, b.S.Hub.OverGame.LastWhole));
        sizes.Grow();
        Assert.True(b.S.Window.IsVisible);
        sizes.Shrink(); // before Game Bar has gone: the panel is still there
        Assert.Equal((1, false, false), (asked, small.IsVisible, b.S.Window.IsVisible));
    }

    /// <summary>The microphone is opened by a call, once, and never by the panel coming (#68).</summary>
    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public async Task If_Game_Bar_comes_late_nobody_is_listened_to(bool there)
    {
        using var b = new Bar();
        var (sizes, small, _) = b.Xbox(late: true);
        b.S.Handheld.Voice.Speed = 1;
        b.Model.TalkNow(); // the first time it says what is sent
        sizes.Call(CallFor.Talk);
        await Wait(b, () => small.IsVisible);
        b.S.Until(() => b.Model.Hearing && b.S.Handheld.Voice.IsOpen);
        if (!there) small.Leave();
        b.Come();
        Assert.Equal((false, false), (small.IsVisible, b.Model.Hearing));
        b.S.Until(() => !b.S.Handheld.Voice.IsOpen);
    }

    [AvaloniaFact]
    public void Called_to_talk_it_listens_inside_Game_Bar()
    {
        using var b = new Bar();
        var (sizes, _, _) = b.Xbox();
        b.S.Handheld.Voice.Speed = 1;
        b.Model.TalkNow();
        sizes.Call(CallFor.Open);
        sizes.Call(CallFor.Talk); // the last thing that they want
        Assert.False(b.Model.Hearing);
        b.Come();
        b.S.Until(() => b.Model.Hearing && b.S.Handheld.Voice.IsOpen);
    }

    [AvaloniaFact]
    public void From_the_window_to_Game_Bar_they_go_on_with_the_same_trophy()
    {
        using var b = new Bar();
        var (sizes, small, _) = b.Xbox();
        sizes.Bring();
        b.Model.Go(new(true, null));
        var trophies = b.Model.Game!.Trophies;
        b.S.Until(() => trophies.Rows.Count > 1);
        var id = trophies.Rows[^1].Id;
        Assert.NotEqual(id, trophies.Selected!.Id);
        trophies.Selected = trophies.Rows[^1];
        b.Come();
        Assert.Equal((false, new Place(true, id)), (small.IsVisible, b.Model.Place));
    }

    /// <summary>They have not waited, so what they are at stays.</summary>
    [AvaloniaFact]
    public async Task Opening_the_whole_window_meanwhile_is_not_undone()
    {
        using var b = new Bar();
        var (sizes, small, whole) = b.Xbox(late: true);
        sizes.Call(CallFor.Open);
        sizes.Open();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Wait(b, () => clock.ElapsedMilliseconds > 300);
        Assert.Equal((true, false), (whole.IsVisible, small.IsVisible));
    }

    /// <summary>The key that closes Game Bar opens it.</summary>
    [AvaloniaFact]
    public void Two_quick_presses_of_B_go_back_once()
    {
        using var b = new Bar();
        var now = TimeSpan.FromSeconds(100);
        b.Panel.Clock = () => now;
        b.Come();
        b.Press(Pad.B, Pad.B);
        Assert.Equal(1, b.Left);
        now += TimeSpan.FromSeconds(2); // it is still there
        b.Press(Pad.B);
        Assert.Equal(2, b.Left);
    }

    /// <summary>What is in front is Game Bar, and it is not another program where they have gone to change something (#53).</summary>
    [AvaloniaFact]
    public void Looking_at_it_is_not_going_anywhere()
    {
        using var b = new Bar(game: false);
        var (s, amd) = (b.S, b.S.Handheld.Amd);
        amd.State = amd.State with { Afmf = new(true, 0) };
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Folder?.EndsWith("Full") == true), new(60, Driver: new(Afmf: new(false, 0))));
        s.StartGame("Full");
        void Play(double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); }
        Play(16);
        for (int i = 0; i < 3; i++)
        {
            s.Handheld.Running.Add(s.Handheld.Running[0] with { Id = 4243, Path = @"C:\Program Files\WindowsApps\GameBar.exe" });
            b.Come();
            for (int t = 0; t < 4; t++) s.Hub.Tick();
            b.Say(PanelSays.Hidden);
            s.Handheld.Running.RemoveAt(1);
            amd.State = amd.State with { Afmf = new(true, 0) };
            s.Hub.Tick();
            Play(31);
            Assert.False(amd.State.Afmf!.Value.On);
        }
    }
}
