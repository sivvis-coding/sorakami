using System.Text.Json;
using SoraKami.Games;

namespace SoraKami.Performance;

/// <summary>Everything about the machine that can make the same game run differently on another day.</summary>
/// <param name="Watts">Those that were left, if some were taken away on purpose.</param>
/// <param name="Mode">The one that the graphics were for, if the player had picked one.</param>
/// <param name="Graphics">The options of the game that make it heavier or lighter, as it opened: later they only change for the next time. Null if nobody knows.</param>
public sealed record Conditions(
    bool OnBattery, string PowerMode, string GpuDriver, int? HoursSinceBoot, bool SleptSinceBoot,
    long FreeMemoryMb, DriverState Driver, IReadOnlyList<string> Helpers, IReadOnlyList<string> GameMods,
    string? GameBuild, IReadOnlyList<string>? ModsByHand = null, int? Watts = null,
    PlayMode? Mode = null, IReadOnlyDictionary<Option, string>? Graphics = null)
{
    // The rest change what is seen of it, and not what it can do.
    private static readonly Option[] NotHeavy = [Option.DisplayMode, Option.Hdr, Option.FrameCap, Option.DynamicFps, Option.Vsync];
    /// <summary>What goes in <see cref="Graphics"/>, written always in the same way: a game may leave our 0.5 as 0.500000.</summary>
    public static IReadOnlyDictionary<Option, string>? Heavy(GameProfile game, IReadOnlyDictionary<Option, string> all) =>
        all.Where(o => !NotHeavy.Contains(o.Key)).ToDictionary(o => o.Key, o => game.Settings?.Options.GetValueOrDefault(o.Key)?.Short(o.Value) ?? o.Value) is { Count: > 0 } heavy ? heavy : null;
}

public sealed record Session(
    string Game, DateTimeOffset Start, double Minutes, int? ChosenFps, int? FinalCap,
    FrameStats Stats, Conditions Conditions, MemoryNeed? Memory = null);

/// <summary>One JSON line per play session, on this machine only.</summary>
public sealed class SessionLog(string path)
{
    private readonly Lock _lock = new();
    private IReadOnlyList<Session>? _all; // the screens ask for it with each button, and it only grows

    public void Add(Session s)
    {
        lock (_lock)
        {
            _all = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, JsonSerializer.Serialize(s) + "\n");
        }
    }

    public IReadOnlyList<Session> Read(string game) { lock (_lock) return [.. (_all ??= ReadAll()).Where(s => s.Game == game)]; }

    private List<Session> ReadAll()
    {
        if (!File.Exists(path)) return [];
        var found = new List<Session>();
        foreach (var line in File.ReadLines(path))
        {
            // A line cut short by a crash or an empty battery must not lose the rest.
            try { if (JsonSerializer.Deserialize<Session>(line) is { } s) found.Add(s); }
            catch (JsonException) { }
        }
        return found;
    }
}
