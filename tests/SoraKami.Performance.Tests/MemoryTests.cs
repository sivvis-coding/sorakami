using System.Text.Json;
using SoraKami.Games;
using SoraKami.Tests;

namespace SoraKami.Performance.Tests;

public class MemoryTests : InFolder
{
    private static readonly int[] Sizes = [512, .. Enumerable.Range(1, 16).Select(gb => gb * 1024)];
    private static readonly MemoryUse Easy = new(8192, 4700, 3600, 500, 2800, 3700); // Crimson Moon on its title screen
    private static readonly MemoryUse Full = new(8192, 7900, 6400, 1600, 3900, 5200);
    private static readonly MemoryUse Short = new(8192, 4700, 3600, 500, 6800, 900);

    private static MemoryNeed Need(params (MemoryUse Use, int Times)[] uses) =>
        uses.SelectMany(u => Enumerable.Repeat(u.Use, u.Times)).Aggregate((MemoryNeed?)null, (before, now) => MemoryNeed.Of(now, before))!;
    private static Advice? Said(MemoryNeed? need, int[]? sizes = null) =>
        Advisor.Advise(new(GameProfile.Generic("Any", "Any.exe", 1), FrameStats.Empty, new(), new Dictionary<Option, string>(), new(null), [], [], Memory: need, VideoSizes: sizes ?? Sizes), null).SingleOrDefault();

    [Fact]
    public void With_room_to_spare_nothing_is_said() => Assert.Null(Said(Need((Easy, 100))));

    [Fact]
    public void Without_having_looked_nothing_is_said() => Assert.Null(Said(null));

    [Fact]
    public void Full_and_with_memory_to_take_it_from_there_should_be_more()
    {
        var said = Said(Need((Full, 18)))!;
        Assert.Equal("Sube la VRAM a 10 GB", said.Title);
        Assert.Contains("reiniciar la consola", said.Why);
        Assert.Contains("todos los juegos", said.Why);
        Assert.False(said.Tested);
        Assert.Null(said.Set);
        Assert.Null(said.Driver);
    }

    [Theory]
    [InlineData(3600, "Sube la VRAM a 9 GB")] // what is left afterwards has to be enough too
    [InlineData(3500, "Baja las texturas del juego")]
    [InlineData(900, "Baja las texturas del juego")]
    public void It_is_not_taken_from_where_it_would_be_missed(int free, string title) => Assert.Equal(title, Said(Need((Full with { Free = free }, 18)))!.Title);

    [Fact]
    public void Short_of_the_rest_and_with_video_to_spare_there_should_be_less() => Assert.Equal("Baja la VRAM a 6 GB", Said(Need((Short, 18)))!.Title);

    [Theory]
    [InlineData(6000, "Baja la VRAM a 7 GB")]
    [InlineData(7200, "Cierra otros programas")]
    public void What_the_game_has_used_is_left_for_it(int used, string title) => Assert.Equal(title, Said(Need((Short with { VideoUsed = used }, 18)))!.Title);

    [Fact]
    public void Never_less_than_four() => Assert.Equal("Cierra otros programas", Said(Need((Short with { Video = 4096, VideoUsed = 1000 }, 18)))!.Title);

    [Fact]
    public void Where_it_cannot_be_changed_nobody_is_sent_to_change_it()
    {
        Assert.Equal("Baja las texturas del juego", Said(Need((Full, 18)), [])!.Title);
        Assert.DoesNotContain("Subir la VRAM", Said(Need((Full, 18)), [])!.Why);
        Assert.Equal("Cierra otros programas", Said(Need((Short, 18)), [])!.Title);
    }

    [Fact]
    public void Three_minutes_are_needed()
    {
        Assert.Null(Said(Need((Full, 17))));
        Assert.Null(Said(Need((Short, 17))));
    }

    [Fact]
    public void A_moment_of_it_is_not_enough()
    {
        Assert.Null(Said(Need((Easy, 90), (Full, 10))));
        Assert.Null(Said(Need((Easy, 90), (Short, 10))));
        Assert.NotNull(Said(Need((Easy, 60), (Full, 20))));
    }

    [Fact]
    public void Full_without_taking_from_the_rest_is_only_well_used() => Assert.Null(Said(Need((Full with { Borrowed = 500 }, 18))));

    [Fact]
    public void It_keeps_the_most_and_the_least()
    {
        var need = Need((Full, 1), (Short, 1), (Easy, 1));
        Assert.Equal(new(8192, 7900, 6400, 6800, 900, 3, 1, 1), need);
        Assert.Equal("Memoria: el juego ha llegado a 6,3 GB de VRAM y 6,6 GB de RAM. Con todo lo demás, 7,7 GB de VRAM de 8 GB, y han quedado libres 0,9 GB de RAM.", need.Text);
    }

    [Fact]
    public void It_is_kept_with_the_session_and_the_old_ones_can_still_be_read()
    {
        var path = Path.Combine(_root, "sessions.jsonl");
        var with = new Session("any", DateTimeOffset.Now, 5, null, null, FrameStats.Empty, new(false, "?", "?", 1, false, 1, new(), [], [], null), Need((Full, 18)));
        new SessionLog(path).Add(with);
        var old = JsonSerializer.SerializeToNode(with)!.AsObject();
        old.Remove("Memory");
        File.AppendAllText(path, old.ToJsonString() + "\n");
        var read = new SessionLog(path).Read("any");
        Assert.Equal(with.Memory, read[0].Memory);
        Assert.Null(read[1].Memory);
    }
}
