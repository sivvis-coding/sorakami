using System.Security.Cryptography;
using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Games;
using SoraKami.Windows;

namespace SoraKami.App.Tests;

public class SettingsTests
{
    private static string? On(Stage s) => (s.Focused as Button)?.Content as string ?? s.Focused?.Name;

    [AvaloniaFact]
    public void They_are_reached_with_the_gamepad_and_left_with_B()
    {
        using var s = new Stage().Show();
        Assert.IsType<GameTile>(s.Focused!.DataContext); // what they come for is the games
        s.Shot("library");
        s.Press(Pad.Up);
        Assert.Equal("ToSettings", On(s));
        s.Press(Pad.A);
        Assert.Equal((s.Main.Settings, "Arrancar con Windows: no"), (s.Main.Screen, On(s)));
        s.Shot("settings");
        s.Press(Pad.B);
        Assert.Equal((s.Main.Library, "ToSettings"), (s.Main.Screen, On(s)));
        s.Press(Pad.Down);
        Assert.IsType<GameTile>(s.Focused!.DataContext);
    }

    [AvaloniaFact]
    public void They_are_reached_from_any_game_of_the_first_row()
    {
        using var s = new Stage().Show();
        s.Press(Pad.Right, Pad.Up);
        Assert.Equal("ToSettings", On(s));
    }

    [AvaloniaFact]
    public void Without_games_they_are_all_there_is()
    {
        using var s = new Stage();
        s.Handheld.Library.Clear();
        using var hub = new GameHub(s.Handheld, []);
        var window = new MainWindow { DataContext = new MainModel(hub, s.Voice, a => a()) };
        window.Show();
        s.Settle();
        Assert.Equal("ToSettings", (window.FocusManager!.GetFocusedElement() as Button)?.Name);
        window.Close();
    }

    [AvaloniaFact]
    public void What_was_noted_is_seen_from_the_list_and_B_goes_back_one_step()
    {
        using var s = new Stage().Show();
        Assert.Equal("", s.Main.Library.Waiting);
        s.Hub.Note("Uno.", []);
        s.Hub.Note("Dos.", []);
        s.Main.ToSettingsCommand.Execute(null);
        s.Press(Pad.B);
        Assert.Equal("2 fallos apuntados", s.Main.Library.Waiting);
        s.Shot("library-noted");
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        Assert.Equal("Ver los apuntados: 2", s.Main.Settings.ReportsText);
        s.Shot("settings-noted");
        s.Main.Settings.OpenReportsCommand.Execute(null);
        s.Press(Pad.B);
        Assert.Same(s.Main.Settings, s.Main.Screen);
        s.Press(Pad.B);
        Assert.Same(s.Main.Library, s.Main.Screen);
    }

    [AvaloniaFact]
    public void B_closes_the_list_of_programs_first()
    {
        using var s = new Stage().Show();
        s.Handheld.Running.Add(new(50, "/games/Other Game/other.exe", 9, true, true));
        s.Main.ToSettingsCommand.Execute(null);
        s.Main.Settings.ChooseCommand.Execute(null);
        s.Settle();
        s.Shot("settings-programs");
        s.Press(Pad.B);
        Assert.Equal((s.Main.Settings, false), (s.Main.Screen, s.Main.Settings.Choosing));
        s.Press(Pad.B);
        Assert.Same(s.Main.Library, s.Main.Screen);
    }

    [AvaloniaFact]
    public void Game_Bar_can_open_the_panel_only_if_the_player_wants()
    {
        using var s = new Stage().Show();
        var settings = s.Main.Settings;
        Assert.Equal("Abrirme desde Game Bar: no", settings.GameBarText);
        settings.ToggleGameBarCommand.Execute(null);
        Assert.Equal((true, "Abrirme desde Game Bar: sí"), (s.Handheld.OpensFromGameBar, settings.GameBarText));
        settings.ToggleGameBarCommand.Execute(null);
        Assert.Equal((false, "Abrirme desde Game Bar: no"), (s.Handheld.OpensFromGameBar, settings.GameBarText));
    }

    private static HttpResponseMessage WidgetPage(HttpRequestMessage asked) => new(HttpStatusCode.OK)
    {
        Content = asked.RequestUri!.Host != "api.github.com" ? new ByteArrayContent([1, 2, 3]) : new StringContent($$"""
            [{"tag_name":"v0.4.2","assets":[{"name":"SoraKami.Widget.msix","size":3,"digest":"sha256:{{Convert.ToHexString(SHA256.HashData([1, 2, 3]))}}",
            "browser_download_url":"https://github.com/sivvis-coding/sorakami/releases/download/v0.4.2/SoraKami.Widget.msix"}]}]
            """),
    };
    private sealed class Answers(Func<HttpRequestMessage, HttpResponseMessage> how) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage asked, CancellationToken stop) => Task.FromResult(how(asked));
    }

    [AvaloniaFact]
    public async Task The_widget_is_put_with_one_button()
    {
        using var s = new Stage();
        s.Handheld.Widget = null;
        s.Handheld.Updates = new(new(new Answers(WidgetPage)), "0.1.9", null, Path.Combine(s.Root, "update"), _ => Task.FromResult(false));
        s.Show();
        s.Main.ToSettingsCommand.Execute(null);
        s.Settle();
        var (settings, bar) = (s.Main.Settings, s.Main.Settings.GameBar);
        Assert.Equal((true, false, "Instalar el widget de Game Bar"), (bar.CanInstall, bar.IsOld, bar.InstallText));
        s.Shot("settings-widget");

        await bar.InstallCommand.ExecuteAsync(null); // the player says no
        Assert.Equal(("Windows no ha instalado el widget. Vuelve a pulsar y, cuando te pida permiso, dile que sí.", true, false), (settings.Problems, bar.CanInstall, settings.FromGameBar));

        s.Handheld.Installs = (_, _) => throw new PlayerException("Windows no ha podido.");
        await bar.InstallCommand.ExecuteAsync(null);
        Assert.Equal(("Windows no ha podido.", true), (settings.Problems, bar.CanInstall));

        s.Handheld.Installs = (_, _) => true; // with the account of somebody else
        await bar.InstallCommand.ExecuteAsync(null);
        Assert.StartsWith("Windows dice que lo ha instalado, pero aquí no está.", settings.Problems);

        string? put = null;
        s.Handheld.Installs = (file, hash) =>
        {
            Assert.Equal(Convert.FromHexString(hash), SHA256.HashData(File.ReadAllBytes(file)));
            (put, s.Handheld.Widget) = (file, Facts.Widget);
            return true;
        };
        await bar.InstallCommand.ExecuteAsync(null);
        s.Settle();
        Assert.StartsWith("Hecho. Abre Game Bar con el botón Xbox", settings.Problems);
        Assert.Equal((false, true, false), (bar.Offers, s.Handheld.OpensFromGameBar, File.Exists(put)));
    }

    [AvaloniaFact]
    public void An_old_widget_is_told_where_it_is_seen()
    {
        using var s = new Stage();
        s.Handheld.Widget = new(0, 3, 0, 0);
        s.Show();
        var bar = s.Main.Settings.GameBar;
        Assert.Equal((true, $"Tu widget de Game Bar es antiguo: tienes el 0.3.0 y ya hay el {Facts.Widget.ToString(3)}."), (bar.IsOld, bar.OldText));
        s.Shot("widget-old");
        s.Tap("Actualizarlo en Ajustes");
        Assert.Same(s.Main.Settings, s.Main.Screen);
        s.Shot("settings-widget-old");
        Assert.Equal("Actualizar el widget de Game Bar", bar.InstallText);
        s.Handheld.Widget = Facts.Widget; // by hand
        s.Main.Settings.Refresh();
        Assert.Equal((false, false), (bar.IsOld, bar.CanInstall));
    }

    [AvaloniaFact]
    public void Without_a_connection_the_widget_waits()
    {
        using var s = new Stage().Show();
        s.Handheld.Widget = null;
        s.Handheld.Updates = new(new(new Answers(_ => throw new HttpRequestException("offline"))), "0.1.9", null, Path.Combine(s.Root, "update"), _ => Task.FromResult(false));
        var bar = s.Main.Settings.GameBar;
        bar.Look();
        bar.InstallCommand.Execute(null);
        s.Until(() => !bar.Busy);
        Assert.Equal(("No he podido buscar el widget. Mira la conexión y vuelve a pulsar.", true), (s.Main.Settings.Problems, bar.CanInstall));
    }

    [AvaloniaFact]
    public void From_Game_Bar_the_panel_always_comes_and_does_not_listen()
    {
        using var s = new Stage();
        s.StartGame("Full");
        s.ShowWidget();
        var widget = (WidgetWindow)s.Window!;
        s.Toggle();
        Assert.False(widget.IsVisible);
        int asked = 0;
        nint Game() { asked++; return 5; }
        widget.Bring(Game);
        s.Settle();
        widget.Bring(Game); // it opens, and never puts it away
        s.Settle();
        Assert.Equal((true, false), (widget.IsVisible, s.Widget.Hearing));
        s.GivenBack.Clear();
        s.Press(Pad.B);
        Assert.Equal((false, true, (nint)5), (widget.IsVisible, asked > 0, Assert.Single(s.GivenBack))); // the game, and not Game Bar
        asked = 0;
        widget.Toggle();
        widget.Leave();
        Assert.Equal((0, (nint)1), (asked, s.GivenBack[^1])); // that time it was the one in front
    }

    [AvaloniaFact]
    public void From_Game_Bar_it_is_the_game_that_is_looked_at_to_tell_whether_it_has_put_itself_away()
    {
        using var s = new Stage { Exclusive = true };
        s.StartGame("Full");
        s.ShowWidget();
        var widget = (WidgetWindow)s.Window!;
        s.Toggle();
        s.Game5 = true; // only that window puts itself away, and Game Bar is the one in front
        widget.Bring(() => 5);
        s.Until(() => s.Widget.Toast.Length > 0);
        Assert.StartsWith("El juego se ha minimizado", s.Widget.Toast);
    }
}
