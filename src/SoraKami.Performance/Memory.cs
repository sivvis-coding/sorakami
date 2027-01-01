using System.Globalization;
using System.Text.Json.Serialization;

namespace SoraKami.Performance;

/// <summary>The memory at one moment, in MB. A console has one for everything, and a part of it is set apart for the graphics.</summary>
/// <param name="Video">What is set apart for the graphics.</param>
/// <param name="VideoUsed">of that, by everybody.</param>
/// <param name="GameVideo">of that, by the game.</param>
/// <param name="Borrowed">What the graphics of the game take of the rest.</param>
/// <param name="Game">What the game takes of the rest for itself.</param>
/// <param name="Free">of the rest.</param>
public sealed record MemoryUse(int Video, int VideoUsed, int GameVideo, int Borrowed, int Game, int Free);

/// <summary>What a game has needed while it was being played: the most of each thing, the least that was left, and how often it was not enough.</summary>
/// <param name="Full">Times that what is set apart for the graphics was full and the game took a good part of the rest.</param>
/// <param name="Short">Times that little was left of the rest.</param>
public sealed record MemoryNeed(int Video, int VideoUsed, int GameVideo, int Game, int Free, int Times = 0, int Full = 0, int Short = 0)
{
    /// <summary>How often somebody has to look, and for how long until it means something. Chosen, not measured.</summary>
    public const int EverySeconds = 10;
    private const int Enough = 3 * 60 / EverySeconds;
    /// <summary>With less than this Windows begins to move things to the disk.</summary>
    public const int Little = 1500;
    private const double AlmostAll = .9;
    private const int GoodPart = 1024; // a game with room to spare took half of this

    public static MemoryNeed Of(MemoryUse now, MemoryNeed? before = null)
    {
        before ??= new(now.Video, 0, 0, 0, int.MaxValue);
        return new(now.Video, Math.Max(before.VideoUsed, now.VideoUsed), Math.Max(before.GameVideo, now.GameVideo), Math.Max(before.Game, now.Game), Math.Min(before.Free, now.Free),
            before.Times + 1, before.Full + (now.VideoUsed >= AlmostAll * now.Video && now.Borrowed >= GoodPart ? 1 : 0), before.Short + (now.Free < Little ? 1 : 0));
    }

    [JsonIgnore] public bool IsEnough => Times >= Enough;
    // A loading screen may fill it for a moment.
    [JsonIgnore] public bool IsFull => IsEnough && Full * 4 >= Times;
    [JsonIgnore] public bool IsShort => IsEnough && Short * 4 >= Times;

    [JsonIgnore] public string Text => $"Memoria: el juego ha llegado a {Gb(GameVideo)} de VRAM y {Gb(Game)} de RAM. Con todo lo demás, {Gb(VideoUsed)} de VRAM de {Gb(Video)}, y han quedado libres {Gb(Free)} de RAM.";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
    internal static string Gb(int mb) => (mb / 1024.0).ToString("0.#", Spanish) + " GB";
}
