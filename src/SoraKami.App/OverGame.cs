namespace SoraKami.App;

public enum Comes { Small, Whole, AsLast }

/// <summary>How SoraKami shows itself over a game.</summary>
/// <param name="How">The size with which it comes when it is called.</param>
/// <param name="LastWhole">The last size used over a game was the whole one.</param>
public sealed record OverGame(Comes How = Comes.Small, bool LastWhole = false)
{
    public bool Whole => How == Comes.Whole || How == Comes.AsLast && LastWhole;
    public bool IsFine => Enum.IsDefined(How);
}
