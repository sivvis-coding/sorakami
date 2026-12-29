using Microsoft.Win32;

namespace SoraKami.Windows;

/// <summary>What a program has been opened for, when it was through a link.</summary>
public enum Linked { No, Panel, GameBar, Nothing }

/// <summary>
/// The links that open SoraKami, for Game Bar, which can do nothing else to a program: with the panel, or by the clock for the panel to be
/// inside Game Bar. Any page or program can use them too, so those two are all there are: they take nothing with them, and anything that is
/// not exactly one of them does nothing.
/// </summary>
public static class PanelLink
{
    public const string Address = "sorakami:panel", ForGameBar = "sorakami:bar";
    private const string Scheme = "sorakami", Classes = @"Software\Classes", Command = Scheme + @"\shell\open\command";
    private static string Me => Environment.ProcessPath!;

    /// <summary>Asked before anything else is made of them: whoever writes the link may have put orders of ours after it.</summary>
    public static Linked Read(IReadOnlyList<string> arguments) =>
        !arguments.Any(a => a.TrimStart().StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase)) ? Linked.No : arguments is [Address] ? Linked.Panel : arguments is [ForGameBar] ? Linked.GameBar : Linked.Nothing;

    /// <summary>It opens this copy.</summary>
    public static bool Get() { using var classes = Registry.CurrentUser.OpenSubKey(Classes); return Opens(classes) == Line(Me); }
    public static void Set(bool on) { using var classes = Registry.CurrentUser.CreateSubKey(Classes); Put(classes, Me, on); }

    /// <summary>The player may have moved the program, or have another version: the one that is open is the one that counts.</summary>
    public static void Follow()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(Classes);
        if (Opens(classes) is { } line && line != Line(Me)) Set(true);
    }

    internal static string? Opens(RegistryKey? classes) { using var command = classes?.OpenSubKey(Command); return command?.GetValue(null) as string; }

    internal static void Put(RegistryKey classes, string exe, bool on)
    {
        if (!on) { classes.DeleteSubKeyTree(Scheme, throwOnMissingSubKey: false); return; }
        using RegistryKey scheme = classes.CreateSubKey(Scheme), command = classes.CreateSubKey(Command);
        scheme.SetValue(null, "URL:SoraKami");
        scheme.SetValue("URL Protocol", ""); // without it Windows does not take it for a link
        command.SetValue(null, Line(exe));
    }

    internal static string Line(string exe) => $"\"{exe}\" \"%1\"";
}
