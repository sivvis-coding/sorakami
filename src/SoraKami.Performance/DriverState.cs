using SoraKami.Games;

namespace SoraKami.Performance;

public readonly record struct Setting(bool On, int Value)
{
    /// <summary>A limit that is on at the most that the driver admits is none, and no other option goes that far.</summary>
    private bool Acts => On && Value < LiveState.NoCap;

    /// <summary>When neither does anything, the value makes no difference.</summary>
    public bool SameEffect(Setting other) => Acts == other.Acts && (!Acts || Value == other.Value);
}

/// <summary>The Radeon driver options SoraKami uses. Null means "not available here" or "do not touch".</summary>
public sealed record DriverState(Setting? Cap = null, Setting? Rsr = null, Setting? Ris = null, Setting? Afmf = null)
{
    /// <summary>This one, and where it says nothing, the other.</summary>
    public DriverState Or(DriverState other) => new(Cap ?? other.Cap, Rsr ?? other.Rsr, Ris ?? other.Ris, Afmf ?? other.Afmf);

    /// <summary>It scales the image, so the game runs in another way, whoever has turned it on.</summary>
    internal bool Scales => Rsr is { On: true };

    /// <summary>Only the options that the other one mentions.</summary>
    internal DriverState Only(DriverState other) => Where(of => of(other) is not null);

    /// <summary>Only the options that the other one has too, and in another way.</summary>
    internal DriverState Unlike(DriverState other) => Where(of => of(this) is { } mine && of(other) is { } its && !mine.SameEffect(its));

    /// <summary>Only the options of which two plans say the same.</summary>
    internal DriverState WhereSame(GamePlan a, GamePlan b) => Where(of => of(a.Driver ?? new()) == of(b.Driver ?? new()));

    internal DriverState Where(Func<Func<DriverState, Setting?>, bool> keep) => new(
        keep(s => s.Cap) ? Cap : null, keep(s => s.Rsr) ? Rsr : null, keep(s => s.Ris) ? Ris : null, keep(s => s.Afmf) ? Afmf : null);
}

public interface IAmdDriver : IDisposable
{
    string GpuName { get; }
    IReadOnlyList<string> Problems { get; }
    DriverState Read();
    /// <summary>Only the FPS limit, which is asked for every few seconds during a game.</summary>
    Setting? ReadCap() => Read().Cap;
    /// <summary>Changes only what <paramref name="wanted"/> mentions.</summary>
    /// <exception cref="DriverException">The driver refused.</exception>
    void Write(DriverState wanted);
    (int Min, int Max) CapRange();
}

public class DriverException(string message) : PlayerException(message);
