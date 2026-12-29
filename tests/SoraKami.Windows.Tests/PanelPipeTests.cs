using System.Collections.Concurrent;
using System.IO.Compression;
using System.IO.Pipes;

namespace SoraKami.Windows.Tests;

public sealed class PanelPipeTests : IDisposable
{
    private readonly string _name = $"sorakami-test-{Guid.NewGuid():N}";
    private readonly ConcurrentQueue<PanelAct> _said = [];
    private readonly PanelPipe _pipe;
    private static readonly PanelAct Hello = new(PanelSays.Hello, PanelAct.Version);

    public PanelPipeTests()
    {
        _pipe = new(() => new(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous)) { Silence = TimeSpan.FromSeconds(.4), Rest = TimeSpan.FromMilliseconds(20), Wanted = () => _wanted };
        _pipe.Said += _said.Enqueue;
        _pipe.Start();
    }
    private bool _wanted = true;
    public void Dispose() => _pipe.Dispose();

    private async Task<NamedPipeClientStream> Come(params PanelAct[] says)
    {
        var client = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        foreach (var act in says) await client.WriteAsync(act.ToBytes());
        return client;
    }

    /// <summary>As the widget does, it tries until it is attended: outside Windows, who comes while the last one is leaving may be left with it.</summary>
    private async Task<NamedPipeClientStream> ComeBack(params PanelAct[] says)
    {
        for (int before = _said.Count, tries = 0; ; tries++)
        {
            NamedPipeClientStream? client = null;
            try
            {
                client = await Come(says);
                for (int i = 0; i < 200; i++, await Task.Delay(5)) if (_said.Count > before) return client;
            }
            catch (IOException) when (tries < 10) { }
            client?.Dispose();
            Assert.True(tries < 10, "Nobody attends");
        }
    }

    private async Task Heard(params PanelSays[] what)
    {
        for (int i = 0; i < 1000 && _said.Count < what.Length; i++) await Task.Delay(5);
        Assert.Equal(what, _said.Take(what.Length).Select(a => a.What)); // in a slow machine it may have gone quiet since
    }

    private static async Task<bool> Closed(Stream client)
    {
        using var enough = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { return await client.ReadAsync(new byte[1], enough.Token) == 0; } catch (IOException) { return true; }
    }

    [Fact]
    public async Task What_the_widget_says_arrives_and_when_it_goes_nobody_is_looking()
    {
        using (await Come(Hello, new(PanelSays.Size, 705, 1080, 150), new(PanelSays.Shown), new(PanelSays.Press, 4)))
            await Heard(PanelSays.Size, PanelSays.Shown, PanelSays.Press);
        await Heard(PanelSays.Size, PanelSays.Shown, PanelSays.Press, PanelSays.Hidden);
        Assert.Equal(new(PanelSays.Size, 705, 1080, 150), _said.First());
        using var again = await ComeBack(Hello, new(PanelSays.Shown));
        await Heard(PanelSays.Size, PanelSays.Shown, PanelSays.Press, PanelSays.Hidden, PanelSays.Shown);
    }

    /// <summary>Windows stops it with its connection open. The microphone may be too.</summary>
    [Fact]
    public async Task One_that_goes_quiet_is_not_seen_until_it_says_so_again()
    {
        using var client = await Come(Hello, new(PanelSays.Shown));
        await Heard(PanelSays.Shown, PanelSays.Hidden);
        await client.WriteAsync(new PanelAct(PanelSays.Shown).ToBytes());
        await Heard(PanelSays.Shown, PanelSays.Hidden, PanelSays.Shown, PanelSays.Hidden);
    }

    [Fact]
    public async Task Pictures_come_out_as_they_went_in()
    {
        using var client = await Come(Hello, new(PanelSays.Shown));
        await Heard(PanelSays.Shown);
        var picture = Enumerable.Range(0, 30 * 20 * 4).Select(i => (byte)(i * 7)).ToArray();
        var sent = _pipe.Show(30, 20, picture); // in Windows it ends when somebody has read it
        var head = new byte[PanelPicture.Length];
        await client.ReadExactlyAsync(head);
        var it = PanelPicture.Read(head)!.Value;
        Assert.Equal((30, 20), (it.Width, it.Height));
        var packed = new byte[it.Packed];
        await client.ReadExactlyAsync(packed);
        await sent;
        var got = new byte[it.Bytes];
        using var inflate = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        inflate.ReadExactly(got);
        Assert.Equal(picture, got);
    }

    [Fact]
    public async Task Another_version_is_told_so()
    {
        using var client = await Come(Hello with { A = PanelAct.Version + 1 });
        var head = new byte[PanelPicture.Length];
        await client.ReadExactlyAsync(head);
        Assert.Equal(PanelPicture.Strangers, PanelPicture.Read(head));
        Assert.Empty(_said);
    }

    [Theory]
    [InlineData(new byte[] { 7, 0, 0, 0, 0, 0, 0, 0 })] // no greeting
    [InlineData(new byte[] { 1, 0, 1, 0, 0, 0, 0, 0, 99, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0, 0 })] // twice
    [InlineData(new byte[] { 1, 0, 1 })] // and nothing else
    public async Task Who_says_anything_else_is_left(byte[] says)
    {
        using var client = await Come();
        await client.WriteAsync(says);
        Assert.True(await Closed(client));
        Assert.Empty(_said);
        using var other = await ComeBack(Hello, new(PanelSays.Shown)); // and the next one is attended
        await Heard(PanelSays.Shown);
    }

    [Fact]
    public async Task If_the_player_does_not_want_it_nobody_is_attended()
    {
        _wanted = false;
        using var client = await Come(Hello);
        Assert.True(await Closed(client));
    }

    [Fact]
    public void The_buttons_are_the_same_in_both()
    {
        foreach (var button in Enum.GetValues<PanelPad>()) Assert.Equal($"{button}", $"{(Pad)(short)button}");
    }

    [Fact]
    public void Only_a_picture_that_can_be_is_read()
    {
        Assert.Equal(new(10, 20, 30), PanelPicture.Read(new PanelPicture(10, 20, 30).ToBytes()));
        foreach (var bad in new PanelPicture[] { new(0, 20, 30), new(-1, 20, 30), new(5000, 20, 30), new(10, 20, 0), new(10, 20, 10_000_000) }) Assert.Null(PanelPicture.Read(bad.ToBytes()));
        Assert.Null(PanelPicture.Read(new byte[5]));
    }

    [Fact]
    public void In_Windows_only_this_player_and_the_widget_can_open_it()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.StartsWith("S-1-15-2-", PanelPipe.Sid(GameBarWidget.Family).Value);
    }
}
