namespace SoraKami.Windows.Tests;

public class VideoMemoryTests
{
    /// <summary>What a ROG Xbox Ally X answered, with 8 GB set apart.</summary>
    private const string Answer = "1200010000200000000200040008000C001000140018001C002000240028002C003000340038003C0040";

    private static byte[] Said(string hex) { var all = new byte[1024]; Convert.FromHexString(hex.Replace(" ", "")).CopyTo(all, 0); return all; }

    [Fact]
    public void The_console_says_what_can_be_set_apart() => Assert.Equal([512, .. Enumerable.Range(1, 16).Select(gb => gb * 1024)], AsusPower.Sizes(Said(Answer)));

    [Theory]
    [InlineData("03000300 04000000 0100 0200", 512, 1024)] // in halves of a GB
    [InlineData("03000000 00200000 0002 0004")] // it has none of it
    [InlineData("03000900 00200000 0002 0004")] // or it is broken
    [InlineData("00000000")]
    public void Only_what_it_says(string hex, params int[] sizes) => Assert.Equal(sizes, AsusPower.Sizes(Said(hex)));

    [Fact]
    public void A_list_longer_than_the_answer_ends_with_it() => Assert.Equal(508, AsusPower.Sizes([.. Said("FFFF0100").Select((b, i) => i < 8 ? b : (byte)1)]).Count);

    [Fact]
    public void Of_a_program_that_is_not_there_nothing_is_said() => Assert.Null(VideoMemory.Of(int.MaxValue, 8192));
}
