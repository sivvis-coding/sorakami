using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace SoraKami.Updates.Tests;

public sealed class UpdaterTests : InFolder
{
    private static readonly byte[] New = RandomNumberGenerator.GetBytes(300_000);
    private static readonly string Hash = Convert.ToHexString(SHA256.HashData(New)).ToLowerInvariant();
    private readonly GitHub _hub = new();
    private readonly string _exe, _folder;
    private readonly List<string> _tried = [];
    private bool _starts = true;

    public UpdaterTests()
    {
        (_exe, _folder) = (Path.Combine(_root, "app", "My SoraKami (1).exe"), Path.Combine(_root, "update"));
        Directory.CreateDirectory(Path.GetDirectoryName(_exe)!);
        File.WriteAllText(_exe, "old");
    }

    private Updater Updater(string? exe = "", string current = "0.1.9") =>
        new(new HttpClient(_hub), current, exe == "" ? _exe : exe, _folder, f => { _tried.Add(f); Assert.Equal(New, File.ReadAllBytes(f)); return Task.FromResult(_starts); });

    private static string Release(string tag, string? digest = null, string? address = null, bool draft = false, string name = "SoraKami.exe", long? size = null) => $$"""
        {"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":true,"assets":[{"name":"SHA256.txt","size":80,"digest":null,"browser_download_url":"https://github.com/x"},
         {"name":"{{name}}","size":{{size ?? New.Length}},"digest":"{{digest ?? "sha256:" + Hash}}","browser_download_url":"{{address ?? $"https://github.com/sivvis-coding/omnikami/releases/download/{tag}/SoraKami.exe"}}"}]}
        """;

    private sealed class GitHub : HttpMessageHandler
    {
        public string Releases = "[]";
        public byte[] File = New;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public bool Offline;
        public readonly List<HttpRequestMessage> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage asked, CancellationToken stop)
        {
            Asked.Add(asked);
            if (Offline) throw new HttpRequestException("No such host is known.");
            return Task.FromResult(new HttpResponseMessage(asked.Headers.Range is null ? Status : HttpStatusCode.PartialContent)
                { Content = asked.RequestUri!.Host == "api.github.com" ? new StringContent(Releases, Encoding.UTF8) : new ByteArrayContent(File[(int)(asked.Headers.Range?.Ranges.Single().From ?? 0)..]) });
        }
    }

    private const string Widget = "SoraKami.Widget.msix";
    private static string WithWidget(string tag, string? digest = null, string? address = null) =>
        Release(tag, digest, address ?? $"https://github.com/sivvis-coding/sorakami/releases/download/{tag}/{Widget}", name: Widget);

    [Fact]
    public async Task Brings_the_newest_widget_there_is_though_it_is_not_in_the_last_version()
    {
        _hub.Releases = $"[{Release("v0.4.3")},{WithWidget("v0.4.0")},{WithWidget("v0.4.2")}]";
        List<double> parts = [];
        var (file, hash) = await Updater(exe: null, current: "9.9.9").BringWidget(parts.Add); // the one of this SoraKami says nothing about it
        Assert.Equal(New, File.ReadAllBytes(file));
        Assert.Equal((Hash, 1d), (hash, parts[^1]));
        Assert.EndsWith("/v0.4.2/" + Widget, _hub.Asked[^1].RequestUri!.ToString());
        Assert.Empty(_tried); // it is not a program to be opened
        Assert.Equal("old", File.ReadAllText(_exe));
    }

    [Fact]
    public async Task A_widget_from_elsewhere_is_not_there()
    {
        const string Said = "No encuentro el widget en la página de SoraKami. Prueba otro día.";
        foreach (var bad in new[] { Release("v0.4.2"), WithWidget("v0.4.2", digest: ""), WithWidget("v0.4.2", address: "https://example.com/" + Widget), WithWidget("v0.4.2", address: $"https://github.com/sivvis-coding/sorakami/releases/download/v0.4.0/{Widget}") })
        {
            _hub.Releases = $"[{bad}]";
            Assert.Equal(Said, (await Assert.ThrowsAsync<UpdateException>(() => Updater().BringWidget(_ => { }))).Message);
        }
        Assert.All(_hub.Asked, a => Assert.Equal("api.github.com", a.RequestUri!.Host));
    }

    [Fact]
    public async Task A_widget_that_is_not_whole_is_not_kept()
    {
        _hub.Releases = $"[{WithWidget("v0.4.2", digest: "sha256:" + new string('0', 64))}]";
        Assert.StartsWith("Lo descargado no es lo que esperaba", (await Assert.ThrowsAsync<UpdateException>(() => Updater().BringWidget(_ => { }))).Message);
        Assert.Empty(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories));
        _hub.Offline = true;
        Assert.StartsWith("No he podido buscar el widget.", (await Assert.ThrowsAsync<UpdateException>(() => Updater().BringWidget(_ => { }))).Message);
    }

    [Theory]
    [InlineData("0.1.9", "0.1.10")] // it is not the order of the letters
    [InlineData("0.1.10", null)]
    [InlineData("0.2.0", null)] // never back
    public async Task Finds_the_newest(string current, string? expected)
    {
        _hub.Releases = $"[{Release("v0.1.8")},{Release("v0.1.10")},{Release("v0.1.9")}]";
        Assert.Equal(expected, (await Updater(current: current).Look())?.Version.ToString());
        Assert.Equal("SoraKami", _hub.Asked.Single().Headers.UserAgent.ToString()); // and nothing about who asks
    }

    [Theory]
    [InlineData("omnikami")]
    [InlineData("sorakami")]
    public async Task Finds_it_with_either_name_of_the_repository(string repository)
    {
        var address = $"https://github.com/sivvis-coding/{repository}/releases/download/v0.2.0/SoraKami.exe";
        _hub.Releases = $"[{Release("v0.2.0", address: address)}]";
        Assert.Equal(address, (await Updater().Look())?.Address.ToString());
    }

    [Fact]
    public async Task What_cannot_be_trusted_is_not_there()
    {
        const string From = "https://github.com/sivvis-coding/omnikami/releases/download/";
        string[] bad =
        [
            Release("v0.2.0", digest: ""), Release("v0.2.0", digest: "md5:" + Hash), Release("v0.2.0", digest: "sha256:abc"),
            Release("v0.2.0", address: "https://example.com/SoraKami.exe"), Release("v0.2.0", address: From + "v0.1.0/SoraKami.exe"),
            Release("v0.2.0", address: From + "v0.2.0/../../../../../other/SoraKami.exe"),
            Release("v0.2.0", address: "https://github.com/sivvis-coding/other/releases/download/v0.2.0/SoraKami.exe"), Release("v0.2.0", address: From + "v0.2.0/OmniKami.exe"),
            Release("v0.2.0", draft: true), Release("v0.2.0", name: "Other.exe"), Release("v0.2.0", name: "OmniKami.exe"), Release("v0.2.0", size: 0), Release("v0.2.0", size: 900_000_000),
            Release("0.2.0"), Release("v0.2"), Release("v0.2.0-beta"), Release("v99999999999.0.0"), "null", "{}", """{"tag_name":"v0.2.0","assets":[null]}""",
        ];
        _hub.Releases = $"[{string.Join(',', bad)}]";
        Assert.Null(await Updater().Look());
        _hub.Releases = $"[{string.Join(',', bad)},{Release("v0.1.10")}]"; // and they do not hide the good one
        Assert.Equal(new(0, 1, 10), (await Updater().Look())!.Version);
    }

    [Theory]
    [InlineData("<html>", false, HttpStatusCode.OK)]
    [InlineData("[]", true, HttpStatusCode.OK)]
    [InlineData("[]", false, HttpStatusCode.Forbidden)] // too many questions from the same place
    public async Task Says_it_when_GitHub_does_not_help(string answer, bool offline, HttpStatusCode status)
    {
        (_hub.Releases, _hub.Offline, _hub.Status) = (answer, offline, status);
        await Assert.ThrowsAsync<UpdateException>(() => Updater().Look());
    }

    [Fact]
    public async Task One_that_has_just_been_built_never_asks()
    {
        Assert.Null(await Updater(exe: null).Look());
        Assert.Empty(_hub.Asked);
    }

    private async Task<Update> Found() { _hub.Releases = $"[{Release("v0.1.10")}]"; return (await Updater().Look())!; }

    [Fact]
    public async Task The_new_one_takes_the_same_place_with_the_same_name()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "SoraKami-0.1.7.exe.part"), "of another time");
        var progress = new List<double>();
        var fresh = await Updater().Prepare(await Found(), progress.Add);
        Assert.Equal(1, progress[^1]);
        Assert.Equal([fresh], Directory.GetFiles(_folder));
        Assert.Equal([fresh], _tried);
        Assert.Equal("old", File.ReadAllText(_exe)); // it is still open

        Assert.True(Updates.Updater.Replace(_exe));
        Assert.Equal(New, File.ReadAllBytes(_exe));
        Assert.Equal("old", File.ReadAllText(_exe + ".old")); // until it is known to work
        Updater(current: "0.1.10").Tidy();
        Assert.Equal([_exe], Directory.GetFiles(Path.GetDirectoryName(_exe)!));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task What_is_here_already_is_not_downloaded_again()
    {
        var update = await Found();
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, "SoraKami-0.1.10.exe.part"), New[..1000]);
        await Updater().Prepare(update, _ => { });
        Assert.Equal(1000, _hub.Asked[^1].Headers.Range!.Ranges.Single().From);
        int asked = _hub.Asked.Count;
        await Updater().Prepare(update, _ => { }); // the player had not let it take its place
        Assert.Equal(asked, _hub.Asked.Count);
        File.WriteAllText(Path.Combine(_folder, "SoraKami-0.1.10.exe"), "something else");
        await Updater().Prepare(update, _ => { });
        Assert.Equal(asked + 1, _hub.Asked.Count);
    }

    [Theory]
    [InlineData("other", "no es lo que esperaba")]
    [InlineData("doesNotStart", "no arranca en esta consola")]
    [InlineData("offline", "Mira la conexión")]
    [InlineData("protected", "No he podido guardar")]
    public async Task If_it_cannot_be_nothing_changes(string trouble, string says)
    {
        var update = await Found();
        int asked = _hub.Asked.Count;
        if (trouble == "other") _hub.File = RandomNumberGenerator.GetBytes(New.Length);
        if (trouble == "doesNotStart") _starts = false;
        if (trouble == "offline") _hub.Offline = true;
        // Nothing can be put beside the program: found out before downloading.
        var beside = trouble == "protected" ? new FileStream(_exe + ".new", FileMode.Create, FileAccess.Write, FileShare.None) : null;
        var e = await Assert.ThrowsAsync<UpdateException>(() => Updater().Prepare(update, _ => { }));
        beside?.Dispose();
        Assert.Contains(says, e.Message);
        if (trouble == "protected") Assert.Equal(asked, _hub.Asked.Count);
        Assert.Equal("old", File.ReadAllText(_exe));
        (_hub.File, _starts, _hub.Offline) = (New, true, false);
        await Updater().Prepare(update, _ => { }); // and trying again works
        Assert.True(Updates.Updater.Replace(_exe));
    }

    [Fact]
    public void If_the_last_step_fails_the_old_one_comes_back()
    {
        Assert.False(Updates.Updater.Replace(_exe)); // there is no new one beside it
        Assert.Equal("old", File.ReadAllText(_exe));
        Assert.Equal([_exe], Directory.GetFiles(Path.GetDirectoryName(_exe)!));
    }
}
