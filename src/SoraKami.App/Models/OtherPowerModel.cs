using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Performance;
using SoraKami.Windows;

namespace SoraKami.App.Models;

/// <summary>What the buttons of the frames per second need, whatever the limit is for.</summary>
public interface ILimits
{
    bool Is30 { get; }
    bool Is40 { get; }
    bool Is60 { get; }
    bool IsMost { get; }
    /// <summary>What the screen admits, if it is more than the rest.</summary>
    int Most { get; }
    bool HasMost { get; }
    bool IsCustom { get; }
    bool IsFree { get; }
    int Custom { get; }
    bool Auto { get; }
    string AutoText { get; }
    IRelayCommand<string> PickCommand { get; }
    IRelayCommand<string> StepCommand { get; }
    IRelayCommand ToggleAutoCommand { get; }
}

/// <summary>What there is with the battery while the charger is in, or the other way round, to see it and change it without going for the plug.</summary>
public sealed partial class OtherPowerModel(GameHub hub, KnownGame game, Action<string> say) : ObservableObject, ILimits
{
    private SavedGame Saved => hub.Saved(game.Profile.Id);
    private PowerChoice There => Saved.There;

    public string Text => $"{Capital(GameHub.With(!Saved.Battery))}: {GameHub.Say(There.Target, There.Saving)}";
    public string When => $"Ahora estás {GameHub.With(Saved.Battery)}. Esto es para cuando juegues {GameHub.With(!Saved.Battery)}.";
    private static string Capital(string text) => char.ToUpper(text[0]) + text[1..];

    [ObservableProperty] public partial bool Open { get; private set; }
    [RelayCommand] private void Toggle() => Open = !Open;

    public bool Is30 => There.Target == 30;
    public bool Is40 => There.Target == 40;
    public bool Is60 => There.Target == 60;
    public bool IsMost => HasMost && There.Target == Most;
    public int Most => PerformanceModel.MostOf(hub);
    public bool HasMost => Most > 60;
    public bool IsCustom => There.Target is { } fps && fps != Most && !PerformanceModel.Presets.Contains(fps);
    public bool IsFree => There.Target is null;
    public int Custom { get; private set; } = 45;
    public bool Auto => There.Auto;
    public string AutoText => Auto ? "Automático: sí" : "Automático: no";
    /// <summary>The mode of the console may be another one then, so it is enough that its watts can be changed.</summary>
    public bool CanSave => There.Target is not null && hub.Handheld.Power is not null;
    public bool Saving => There.Saving;
    public string SavingText => Saving ? "Ahorrar vatios: sí" : "Ahorrar vatios: no";

    [RelayCommand] private void Pick(string fps) => Change(there => there.At(fps switch { "free" => null, "custom" => Custom, "most" => Most, _ => int.Parse(fps) }));
    [RelayCommand]
    private void Step(string by)
    {
        Custom = Math.Clamp(Custom + int.Parse(by), GamePlan.LowestTarget, GamePlan.HighestTarget);
        Change(there => there.At(Custom));
    }
    [RelayCommand] private void ToggleAuto() => Change(there => there with { Auto = !there.Auto });
    [RelayCommand] private void ToggleSaving() => Change(there => there with { Saving = !there.Saving });

    private void Change(Func<PowerChoice, PowerChoice> to)
    {
        try { hub.SetOther(game, to); }
        catch (Exception e) when (Trouble.Expected(e)) { say(Trouble.Text(e)); }
        Refresh();
    }

    public void Refresh()
    {
        if (IsCustom) Custom = There.Target!.Value;
        OnPropertyChanged(string.Empty);
    }
}
