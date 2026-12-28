namespace SoraKami.App;

public enum Comes { Small, Whole, AsLast }
public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>How SoraKami shows itself over a game.</summary>
/// <param name="How">The size with which it comes when it is called.</param>
/// <param name="LastWhole">The last size used over a game was the whole one.</param>
/// <param name="Counter">The FPS are in a corner while playing,</param>
/// <param name="Corner">which is this one.</param>
public sealed record OverGame(Comes How = Comes.Small, bool LastWhole = false, bool Counter = false, Corner Corner = Corner.TopLeft)
{
    public bool Whole => How == Comes.Whole || How == Comes.AsLast && LastWhole;
    public bool IsFine => Enum.IsDefined(How) && Enum.IsDefined(Corner);
}
