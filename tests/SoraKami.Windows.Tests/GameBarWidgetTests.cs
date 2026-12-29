using SoraKami.Games;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SoraKami.Windows.Tests;

public sealed class GameBarWidgetTests
{
    private static readonly string Hash = new('A', 64);

    [Fact]
    public void It_is_looked_for_by_the_name_that_Windows_gives_it()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "SoraKami.slnx"))) folder = folder.Parent!;
        var identity = XDocument.Load(Path.Combine(folder.FullName, "widget", "Package.appxmanifest")).Root!.Elements().Single(e => e.Name.LocalName == "Identity");
        // The first 64 bits, five at a time.
        var bits = string.Concat(SHA256.HashData(Encoding.Unicode.GetBytes(identity.Attribute("Publisher")!.Value))[..8].Select(b => $"{b:b8}")) + "0";
        var publisher = string.Concat(bits.Chunk(5).Select(five => "0123456789abcdefghjkmnpqrstvwxyz"[Convert.ToInt32(new string(five), 2)]));
        Assert.Equal(GameBarWidget.Family, $"{identity.Attribute("Name")!.Value}_{publisher}");
        // And Game Bar, by that, the program and the widget in it.
        string Id(string of) => identity.Document!.Descendants().Single(e => e.Name.LocalName == of).Attribute("Id")!.Value;
        Assert.Equal(GameBarWidget.Address, $"ms-gamebar://launchForeground/activate/{GameBarWidget.Family}_{Id("Application")}_{Id("AppExtension")}");
    }

    [Theory]
    [InlineData("SoraKami.Widget_0.4.2.0_x64__5e8ka2fnwchbw", "0.4.2.0")]
    [InlineData("SoraKami.Widget", null)]
    [InlineData("SoraKami.Widget_x_x64__5e8ka2fnwchbw", null)]
    public void Its_version_is_in_its_name(string name, string? expected) => Assert.Equal(expected, GameBarWidget.In(name)?.ToString());

    [Fact]
    public void Nothing_of_the_path_is_an_order()
    {
        const string Path = @"C:\Users\O'Brien’; calc; $(calc) `\ñ\SoraKami.Widget.msix";
        var order = GameBarWidget.Order(Path, Hash);
        Assert.DoesNotContain("calc", order);
        Assert.DoesNotContain("\"", order);
        Assert.Equal(Path, Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Match(order, @"FromBase64String\('([A-Za-z0-9+/=]+)'\)").Groups[1].Value)));
        Assert.Throws<FormatException>(() => GameBarWidget.Order(Path, "' + (calc) + '"));
    }

    [Fact]
    public void Windows_says_which_ones_there_are()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Empty(GameBarWidget.Of("SoraKami.Nothing_5e8ka2fnwchbw"));
        Assert.NotEmpty(GameBarWidget.Of("Microsoft.Windows.ShellExperienceHost_cw5n1h2txyewy")); // the menu of Start needs it
    }

    /// <summary>All of the order but the last step, which here only writes down what would be installed.</summary>
    [Fact]
    public async Task What_is_not_the_one_that_was_downloaded_is_not_installed()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("sorakami-widget").FullName;
        try
        {
            string package = Path.Combine(root, "ñ's.msix"), safe = Directory.CreateDirectory(Path.Combine(root, "safe")).FullName, put = Path.Combine(root, "put");
            File.WriteAllText(package, "good");
            var order = GameBarWidget.Order(package, Convert.ToHexString(SHA256.HashData("good"u8)));
            var pretend = order.Replace(GameBarWidget.Safe, $"'{safe}'").Replace(GameBarWidget.Add, $"[IO.File]::Copy($mine, '{put}')");
            Assert.DoesNotContain("Add-AppxPackage", pretend);
            async Task<(int?, bool)> Try()
            {
                var done = await PowerShell.Code(pretend, asAdministrator: false);
                Assert.Empty(Directory.GetFiles(safe)); // nothing is left there
                return (done, File.Exists(put));
            }
            Assert.Equal((0, true), await Try());
            Assert.Equal("good", File.ReadAllText(put));
            File.Delete(put);
            order = order.Replace("[IO.File]::Delete($mine)", "throw 'busy'"); // an antivirus may be holding it
            Assert.Equal(0, await PowerShell.Code(order.Replace(GameBarWidget.Safe, $"'{root}'").Replace(GameBarWidget.Add, "$null = 1"), asAdministrator: false));

            File.WriteAllText(package, "evil");
            Assert.Equal((GameBarWidget.Changed, false), await Try());
            using (File.Open(package, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) Assert.Equal((GameBarWidget.Changed, false), await Try()); // nobody can look at it
            using (var part = File.Open(package, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                part.Lock(0, 1);
                await Fails();
            }
            File.Delete(package);
            await Fails();

            async Task Fails()
            {
                var (code, there) = await Try();
                Assert.False(there);
                Assert.True(code < 0, $"{code}"); // what Windows calls it, for the player to tell
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Only on the machines of GitHub, where the widget is built (widget.yml): it installs it, over the one that is open.</summary>
    [Fact]
    public async Task Installs_it()
    {
        if (Environment.GetEnvironmentVariable("SORAKAMI_WIDGET") is not { Length: > 0 } folder) return;
        var package = Directory.GetFiles(folder, "*.msix", SearchOption.AllDirectories).Single(f => !f.Contains("Dependencies"));
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(package)));
        await Assert.ThrowsAsync<PlayerException>(() => GameBarWidget.Install(package, Hash)); // it is not that one
        Assert.True(await GameBarWidget.Install(package, hash));
        Assert.NotNull(GameBarWidget.Installed());
    }

    /// <summary>There too. Windows lets nothing that comes in a package open what is outside, unless it has been given to it.</summary>
    [Fact]
    public async Task It_gets_the_panel_from_here()
    {
        if (Environment.GetEnvironmentVariable("SORAKAMI_WIDGET") is not { Length: > 0 }) return;
        var said = new System.Collections.Concurrent.ConcurrentQueue<PanelAct>();
        using var pipe = new PanelPipe();
        pipe.Said += said.Enqueue;
        pipe.Start();
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($@"shell:AppsFolder\{GameBarWidget.Family}!App") { UseShellExecute = true })?.Dispose(); // and it gets nothing of ours: it would hold the output after the test
        var size = await Until(PanelSays.Size);
        Assert.True(size is { A: > 100, B: > 100, C: >= 100 }, $"{size}");
        await Until(PanelSays.Shown);
        await pipe.Show(size.A, size.B, new byte[size.A * size.B * 4]);
        await Until(PanelSays.Got);

        async Task<PanelAct> Until(PanelSays what)
        {
            for (int i = 0; i < 600; i++, await Task.Delay(100)) if (said.LastOrDefault(a => a.What == what && (what != PanelSays.Size || a.A > 0)) is { What: not 0 } act) return act;
            throw new TimeoutException($"No {what}. It has said: {string.Join(", ", said)}. Open: {System.Diagnostics.Process.GetProcessesByName("SoraKami.Widget").Length}");
        }
    }
}
