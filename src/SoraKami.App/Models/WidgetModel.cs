using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Reports;

namespace SoraKami.App.Models;

/// <summary>
/// What fits beside a game without leaving it: how it runs, the FPS, what to change, the trophy to go for, somebody to ask, and a
/// way to note what goes wrong by saying it. Shows the open game; without one there is still somebody to ask.
/// </summary>
public sealed partial class WidgetModel : ObservableObject
{
    private readonly GameHub _hub;
    private readonly Action _hide, _openApp;
    private int _heard;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasGame), nameof(Name), nameof(BackText), nameof(OnPerformance), nameof(OnTrophies), nameof(OnHome))] public partial GameModel? Game { get; private set; }
    [ObservableProperty] public partial string Toast { get; private set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(OnPerformance), nameof(OnTrophies), nameof(OnAssistant), nameof(OnHome))] public partial int Tab { get; private set; }
    public bool HasGame => Game is not null;
    /// <summary>Where the player is, or null if that is only here.</summary>
    public Place? Place => OnPerformance || OnTrophies ? new(OnTrophies, Game!.Trophies.Selected?.Id) : null;
    public void Go(Place? place)
    {
        if (!HasGame || place is null || _news) return;
        Pick(place.Trophies ? "1" : "0");
        if (place.Trophies) Game!.Trophies.Go(place.Trophy);
    }
    public string BackText => HasGame ? "Volver" : "Cerrar";
    public string Name => Game?.Name ?? "Ningún juego abierto";
    public bool OnPerformance => HasGame && Tab == 0;
    public bool OnTrophies => HasGame && Tab == 1;
    public bool OnAssistant => Tab == 2;
    /// <summary>Inside Game Bar, where the other two are opened from.</summary>
    public bool OnHome => !OnTrophies && !OnAssistant;
    /// <summary>The whole panel is for listening, until there are words or the player leaves it.</summary>
    [ObservableProperty] public partial bool Hearing { get; private set; }
    public ListenModel Voice { get; }
    public AssistantModel Assistant { get; }

    /// <param name="openApp">Goes on in the whole window.</param>
    public WidgetModel(GameHub hub, ListenModel voice, Action<Action> onScreen, Action hide, Action openApp)
    {
        (_hub, Voice, _hide, _openApp) = (hub, voice, hide, openApp);
        Assistant = new(hub, Hear, () => Game, Say, onScreen);
        hub.Live += s => onScreen(() => Game?.Performance.Show(s));
        hub.PlanChanged += id => onScreen(() => { if (Game?.Game.Profile.Id == id) Game.Performance.CatchUp(); });
        hub.Marked += id => onScreen(() => { if (Game?.Game.Profile.Id == id) Game.Trophies.CatchUp(); });
        // Over a game that asks before it closes, nobody sees the whole window, where this is said too.
        hub.Message += m => onScreen(() => { if (Shown && hub.Restarting) Toast = m.Text; });
        hub.OverGameChanged += () => onScreen(() => { OnPropertyChanged(nameof(Counts)); OnPropertyChanged(nameof(CounterText)); });
        hub.ActiveChanged += () => onScreen(() =>
        {
            if (!Shown) return;
            if (hub.Restarting) hide(); // the game comes back, and this would be over it
            else Refresh();
        });
    }

    /// <summary>Out of sight it does nothing: a game that is starting needs the machine for itself.</summary>
    public bool Shown { get; private set => _hub.PanelOpen = field = value; }
    public void Appear()
    {
        Shown = true;
        Refresh();
        _news = Assistant.Judge();
        if (_news) Tab = 2;
        _straight = _news;
    }
    /// <summary>It has come to say whether the last change has helped, which is only said once.</summary>
    private bool _news;
    private bool _straight; // they have come for this page, and from it they go back to the game
    public void Disappear() { Shown = false; Hides(false); Game = null; Away(); }
    /// <summary>The game has gone because the panel has come: it is in exclusive full screen, where nothing can be over it.</summary>
    public void PutAway()
    {
        if (HasGame && Toast.Length == 0) Say("El juego se ha minimizado porque está en pantalla completa exclusiva. Con «Volver» lo recuperas. Para verme encima, elige «sin bordes» en sus opciones de pantalla.");
    }
    /// <summary>In Xbox mode Windows hides the game behind the panel, unless it is the one of Game Bar.</summary>
    /// <param name="why">Why it is not that one.</param>
    public void HidesTheGame(string why) => Say(Trouble.With(why, " En modo Xbox, Windows esconde el juego mientras me ves aquí. Con «Volver» lo recuperas."));
    /// <summary>Whether nobody sees the game while the panel is there.</summary>
    public void Hides(bool game) => _hub.PanelHides = game;
    /// <summary>Whether it is there, where the game stays in sight.</summary>
    public void InGameBar(bool here) => _hub.InGameBar = here;
    /// <summary>The panel is seen and the gamepad does not get to it.</summary>
    public void CannotHear() { if (Toast.Length == 0) Say("Toca el panel una vez para usar el mando: Windows no me lo ha dado."); }
    /// <summary>Another window is in front. Nobody is listened to, nor talked to, while looking at something else.</summary>
    public void Away() { Assistant.Leave(); Voice.Leave(); Hearing = false; }

    private void Refresh()
    {
        Toast = "";
        if (_hub.Active is not { } active) Game = null;
        else Game = new(_hub, active, Say);
        if (Tab == 1) _ = Game?.Trophies.Load();
        Assistant.Refresh();
    }

    [RelayCommand]
    private void Pick(string tab)
    {
        _straight = false;
        Tab = int.Parse(tab);
        if (Tab == 0) Game?.Performance.Refresh(); // it may have been changed by talking
        if (Tab == 1) _ = Game?.Trophies.Load();
        if (Tab == 2) Assistant.Refresh(); // or by hand
    }

    /// <summary>Listens at once, without anything else to press. Pressed while listening, that was all.</summary>
    public void TalkNow()
    {
        if (Hearing) { Voice.PressFirst(); return; }
        (_straight, Tab) = (true, 2);
        _ = Assistant.TalkNow();
    }

    /// <returns>False while there are no tabs to be seen.</returns>
    public bool MoveTab(int by) { if (!Hearing) Pick($"{(Tab + by + 3) % 3}"); return !Hearing; }

    private void Say(string message) { Toast = message; _hub.Remember(message); }

    /// <summary>The panel is for listening from now on.</summary>
    /// <returns>Whether it is still for this, and not gone or even listening to something else.</returns>
    private Func<bool> Listening()
    {
        (Hearing, Toast) = (true, "");
        int mine = ++_heard;
        return () => Hearing && mine == _heard;
    }

    private async Task<string?> Hear(string question, string hint, TimeSpan silence)
    {
        var here = Listening();
        try { return await Voice.Listen(question, hint, silence); }
        finally { if (here()) Hearing = false; }
    }

    /// <summary>Notes something that is wrong: opens the microphone and, when the player goes quiet, keeps it and gives the game back.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task Note()
    {
        if (Hearing) { Voice.PressFirst(); return; }
        Assistant.Hush();
        var here = Listening();
        var facts = Task.Run(() => Facts.Now(_hub)); // how things are now, not when the words are ready
        try
        {
            if (await Voice.Listen(ListenModel.Ask(ReportKind.Bug), "Cuéntamelo. Cuando te calles lo apunto y vuelves a lo tuyo.", TimeSpan.FromSeconds(2)) is not { } words) return;
            await Task.Run(async () => _hub.Note(words, await facts));
            if (here() && await Voice.Tell("Apuntado", $"«{words}»", BackText, Glance)) _hide();
        }
        catch (Exception e) when (Trouble.Expected(e))
        {
            var why = $"No he podido apuntarlo. {Trouble.Text(e)}";
            if (here()) Say(why); else _hub.Tell(why);
        }
        finally { if (here()) Hearing = false; }
    }
    /// <summary>Enough to see that it has been noted.</summary>
    internal TimeSpan Glance { get; init; } = TimeSpan.FromSeconds(1.8);

    /// <returns>False if there is nothing to go back from, except the panel itself.</returns>
    public bool Back() => Hearing ? Voice.GiveUp() : (OnAssistant || Assistant.Talking) && Assistant.GiveUp();

    [RelayCommand] private void Next() => Game?.Trophies.Move(1);
    [RelayCommand] private void Previous() => Game?.Trophies.Move(-1);
    [RelayCommand] private void Hide() => _hide();
    /// <summary>Inside Game Bar: gives up what is going on, or goes from a page to the first one, or from there to the game.</summary>
    [RelayCommand]
    private void GoBack()
    {
        if (Back()) return;
        if (OnHome || _straight) _hide(); else Pick("0");
    }

    public bool Counts => _hub.OverGame.Counter;
    public string CounterText => $"Contador: {(Counts ? "sí" : "no")}";
    [RelayCommand]
    private void ToggleCounter()
    {
        try { _hub.OverGame = _hub.OverGame with { Counter = !Counts }; }
        catch (Exception e) when (Trouble.Expected(e)) { Say(Trouble.Text(e)); return; }
        if (Counts && PerformanceModel.NotAllowed(_hub.Handheld.Permission()) is { } why) Say(why);
    }
    [RelayCommand] private void OpenApp() => _openApp();
}
