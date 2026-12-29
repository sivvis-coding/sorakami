using SoraKami.Games;

namespace SoraKami.Performance;

/// <summary>
/// The only way to change the driver. It writes down how everything was before the first change, on
/// disk, so it can be put back even if the app or the machine dies in between.
/// </summary>
public sealed class DriverGuard(IAmdDriver driver, string undoFile)
{
    /// <param name="Until">What there was until the last change, and still is if the app died before the driver got it.</param>
    /// <param name="Undone">The limit, when somebody else has put back the one there was before ours.</param>
    private sealed record Undo(DriverState Before, DriverState After, DriverState? Until = null, Undone? Undone = null);
    private sealed record Undone(Setting Before, Setting After);
    private readonly Lock _lock = new();
    private DriverState _left = new(); // how it was left from here, also what was already so
    private bool _known; // how the last change ended, because it was made from here

    public bool Changed => File.Exists(undoFile);

    public DriverState Read() { lock (_lock) return driver.Read(); }
    public Setting? ReadCap() { lock (_lock) return driver.ReadCap(); }

    /// <summary>What of <paramref name="now"/> somebody else has changed since it was left from here.</summary>
    public DriverState Theirs(DriverState now) { lock (_lock) return now.Unlike(_left); }

    /// <summary>The limit there is now is the one there was before the first of ours.</summary>
    public bool IsUndone(Setting? cap) { lock (_lock) return cap is { } its && SafeFile.Read<Undo>(undoFile)?.Before.Cap is { } before && its.SameEffect(before); }

    /// <summary>What of <paramref name="now"/> is not as it was left from here, but as it was before the first change.</summary>
    public DriverState PutBack(DriverState now)
    {
        lock (_lock)
        {
            var theirs = now.Unlike(_left);
            if (theirs == new DriverState() || SafeFile.Read<Undo>(undoFile)?.Before is not { } before) return new(); // almost always, without going to disk
            return theirs.Where(of => of(now) is { } its && of(before) is { } was && its.SameEffect(was));
        }
    }

    // Some programs have a limit for each game: with the game in front theirs is the one there is, and when it is not, ours is back. Nobody
    // has chosen it then, so what there was before the first one is still what has to go back. Not so with what is only on or off, where
    // somebody may well have wanted it one way and then the other.
    private static Undo Recall(Undo undo, DriverState now) => undo.Undone is { } u && now.Cap is { } its && its.SameEffect(u.After)
        ? undo with { Before = undo.Before with { Cap = u.Before }, After = undo.After with { Cap = u.After }, Undone = null } : undo;

    /// <param name="anyway">The limit is sent even if it is the one there seems to be. After another program has changed it, the driver may
    /// go on saying the one from before, and then the player would choose theirs and nothing would happen. Only if there is a way back for it.</param>
    public void Write(DriverState wanted, bool anyway = false)
    {
        lock (_lock)
        {
            var now = driver.Read();
            var change = wanted.Unlike(now);
            var undo = Recall(SafeFile.Read<Undo>(undoFile) ?? new(new(), new()), now);
            // What is not as we left it somebody else has chosen since. That is what they will want back, even if they end up with ours.
            var ours = undo.After.Where(of => of(now) is not { } its || Ours(undo, of, its));
            var next = new Undo(undo.Before.Only(ours).Or(now.Only(change)), change.Or(ours), change == new DriverState() ? undo.Until : now.Only(change), Lost());
            if (next != undo) SafeFile.Write(undoFile, next);
            var sent = anyway && now.Cap is not null && next.Before.Cap is not null ? change with { Cap = wanted.Cap } : change;
            if (sent != new DriverState())
            {
                _known = false;
                try { driver.Write(sent); }
                catch (DriverException)
                {
                    // Part of it, or nothing, was done. What the driver has now is what we left there.
                    var left = driver.Read().Only(change);
                    SafeFile.Write(undoFile, next with { After = left.Or(next.After) });
                    (_left, _known) = (left.Or(wanted.Where(of => of(change) is null)).Or(_left), true);
                    throw;
                }
                _known = true;
            }
            _left = wanted.Or(_left);

            Undone? Lost()
            {
                if (change.Cap is not null || ours.Cap is not null || now.Cap is not { } its) return change.Cap is null && now.Cap is null ? undo.Undone : null;
                if (undo is { Before.Cap: { } before, After.Cap: { } after }) return its.SameEffect(before) ? new(before, after) : null;
                return undo.Undone is { } u && its.SameEffect(u.Before) ? u : null; // with any other, somebody has chosen it
            }
        }
    }

    /// <summary>Puts back what SoraKami changed, unless somebody else has changed it since.</summary>
    /// <returns>False if the driver would not report some option, which is then still to be put back.</returns>
    public bool Restore()
    {
        lock (_lock)
        {
            _left = new();
            if (!Changed) return true;
            if (SafeFile.Read<Undo>(undoFile) is { } kept)
            {
                var now = driver.Read();
                var undo = Recall(kept, now);
                driver.Write(undo.Before.Where(of => of(now) is { } its && Ours(undo, of, its)));
                // An option that the driver would not report may still be as we left it: try again next time.
                var pending = undo.Before.Where(of => of(now) is null);
                if (pending != new DriverState()) { SafeFile.Write(undoFile, new Undo(pending, undo.After.Only(pending), undo.Until)); return false; }
            }
            File.Delete(undoFile);
            return true;
        }
    }

    private bool Ours(Undo undo, Func<DriverState, Setting?> of, Setting now) =>
        of(undo.After) is { } left && now.SameEffect(left) || !_known && undo.Until is { } until && of(until) is { } was && now.SameEffect(was);
}
