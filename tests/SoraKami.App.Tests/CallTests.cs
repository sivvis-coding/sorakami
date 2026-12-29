using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Trophies;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>Calling SoraKami with the gamepad, from a game or from anywhere.</summary>
public class CallTests
{
    /// <summary>Goes to the button and presses it, and gives what tells what the player has pressed. Null when nobody is listening.</summary>
    private static Func<Action<Call, Chosen>?> Ask(Stage s, string button = "Llamarme jugando")
    {
        Action<Call, Chosen>? told = null;
        s.Main.Settings.Learn = to => told = to;
        if (s.Main.Screen != s.Main.Settings) s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => (b.Content as string)?.StartsWith(button) == true).Focus();
        s.Press(Pad.A);
        return () => told;
    }

    [AvaloniaFact]
    public void The_player_holds_what_they_want_and_it_is_remembered()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal("Llamarme jugando: Menú + LB", settings.CallText);
        var told = Ask(s);
        Assert.Equal((CallFor.Open, "Escuchando…"), (settings.Learning, settings.CallText));
        s.Shot("learning");
        s.Press(Pad.X, Pad.B, Pad.Y, Pad.A, Pad.LB); // they are being chosen, so they do nothing else
        Assert.NotNull(settings.Learning);
        Assert.Empty(s.Handheld.Opened);
        told()!(new(0x0220), Chosen.Fine);
        s.Settle();
        Assert.Equal((null, "Llamarme jugando: Vista + RB", "Guardado: mantén Vista + RB y vendré."), (settings.Learning, settings.CallText, settings.Problems));
        Ask(s)()!(new(0, 0x78), Chosen.Fine);
        s.Settle();
        Assert.Equal(("Llamarme jugando: F9", "Guardado: pulsa F9 y vendré."), (settings.CallText, settings.Problems));
        s.Shot("learned");
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.Equal(new Call(0, 0x78), later.Calls.Open);
    }

    [AvaloniaFact]
    public void What_cannot_be_is_said_and_the_one_before_stays()
    {
        using var s = new Stage();
        s.Handheld.HasXboxMode = true;
        s.Show();
        var settings = s.Main.Settings;
        Ask(s)()!(new(0, 'W'), Chosen.OfTheGames);
        s.Settle();
        Assert.StartsWith("W es de los juegos.", settings.Problems);
        Ask(s)()!(new(0, 'K', Call.Ctrl | Call.Shift), Chosen.Taken);
        s.Settle();
        Assert.StartsWith("Ctrl + Mayús + K ya lo usa otro programa.", settings.Problems);
        Assert.Equal("Llamarme jugando: Menú + LB", settings.CallText);
        Ask(s)()!(new(0x0030), Chosen.Fine);
        s.Settle();
        Assert.Contains("en el modo Xbox, Vista + Menú también hace de botón Xbox", settings.Problems);
        s.Shot("call-xbox");
        Assert.True(settings.CallsXboxToo);
        s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Cambiar a Menú + LB").Focus();
        s.Press(Pad.A);
        Assert.Equal((false, "Llamarme jugando: Menú + LB", "Guardado: mantén Menú + LB y vendré."), (settings.CallsXboxToo, settings.CallText, settings.Problems));
    }

    [AvaloniaFact]
    public void It_does_not_listen_for_ever()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        settings.LearnFor = TimeSpan.FromMilliseconds(30);
        var told = Ask(s);
        s.Until(() => settings.Learning is null);
        Assert.Null(told());
        Assert.Equal("", settings.Problems);
        settings.LearnFor = TimeSpan.FromMinutes(1);
        told = Ask(s);
        var late = told()!;
        s.Main.Away(); // to another window
        Assert.Null(settings.Learning);
        late(new(0x0220), Chosen.Fine);
        s.Settle();
        Assert.Equal("Llamarme jugando: Menú + LB", settings.CallText);
    }

    [AvaloniaFact]
    public void There_is_another_one_to_talk_and_it_can_be_taken_out()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal(("Hablarme jugando: sin botón", false), (settings.TalkText, settings.CanForgetTalk));
        var told = Ask(s, "Hablarme jugando");
        Assert.Equal((CallFor.Talk, "Escuchando…", "Llamarme jugando: Menú + LB"), (settings.Learning, settings.TalkText, settings.CallText));
        told()!(new(0x0310), Chosen.Fine);
        s.Settle();
        Assert.Equal("Menú + LB + RB se pisa con Menú + LB, que es para abrirme. Elige otra cosa.", settings.Problems);
        Assert.False(settings.CanForgetTalk);
        Ask(s, "Hablarme jugando")()!(new(0, 0x79), Chosen.Fine);
        s.Settle();
        Assert.Equal(("Hablarme jugando: F10", "Guardado: pulsa F10 y te escucho."), (settings.TalkText, settings.Problems));
        s.Shot("calls");
        Ask(s)()!(new(0, 0x79), Chosen.Fine);
        s.Settle();
        Assert.Equal("F10 se pisa con F10, que es para hablarme. Elige otra cosa.", settings.Problems);
        settings.ForgetTalkCommand.Execute(null);
        using var later = new GameHub(s.Handheld, [Stage.Full]);
        Assert.Equal(Calls.Default, later.Calls);
    }

    [AvaloniaTheory, InlineData("""{"Open":{"Buttons":16}}"""), InlineData("""{"Open":{"Buttons":0,"Key":87}}"""), InlineData("""{"Open":null}"""), InlineData("""{"Open":{"Buttons":272},"Talk":{"Buttons":784}}"""), InlineData("nothing"), InlineData("""{"CallWith":3}""")]
    public void What_somebody_else_wrote_there_does_no_harm(string saved)
    {
        using var s = new Stage();
        File.WriteAllText(Path.Combine(s.Handheld.DataFolder, "call.json"), saved);
        Assert.Equal(Calls.Default, s.Hub.Calls);
    }

    /// <summary>Which of the two is there. It fails if both are.</summary>
    private static string There(Stage s)
    {
        s.Settle();
        Assert.False(s.Whole.IsVisible && s.Panel.IsVisible, "Both are there");
        return s.Whole.IsVisible ? "whole" : s.Panel.IsVisible ? "small" : "none";
    }

    /// <summary>With both and none of them on the screen.</summary>
    private static Stage Two(bool playing = true, Comes how = Comes.Small)
    {
        var s = new Stage();
        s.Hub.OverGame = new(how);
        if (playing) s.StartGame("Full");
        s.ShowWidget();
        s.Panel.Leave();
        s.GivenBack.Clear();
        Assert.NotNull(s.Sizes);
        Assert.Equal("none", There(s));
        return s;
    }

    [AvaloniaFact]
    public void The_panel_and_the_window_are_never_there_at_the_same_time()
    {
        using var s = Two(playing: false);
        // It says which one has come, so that a call that only puts something away is not taken for one that has failed.
        string Call()
        {
            var brought = s.Sizes.Call(CallFor.Open);
            var there = There(s);
            Assert.Equal(there switch { "whole" => s.Whole, "small" => s.Panel, _ => null }, brought);
            return there;
        }
        Assert.Equal(("whole", "none", "whole"), (Call(), Call(), Call())); // nothing to be beside of
        Assert.Empty(s.GivenBack);
        s.StartGame("Full");
        Assert.Equal(("none", (nint)5), (Call(), Assert.Single(s.GivenBack))); // the window is in front: back to the game
        Assert.Equal(("small", "none"), (Call(), Call()));

        // From wherever it is brought, with the window in front or behind the game.
        void Brings(Action bring, bool active)
        {
            if (active) s.Sizes.Open(); else s.Whole.Show();
            Assert.Equal(("whole", active), (There(s), s.Whole.IsActive));
            bring();
            Assert.Equal("small", There(s));
            s.Panel.Leave();
            Assert.Equal("none", There(s)); // and the window does not come out by itself over the game
        }
        foreach (var active in new[] { true, false })
        {
            s.Whole.ShowActivated = active;
            foreach (var bring in new Action[] { s.Sizes.Bring, s.Sizes.Toggle, s.Sizes.Shrink, () => s.Sizes.Call(CallFor.Talk) }) Brings(bring, active);
        }
        Brings(() => s.Sizes.Call(CallFor.Open), active: false); // with it in front, it is to go away

        s.Sizes.Bring();
        foreach (var open in new Action[] { s.Sizes.Open, s.Sizes.Grow })
        {
            s.GivenBack.Clear();
            open();
            Assert.Equal(("whole", 0), (There(s), s.GivenBack.Count)); // the game does not come out only to go again
            s.Sizes.Shrink();
        }
        s.Sizes.OpenLater(); // there is something to see there, when they finish here
        Assert.Equal("small", There(s));
        s.Panel.Leave();
        Assert.Equal("whole", There(s));
    }

    /// <summary>Who is in front, in turn, and what is done about it: t asks for the controls, g puts Game Bar away.</summary>
    [AvaloniaTheory]
    [InlineData("mmmmmmmm", "")] // they stay: nothing to do
    [InlineData("bbmmmmmmmm", "")] // Game Bar goes by itself
    [InlineData("bbemmmmmmmm", "t")] // but leaves them to somebody else
    [InlineData("mmmbbemmmmmmmm", "t")] // even after the panel has had them
    [InlineData("bbbbbbbbemmmmmmmm", "gt")] // or does not go: once, as the key would open it again
    [InlineData("eeeeeeeeeeee", "tttttttt")] // Windows does not want to
    [InlineData("eeeeeeeeeegmmmmmmmm", "ttttttttt")] // until somebody else is there
    public void What_Game_Bar_opens_asks_for_the_controls_until_they_stay(string front, string done)
    {
        using var s = new Stage().ShowWidget();
        string did = "";
        char now = ' ';
        var claim = new Claim { Front = () => now, Handle = _ => 'm', IsGameBar = w => w == 'b', PutGameBarAway = () => did += "g", Take = w => { Assert.Same(s.Panel, w); did += "t"; } };
        claim.For(s.Panel);
        foreach (char f in front) { Assert.True(claim.Goes); now = f; claim.Look(); }
        Assert.Equal((done, !front.EndsWith("mmmmmmmm")), (did, claim.Goes));
        s.Panel.Leave(); // and then they are for the game
        claim.Look();
        Assert.Equal((done, false), (did, claim.Goes));
    }

    /// <summary>As measured in Xbox mode: the panel is seen, the game is hidden and what is in front is explorer.</summary>
    [AvaloniaFact]
    public void With_the_game_hidden_and_nobody_in_front_the_gamepad_is_for_the_panel()
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        const ushort RB = 0x0200;
        (s.Front, s.Overheard) = (Stage.Shell, RB); // it was already down
        s.Panel.Look();
        Assert.False(s.Panel.Overhears); // the game is in sight, and would get it too
        s.Hidden = true;
        s.Panel.Look();
        Assert.True(s.Panel.Overhears);
        int tab = s.Widget.Tab;
        s.Panel.Poll();
        Assert.Equal(tab, s.Widget.Tab);
        s.Overheard = 0;
        s.Panel.Poll();
        s.Overheard = RB;
        s.Panel.Poll();
        Assert.NotEqual(tab, s.Widget.Tab);
        foreach (var f in s.Handheld.Play(6)) s.Hub.Session!.Add(f);
        for (int i = 0; i < 4; i++) s.Hub.Tick(); // it no longer draws
        Assert.StartsWith("Windows ha ocultado el juego", s.Widget.Game!.Performance.Detail);
        s.Front = 7; // the player has gone somewhere
        s.Panel.Look();
        Assert.False(s.Panel.Overhears);
        s.Front = Stage.Shell;
        s.Panel.Look();
        s.Panel.Leave();
        Assert.False(s.Panel.Overhears);
    }

    /// <summary>The panel was never in front, so Windows does not say that it no longer is.</summary>
    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public void Nobody_is_listened_to_once_the_player_goes_to_another_window(bool hidden)
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        (s.Front, s.Hidden) = (Stage.Shell, true);
        s.Panel.Look();
        s.Handheld.Voice.Speed = 1; // they go before they have said it
        s.Press(Pad.Y);
        s.Until(() => s.Handheld.Voice.IsOpen);
        s.Panel.Look();
        Assert.True(s.Widget.Hearing);
        if (!hidden) { s.Hidden = false; s.Panel.Look(); } // the game is back a moment before it is in front
        s.Front = 7;
        s.Panel.Look();
        Assert.False(s.Widget.Hearing);
        s.Until(() => !s.Handheld.Voice.IsOpen);
        Assert.Empty(s.Hub.Reports.Pending());
    }

    /// <summary>Looking at the panel is not going anywhere, although what is in front is Windows. A profile turns AFMF on each time that the game comes back.</summary>
    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void In_Xbox_mode_the_panel_does_not_make_a_choice_of_what_a_program_changes(bool throughGameBar)
    {
        using var s = new Stage();
        var amd = s.Handheld.Amd;
        amd.State = amd.State with { Afmf = new(true, 0) };
        s.Hub.SetPlan(s.Hub.Games.First(g => g.Folder?.EndsWith("Full") == true), new(60, Driver: new(Afmf: new(false, 0))));
        s.StartGame("Full");
        void Play(double seconds) { foreach (var f in s.Handheld.Play(seconds)) s.Hub.Session!.Add(f); }
        Play(16);
        var shell = s.Handheld.Running[^1] with { Id = 4242, Path = @"C:\Windows\explorer.exe" };
        for (int i = 0; i < 3; i++)
        {
            if (throughGameBar) // a few seconds, until they find the button
            {
                s.Handheld.Running.Add(shell with { Id = 4243, Path = @"C:\Program Files\WindowsApps\GameBar.exe" });
                for (int t = 0; t < 4; t++) s.Hub.Tick();
                s.Handheld.Running.RemoveAt(s.Handheld.Running.Count - 1);
            }
            s.ShowWidget();
            (s.Front, s.Hidden) = (Stage.Shell, true);
            s.Handheld.Running.Add(shell);
            s.Panel.Look();
            for (int t = 0; t < 4; t++) s.Hub.Tick();
            s.Panel.Leave();
            (s.Front, s.Hidden) = (1, false);
            s.Handheld.Running.Remove(shell);
            amd.State = amd.State with { Afmf = new(true, 0) };
            s.Hub.Tick();
            Play(31);
            Assert.False(amd.State.Afmf!.Value.On);
        }
    }

    /// <summary>A program has turned it on once more while they were playing, and they pick before anybody has looked again.</summary>
    [AvaloniaFact]
    public void Picking_the_FPS_as_the_panel_comes_does_not_keep_what_a_program_has_changed()
    {
        using var s = new Stage();
        var (amd, game) = (s.Handheld.Amd, s.Hub.Games.First(g => g.Folder?.EndsWith("Full") == true));
        amd.State = amd.State with { Afmf = new(true, 0) };
        s.Hub.SetPlan(game, new(60, Driver: new(Afmf: new(false, 0))));
        s.StartGame("Full");
        for (int i = 0; i < 2; i++)
        {
            foreach (var f in s.Handheld.Play(61)) s.Hub.Session!.Add(f);
            amd.State = amd.State with { Afmf = new(true, 0) };
        }
        foreach (var f in s.Handheld.Play(61)) s.Hub.Session!.Add(f);
        Assert.True(amd.State.Afmf!.Value.On); // it is sent once for each time that they come
        s.ShowWidget();
        s.Widget.Game!.Performance.PickCommand.Execute("40");
        s.Settle();
        var kept = s.Hub.Saved(game.Profile.Id).Plan;
        Assert.Equal((40, false, false), (kept.Target, kept.Driver?.Afmf?.On, amd.State.Afmf!.Value.On));
    }

    [AvaloniaTheory, InlineData(true, null), InlineData(false, 0)]
    public void If_the_gamepad_cannot_get_to_the_panel_it_says_what_to_do(bool hidden, int? overheard)
    {
        using var s = new Stage();
        s.ShowWidget();
        (s.Front, s.Hidden, s.Overheard) = (Stage.Shell, hidden, (ushort?)overheard);
        for (int i = 1; i < WidgetWindow.LooksToTell; i++) s.Panel.Look();
        Assert.Equal("", s.Widget.Toast);
        s.Panel.Look();
        Assert.Equal("Toca el panel una vez para usar el mando: Windows no me lo ha dado.", s.Widget.Toast);
    }

    [AvaloniaTheory, InlineData(Comes.Small), InlineData(Comes.Whole)]
    public void Only_Game_Bar_is_not_trusted_with_the_controls(Comes how)
    {
        using var s = Two(how: how);
        s.Sizes.Call(CallFor.Open);
        Assert.False(s.Sizes.Claim.Goes);
        s.Sizes.Call(CallFor.Open);
        s.Sizes.Bring();
        Assert.True(s.Sizes.Claim.Goes);
        for (int i = 0; i <= Claim.Enough; i++) s.Sizes.Claim.Look();
        Assert.False(s.Sizes.Claim.Goes);
    }

    [AvaloniaFact]
    public void Without_a_game_whoever_talks_goes_back_to_where_they_were()
    {
        using var s = Two(playing: false);
        s.Sizes.Open();
        s.Sizes.Call(CallFor.Talk);
        Assert.Equal("small", There(s));
        s.Panel.Leave();
        Assert.Equal("whole", There(s));
        s.Sizes.Bring(); // from Game Bar, with nothing to be beside of
        Assert.Equal("whole", There(s));
        s.Whole.Hide();
        s.Sizes.Bring();
        Assert.Equal("small", There(s));
    }

    [AvaloniaTheory, InlineData(false), InlineData(true)]
    public void Without_a_game_a_window_that_was_not_in_front_does_not_come_there(bool minimized)
    {
        using var s = Two(playing: false);
        s.Whole.ShowActivated = false;
        s.Whole.Show();
        if (minimized) s.Whole.WindowState = WindowState.Minimized;
        s.Sizes.Call(CallFor.Talk);
        Assert.Equal("small", There(s));
        s.Panel.Leave();
        Assert.Equal(("whole", false, minimized), (There(s), s.Whole.IsActive, s.Whole.WindowState == WindowState.Minimized));
        Assert.Single(s.GivenBack); // to whoever was in front
    }

    [AvaloniaFact]
    public void From_the_menu_by_the_clock_they_go_back_to_the_window()
    {
        using var s = Two(playing: false);
        s.Whole.ShowActivated = false; // the menu is what is in front
        s.Whole.Show();
        s.Sizes.Toggle();
        Assert.Equal("small", There(s));
        s.Panel.Leave();
        Assert.Equal(("whole", true), (There(s), s.Whole.IsActive)); // or the gamepad would not move it
    }

    [AvaloniaFact]
    public void A_game_opened_while_the_panel_was_there_is_not_covered_by_the_window()
    {
        using var s = Two(playing: false);
        s.Sizes.Open();
        s.Sizes.Call(CallFor.Talk);
        s.StartGame("Full"); // it was still coming
        s.Panel.Leave();
        Assert.Equal(("none", (nint)5), (There(s), Assert.Single(s.GivenBack)));
    }

    [AvaloniaTheory, InlineData(Comes.Small), InlineData(Comes.Whole), InlineData(Comes.AsLast)]
    public void Over_a_game_it_comes_in_the_size_that_the_player_wants(Comes how)
    {
        using var s = Two(how: how);
        string first = how == Comes.Whole ? "whole" : "small";
        s.Sizes.Call(CallFor.Open);
        Assert.Equal(first, There(s));
        if (first == "whole") s.Sizes.ToGame(); else { s.Sizes.Grow(); s.Sizes.ToGame(); }
        Assert.Equal(("none", (nint)5), (There(s), s.GivenBack[^1]));
        using var later = new GameHub(s.Handheld, []);
        Assert.Equal(how != Comes.Small, later.OverGame.Whole);
        s.Sizes.Bring(); // the same from Game Bar
        Assert.Equal(how == Comes.Small ? "small" : "whole", There(s));
        if (how == Comes.AsLast) s.Sizes.Shrink();
        s.Sizes.Call(CallFor.Talk); // but only the panel listens
        Assert.Equal("small", There(s));
        s.Panel.Leave();
        s.Sizes.Call(CallFor.Open);
        Assert.Equal(first, There(s));
    }

    [AvaloniaFact]
    public void From_one_size_to_the_other_the_player_stays_where_they_were()
    {
        using var s = Two();
        s.InWhole.ToSettingsCommand.Execute(null);
        s.Sizes.Call(CallFor.Open);
        s.Press(Pad.RB);
        Assert.True(s.Widget.OnTrophies);
        s.Until(() => s.Widget.Game!.Trophies.Rows.Count == 3);
        s.Tap("Siguiente");
        var trophy = s.Widget.Game!.Trophies.Selected!.Id;
        s.Tap("Abrir entero");
        s.To(s.Whole);
        Assert.Equal(("whole", "Full", 2, trophy), (There(s), s.Game.Name, s.Game.Tab, s.Game.Trophies.Selected!.Id));
        s.Shot("whole-over-game");
        s.Game.Trophies.Move(1);
        trophy = s.Game.Trophies.Selected!.Id;
        s.Tap("Hacer pequeño");
        s.To(s.Panel);
        Assert.Equal(("small", true, trophy), (There(s), s.Widget.OnTrophies, s.Widget.Game!.Trophies.Selected!.Id));

        // What is only in one of them is not a place in the other.
        s.Press(Pad.RB);
        Assert.True(s.Widget.OnAssistant);
        s.Sizes.Grow();
        Assert.Equal(("whole", 2), (There(s), ((GameModel)s.InWhole.Screen).Tab)); // as it was left
        ((GameModel)s.InWhole.Screen).Tab = 1;
        s.Sizes.Shrink();
        Assert.Equal(("small", true), (There(s), s.Widget.OnPerformance));
        s.Sizes.Grow();
        Assert.Equal(("whole", 0), (There(s), ((GameModel)s.InWhole.Screen).Tab));
    }

    [AvaloniaTheory, InlineData("Missing", TrophyFilter.Missing), InlineData("Done", TrophyFilter.All)]
    public void The_trophy_waits_for_the_list_and_for_a_filter_that_has_it(string filter, TrophyFilter then)
    {
        using var s = new Stage();
        var page = new TrophiesModel(s.Hub, s.Hub.Games.First(g => g.Profile.Name == "Full"), _ => { });
        page.PickCommand.Execute(filter);
        page.Go("C");
        Assert.Empty(page.Rows);
        var load = page.Load();
        s.Until(() => load.IsCompleted);
        Assert.Equal((then, "C"), (page.Filter, page.Selected?.Id));
        page.Move(1); // and from then on they are where they want
        page.CatchUp();
        page.PickCommand.Execute("Missing");
        Assert.Equal("A", page.Selected?.Id);
        page.Go("Nobody has this one");
        page.Go(null);
        Assert.Equal("A", page.Selected?.Id);
    }

    [AvaloniaFact]
    public void From_the_whole_window_there_is_a_way_back_to_the_game_wherever_they_are()
    {
        using var s = Two(how: Comes.Whole);
        void Again(Action go)
        {
            s.Sizes.Open();
            s.To(s.Whole);
            go();
            Assert.Equal(("none", (nint)5), (There(s), s.GivenBack[^1]));
            s.GivenBack.Clear();
        }
        Again(() => s.Tap("Volver al juego"));
        Again(() => s.Press(Pad.X));
        Again(() => s.Press(Pad.B, Pad.B)); // through the list
        Again(() => s.Press(Pad.B, Pad.X)); // the button of the footer is what is chosen, and no other game
        Again(() => { s.Press(Pad.B); s.Window!.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is GameTile { Open: true }).Focus(); s.Press(Pad.X); });
        Again(() => { s.Main.ToSettingsCommand.Execute(null); s.Settle(); s.Shot("settings-playing"); s.Tap("Volver al juego"); });
        Assert.Empty(s.Handheld.Opened);

        s.CloseGame();
        s.Sizes.Open();
        s.To(s.Whole);
        Assert.False(s.Main.Playing || s.Main.AtOpenGame);
        s.Main.ToLibraryCommand.Execute(null);
        Assert.False(s.Main.CanGoBack);
    }

    [AvaloniaTheory, InlineData(true), InlineData(false)]
    public void Going_back_gives_the_controls_to_the_game_and_says_so_if_it_had_put_itself_away(bool withB)
    {
        using var s = new Stage { Exclusive = true };
        s.StartGame("Full");
        s.ShowWidget();
        s.Until(() => s.Widget.Toast.Length > 0);
        Assert.StartsWith("El juego se ha minimizado porque está en pantalla completa exclusiva.", s.Widget.Toast);
        s.Shot("put-away");
        if (withB) s.Press(Pad.B); else s.Widget.HideCommand.Execute(null);
        Assert.Equal((false, 1, (nint)1), (s.Window!.IsVisible, s.GivenBack.Count, s.GivenBack[0]));
    }

    [AvaloniaTheory, InlineData(true, false), InlineData(false, true)]
    public void Nothing_is_said_of_a_game_that_stays_or_that_was_already_away(bool stays, bool already)
    {
        using var s = new Stage { PutAway = already };
        s.StartGame("Full");
        s.ShowWidget();
        for (int i = 0; i < 20; i++) { Thread.Sleep(2); s.Settle(); }
        Assert.Equal((stays, ""), (!s.PutAway, s.Widget.Toast));
        s.Press(Pad.B);
        Assert.Single(s.GivenBack);
    }

    [AvaloniaFact]
    public void On_the_way_to_the_whole_window_the_game_is_not_brought_out_only_to_go_again()
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        s.Widget.OpenAppCommand.Execute(null);
        Assert.Equal((false, true, 0), (s.Window!.IsVisible, s.Whole.IsVisible, s.GivenBack.Count));
    }
}
