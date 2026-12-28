using Avalonia.Headless.XUnit;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

/// <summary>How long what is said at the bottom of the window stays there.</summary>
public class MessageTests
{
    [AvaloniaFact]
    public void That_it_does_not_measure_is_said_only_while_it_is_so()
    {
        const string Why = "warning: PresentMon requires elevated privilege";
        using var s = new Stage().Show();
        s.StartGame("Full");
        s.Handheld.BreakMeasuring("He dejado de medir los FPS.", Why);
        s.Settle();
        Assert.Equal("He dejado de medir los FPS. Lo intento otra vez.", s.Main.Toast);
        Assert.Single(Facts.Now(s.Hub), f => f.Contains(Why)); // for whoever mends it
        s.Hub.Tick();
        s.Settle();
        Assert.StartsWith("He dejado de medir", s.Main.Toast); // it has only begun to try
        s.Handheld.Draw(s.Handheld.Play(1).First());
        s.Settle();
        Assert.Equal("", s.Main.Toast);

        for (int i = 0; i < 2; i++) { s.Handheld.BreakMeasuring("He dejado de medir los FPS.", Why); s.Hub.Tick(); s.Settle(); }
        Assert.EndsWith("cierra el juego y ábrelo otra vez.", s.Main.Toast);
        Assert.Single(Facts.Now(s.Hub), f => f.Contains(Why));
        s.CloseGame();
        Assert.Equal("", s.Main.Toast);
    }

    [AvaloniaFact]
    public void A_message_goes_with_what_it_was_about()
    {
        using var s = new Stage().Show();
        s.Main.Library.OpenCommand.Execute(s.Main.Library.Games.First(g => g.Name == "Full"));
        s.Settle();
        s.Main.Say("Hecho.");
        s.Main.LeaveCommand.Execute(null);
        Assert.Equal("", s.Main.Toast);
        s.Main.Library.OpenCommand.Execute(s.Main.Library.Games.First(g => g.Name == "Full"));
        s.Settle();
        s.Main.Say("Hecho.");
        s.StartGame("Plain"); // nobody has pressed anything
        Assert.Equal(("Plain", ""), (s.Game.Name, s.Main.Toast));

        s.Hub.Tell("De este juego.");
        s.Handheld.Running.Clear();
        s.StartGame("Full", 8);
        s.Hub.Tick();
        s.Settle();
        Assert.Equal(("Full", ""), (s.Game.Name, s.Main.Toast));

        s.CloseGame();
        s.Hub.Tell("De ninguno.");
        s.StartGame("Plain", 9);
        Assert.Equal(("Plain", "De ninguno."), (s.Game.Name, s.Main.Toast)); // they may not have seen it yet
        s.Main.LeaveCommand.Execute(null);
        Assert.Equal("", s.Main.Toast);
    }

    private static KnownGame Of(Stage s, string name) => s.Hub.Games.First(g => g.Profile.Name == name);
    private static void Open(Stage s, string name) { s.Main.Library.OpenCommand.Execute(s.Main.Library.Games.First(g => g.Name == name)); s.Settle(); }
    private static void Ticks(Stage s, int times) { for (int i = 0; i < times; i++) s.Hub.Tick(); s.Settle(); }
    private static void Agree(Stage s, string name, string value)
    {
        var now = s.Hub.SituationOf(Of(s, "Full"), Assert.Fail);
        s.Hub.Carry(Of(s, "Full"), Proposals.Read(new Dictionary<string, string> { [name] = value }, now)!, now);
    }

    [AvaloniaFact]
    public void That_it_is_being_opened_is_said_until_it_is()
    {
        using var s = new Stage().Show();
        Open(s, "Full");
        s.Press(Pad.X);
        Assert.StartsWith("Abriendo Full…", s.Main.Toast);
        Ticks(s, 2);
        Assert.StartsWith("Abriendo Full…", s.Main.Toast);
        s.StartGame("Full");
        Assert.Equal("", s.Main.Toast);
        s.Main.Say("Hecho. Los gráficos, en cuanto cierres el juego.");
        Ticks(s, 2);
        Assert.NotEqual("", s.Main.Toast);
        s.CloseGame();
        Assert.Equal("", s.Main.Toast);
    }

    [AvaloniaFact]
    public void What_will_be_seen_in_a_game_is_not_said_in_another_nor_once_it_is_open()
    {
        const string Done = "Ya he cambiado los gráficos de Full. Lo verás la próxima vez que lo abras.";
        using var s = new Stage().Show();
        void Change(string blur) { s.StartGame("Full"); Agree(s, "motionBlur", blur); s.CloseGame(); }

        Change("0");
        Ticks(s, 1);
        Assert.Equal(("Full", Done), (s.Game.Name, s.Main.Toast));
        s.StartGame("Plain", 9); // nobody has asked to leave
        Assert.Equal(("Plain", ""), (s.Game.Name, s.Main.Toast));
        s.CloseGame();

        Change("1");
        Open(s, "Plain"); // before it is done
        Ticks(s, 1);
        Assert.Equal(("Plain", ""), (s.Game.Name, s.Main.Toast));
        Assert.Contains(s.Hub.Told, t => t.EndsWith(Done)); // it goes with what is noted

        Change("0");
        Ticks(s, 1);
        Assert.Equal(Done, s.Main.Toast);
        s.StartGame("Full");
        Assert.Equal("", s.Main.Toast);
    }

    [AvaloniaFact]
    public void What_has_gone_wrong_waits_to_be_read_in_whichever_page()
    {
        using var s = new Stage().Show();
        s.StartGame("Full");
        Agree(s, "motionBlur", "0");
        s.CloseGame();
        File.SetAttributes(s.SettingsPath, FileAttributes.ReadOnly);
        Ticks(s, 1);
        var why = s.Main.Toast;
        File.SetAttributes(s.SettingsPath, FileAttributes.Normal);
        Assert.Contains("Full", why);
        s.StartGame("Full");
        Assert.Equal(why, s.Main.Toast);
    }

    [AvaloniaFact]
    public void After_opening_it_again_there_is_no_next_time()
    {
        using var s = new Stage().Show();
        s.StartGame("Full");
        Agree(s, "motionBlur", "0");
        s.Game.Performance.RestartCommand.Execute(null);
        Assert.Equal("Cerrando el juego. Lo abro otra vez en cuanto esté.", s.Main.Toast);
        Ticks(s, 1);
        Assert.Equal("Cerrando el juego. Lo abro otra vez en cuanto esté.", s.Main.Toast);
        Ticks(s, 1);
        Assert.Equal("Ya he cambiado los gráficos de Full. Lo abro otra vez.", s.Main.Toast);
        Ticks(s, 4);
        Assert.Equal(["steam 1"], s.Handheld.Opened);
        s.StartGame("Full");
        Assert.Equal("", s.Main.Toast);
    }

    [AvaloniaTheory, InlineData("limit"), InlineData("battery"), InlineData("close")]
    public void What_it_says_of_the_charger_goes_when_it_is_no_longer_so(string then)
    {
        using var s = new Stage().Show();
        s.StartGame("Full");
        var tab = s.Game.Performance;
        tab.PickCommand.Execute("60");
        s.Handheld.OnBattery = true;
        Ticks(s, 2);
        tab.PickCommand.Execute("40");
        s.Handheld.OnBattery = false;
        Ticks(s, 2);
        Assert.Equal("Ahora con el cargador: 60 FPS.", s.Main.Toast);
        Ticks(s, 3);
        Assert.Equal("Ahora con el cargador: 60 FPS.", s.Main.Toast);
        if (then == "limit") tab.PickCommand.Execute("30");
        if (then == "battery") { s.Handheld.OnBattery = true; Ticks(s, 2); }
        if (then == "close") s.CloseGame();
        s.Settle();
        Assert.Equal(then == "battery" ? "Ahora con batería: 40 FPS." : "", s.Main.Toast);
    }

    [AvaloniaFact]
    public void That_the_limit_is_not_there_is_said_until_it_is_put_back()
    {
        using var s = new Stage().Show();
        s.Hub.SetPlan(Of(s, "Full"), new(40));
        s.StartGame("Full");
        s.Handheld.Amd.State = s.Handheld.Amd.State with { Cap = new(true, 1000) };
        foreach (var f in s.Handheld.Play(16)) s.Hub.Session!.Add(f);
        s.Settle();
        Assert.StartsWith("Otro programa ha cambiado el límite de FPS", s.Main.Toast);
        s.Game.Performance.PutBackCommand.Execute(null);
        s.Settle();
        Assert.Equal("", s.Main.Toast);
    }
}
