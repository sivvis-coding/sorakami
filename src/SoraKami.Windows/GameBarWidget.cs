using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using SoraKami.Games;

namespace SoraKami.Windows;

/// <summary>The buttons for Game Bar, which are a program apart: see widget/ in the repository.</summary>
public static partial class GameBarWidget
{
    /// <summary>Its name, and what Windows makes of whoever publishes it.</summary>
    internal const string Family = "SoraKami.Widget_5e8ka2fnwchbw";

    /// <summary>
    /// Brings Game Bar with this widget. Its place in it is the name of the package, the one of the program and its own, as in the manifest.
    /// "launchForeground" is what puts it on the screen, and "launch" would not: https://github.com/microsoft/XboxGameBarSamples/issues/108.
    /// </summary>
    internal const string Address = $"ms-gamebar://launchForeground/activate/{Family}_App_SoraKami";
    /// <summary>The first one with the panel inside. Those before had only buttons.</summary>
    public static Version WithPanel { get; } = new(0, 5, 0, 0);

    /// <summary>Only when the player has asked for it, because it comes over the game. Windows does not say whether it has come.</summary>
    /// <exception cref="PlayerException">There is no Game Bar.</exception>
    public static void Show()
    {
        if (Of("Microsoft.XboxGamingOverlay_8wekyb3d8bbwe").Length == 0) throw new PlayerException("Falta Game Bar. Instala «Xbox Game Bar» desde Microsoft Store."); // or Windows would ask what to open it with
        FrontWindow.LetOthers();
        try { Process.Start(new ProcessStartInfo(Address) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) { throw new PlayerException($"Windows no ha abierto Game Bar. Ábrela con el botón Xbox. Detalle técnico: {e.Message}"); }
    }

    /// <summary>The one that this player has, or null.</summary>
    public static Version? Installed() => Of(Family).Max();

    internal static unsafe Version[] Of(string family)
    {
        const int Short = 122; // as it should be, because there is still nowhere to put them
        uint count = 0, length = 0;
        if (GetPackagesByPackageFamily(family, ref count, null, ref length, null) != Short) return [];
        var (names, letters) = (new nint[count], new char[length]);
        fixed (nint* name = names)
        fixed (char* letter = letters)
            return GetPackagesByPackageFamily(family, ref count, name, ref length, letter) != 0 ? [] : [.. names.Select(n => In(new((char*)n))).OfType<Version>()];
    }

    /// <summary>Name_Version_Machine_Resources_Publisher, as Windows calls each one.</summary>
    internal static Version? In(string name) => name.Split('_') is [_, var version, ..] && Version.TryParse(version, out var it) ? it : null;

    /// <summary>
    /// Windows shows its own confirmation, because it carries no signature. If the player says yes with the account of somebody else, it is
    /// for them that it is installed: whether it is here is what <see cref="Installed"/> says next.
    /// </summary>
    /// <returns>False if the player says no.</returns>
    /// <exception cref="PlayerException">Windows could not.</exception>
    public static Task<bool> Install(string package, string sha256) => Task.Run(async () => await PowerShell.Code(Order(package, sha256), asAdministrator: true) switch // it waits for them
    {
        null => false,
        0 => true,
        Changed => throw new PlayerException("El widget que he bajado ha cambiado antes de instalarlo, así que no lo he instalado. Vuelve a pulsar."),
        { } code => throw new PlayerException($"Windows no ha podido instalar el widget. Reinicia la consola y vuelve a pulsar. Si sigue igual, apúntalo en «Algo va mal». Detalle técnico: 0x{code:X8}."),
    });
    internal const int Changed = 2;

    /// <summary>
    /// The path may have the name of the player in it, so it goes in letters that mean nothing there. And any program of theirs could change
    /// the file, or the folder, while they are asked. So what is looked at and installed is a copy, where only an administrator can write.
    /// That the copy cannot be deleted afterwards says nothing about how it has gone.
    /// </summary>
    internal static string Order(string package, string sha256) =>
        $"$path = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{Convert.ToBase64String(Encoding.UTF8.GetBytes(package))}')); "
        + $"$mine = [IO.Path]::Combine({Safe}, [guid]::NewGuid().ToString() + '.msix'); "
        + "try { [IO.File]::Copy($path, $mine); "
        + $"if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes($mine))).Replace('-', '') -ne '{Convert.ToHexString(Convert.FromHexString(sha256))}') {{ exit {Changed} }}; "
        + $"{Add}; exit 0 }} catch {{ exit $_.Exception.GetBaseException().HResult }} finally {{ try {{ [IO.File]::Delete($mine) }} catch {{ }} }}";
    internal const string Safe = "[Environment]::GetFolderPath('ProgramFiles')"; // not from the environment, which is of the player
    internal const string Add = "Add-AppxPackage -Path $mine -AllowUnsigned -ForceTargetApplicationShutdown"; // Game Bar may have the one before open

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int GetPackagesByPackageFamily(string family, ref uint count, nint* names, ref uint length, char* letters);
}
