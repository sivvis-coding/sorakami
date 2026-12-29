using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SoraKami.Games;

namespace SoraKami.App.Models;

/// <summary>Puts the widget in Game Bar, and says when the one there is an old one.</summary>
/// <param name="turnOn">Has Game Bar be able to open SoraKami, without which the widget does nothing. False if it could not, and it has said why.</param>
/// <param name="say">How it has gone.</param>
public sealed partial class GameBarModel(GameHub hub, Action<Action> onScreen, Func<bool> turnOn, Action<string> say) : ObservableObject
{
    private Version? _there;

    /// <summary>There is none, or it is an old one.</summary>
    public bool Offers => _there is null || IsOld;
    public bool IsOld => _there is not null && _there < Facts.Widget;
    public string InstallText => IsOld ? "Actualizar el widget de Game Bar" : "Instalar el widget de Game Bar";
    public string OldText => IsOld ? $"Tu widget de Game Bar es antiguo: tienes el {_there!.ToString(3)} y ya hay el {Facts.Widget.ToString(3)}." : "";
    public string Why => "Lo bajo de la página de SoraKami en GitHub. No lleva firma, así que Windows te pedirá permiso de administrador.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanInstall))] public partial bool Busy { get; private set; }
    public bool CanInstall => Offers && !Busy;
    [ObservableProperty] public partial int Percent { get; private set; }

    /// <summary>It may have been put or taken out with Windows.</summary>
    public void Look()
    {
        _there = hub.Handheld.Widget;
        foreach (var what in new[] { nameof(Offers), nameof(IsOld), nameof(InstallText), nameof(OldText), nameof(CanInstall) }) OnPropertyChanged(what);
    }

    [RelayCommand]
    private async Task Install()
    {
        if (Busy) return;
        (Busy, Percent) = (true, 0);
        say("Bajando el widget…");
        try
        {
            var (file, sha256) = await hub.Handheld.Updates.BringWidget(part => onScreen(() => Percent = (int)(part * 100)));
            say("Windows te va a pedir permiso. Dile que sí.");
            bool done = await hub.Handheld.InstallWidget(file, sha256);
            Look();
            if (Offers)
            {
                say(done ? "Windows dice que lo ha instalado, pero aquí no está. Si has dado permiso con la cuenta de otra persona, está en la suya: hazlo con la tuya."
                    : "Windows no ha instalado el widget. Vuelve a pulsar y, cuando te pida permiso, dile que sí.");
                return;
            }
            Tidy(file);
            if (turnOn()) say("Hecho. Abre Game Bar con el botón Xbox y elige el widget de SoraKami: el panel sale ahí mismo.");
        }
        catch (Exception e) when (Trouble.Expected(e)) { say(Trouble.Text(e)); }
        finally { Busy = false; }
    }

    private static void Tidy(string file)
    {
        try { SafeFile.Remove(file); }
        catch (Exception e) when (Trouble.Expected(e)) { } // the widget is there all the same, and the next one goes over it
    }
}
