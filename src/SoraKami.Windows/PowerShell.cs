using System.ComponentModel;
using System.Diagnostics;

namespace SoraKami.Windows;

/// <summary>The one that comes with Windows, for the few things that it only lets be done from there.</summary>
internal static class PowerShell
{
    /// <param name="command">Without double quotes. It may run as administrator: nothing in it can be text that somebody else wrote.</param>
    /// <param name="asAdministrator">Windows shows its own confirmation.</param>
    /// <returns>False if the player says no, or it fails.</returns>
    public static async Task<bool> Run(string command, bool asAdministrator) => await Code(command, asAdministrator) == 0;

    /// <returns>What it ends with: 0 if it goes well. Null if the player says no.</returns>
    public static async Task<int?> Code(string command, bool asAdministrator)
    {
        // At the first thing that fails it ends: by itself it would go on with the next one, whatever that is.
        // Only Windows' own modules: one in the player's documents would run as administrator.
        var start = new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"$ErrorActionPreference = 'Stop'; $env:PSModulePath = $PSHOME + '\\Modules'; {command}\"")
            { UseShellExecute = asAdministrator, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        if (asAdministrator) start.Verb = "runas";
        try
        {
            using var p = Process.Start(start)!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception) { return null; } // the player said no
    }
}
