using System.IO.Compression;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SoraKami.Windows;

/// <summary>
/// Where the widget of Game Bar gets the panel from. It draws nothing of its own: it shows the pictures that go out here and says what the
/// player presses. Only this player and that widget can open it, but the widget carries no signature, so who is there proves nothing: all
/// that can be said is what is in <see cref="PanelSays"/>, which is no more than what a finger could do on the panel.
/// </summary>
public sealed partial class PanelPipe : IDisposable
{
    private readonly Func<NamedPipeServerStream> _open;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _writing = new(1);
    private volatile Stream? _to;

    /// <summary>What the widget says, except the greeting. If it goes, or says nothing for a while, it is as if it had said <see cref="PanelSays.Hidden"/>. From any thread.</summary>
    public event Action<PanelAct>? Said;

    /// <summary>How long without a word while it is seen.</summary>
    internal TimeSpan Silence { get; init; } = PanelAct.Each * 3;
    /// <summary>Before trying again, when it could not even be opened.</summary>
    internal TimeSpan Rest { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>Whether the player wants Game Bar to bring it.</summary>
    public Func<bool> Wanted { get; init; } = () => true;

    public PanelPipe() : this(ForWidget) { }
    internal PanelPipe(Func<NamedPipeServerStream> open) => _open = open;

    public void Start() => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = _open();
                await pipe.WaitForConnectionAsync(_stop.Token);
                await Attend(pipe);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) // another copy has it, or the widget went as it was coming
            {
                try { await Task.Delay(Rest, _stop.Token); } catch (OperationCanceledException) { }
            }
        }
    });

    private async Task Attend(Stream pipe)
    {
        bool shown = false;
        try
        {
            var hello = Next(pipe);
            if (await Task.WhenAny(hello, Task.Delay(Silence, _stop.Token)) != hello) return;
            if (await hello is not { What: PanelSays.Hello } first || !Wanted()) return;
            if (first.A != PanelAct.Version)
            {
                await pipe.WriteAsync(PanelPicture.Strangers.ToBytes(), _stop.Token);
                await Task.WhenAny(Next(pipe), Task.Delay(Silence, _stop.Token)); // closing it at once would take it back
                return;
            }
            _to = pipe;
            while (true)
            {
                var next = Next(pipe);
                if (shown && await Task.WhenAny(next, Task.Delay(Silence, _stop.Token)) != next) { shown = false; Said?.Invoke(new(PanelSays.Hidden)); }
                if (await next is not { } act) return;
                if (act.What == PanelSays.Hello) return; // that is only said once
                if (act.What is PanelSays.Shown or PanelSays.Hidden) shown = act.What == PanelSays.Shown;
                Said?.Invoke(act);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { } // it has gone
        finally
        {
            _to = null;
            if (shown) Said?.Invoke(new(PanelSays.Hidden));
        }
    }

    /// <returns>Null if it has gone, or says what nobody can say.</returns>
    private async Task<PanelAct?> Next(Stream pipe)
    {
        var bytes = new byte[PanelAct.Length];
        return await pipe.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, _stop.Token) == bytes.Length ? PanelAct.Read(bytes) : null;
    }

    /// <summary>Sends a picture of the panel. One at a time: the next, once it has said <see cref="PanelSays.Got"/>.</summary>
    /// <param name="picture">BGRA, one row after another.</param>
    public async Task Show(int width, int height, ReadOnlyMemory<byte> picture)
    {
        if (_to is not { } pipe) return;
        using var packed = new MemoryStream();
        packed.Write(new byte[PanelPicture.Length]);
        using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true)) deflate.Write(picture.Span);
        new PanelPicture(width, height, (int)packed.Length - PanelPicture.Length).ToBytes().CopyTo(packed.GetBuffer(), 0);
        try
        {
            await _writing.WaitAsync(_stop.Token);
            try { await pipe.WriteAsync(packed.GetBuffer().AsMemory(0, (int)packed.Length), _stop.Token); }
            finally { _writing.Release(); }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { } // whoever reads says that it has gone
    }

    public void Dispose() => _stop.Cancel();

    /// <summary>For this player and the widget. A program inside a package needs both: what the player can open, and what has been given to it.</summary>
    private static NamedPipeServerStream ForWidget()
    {
        var who = new PipeSecurity();
        using var me = WindowsIdentity.GetCurrent();
        who.AddAccessRule(new(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        who.AddAccessRule(new(Sid(GameBarWidget.Family), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PanelAct.Pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, who);
    }

    /// <summary>What Windows calls whoever runs inside that package. It comes from its name, so it need not be installed.</summary>
    internal static SecurityIdentifier Sid(string family)
    {
        Marshal.ThrowExceptionForHR(DeriveAppContainerSidFromAppContainerName(family, out nint sid));
        try { return new(sid); }
        finally { FreeSid(sid); }
    }

    [LibraryImport("userenv.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DeriveAppContainerSidFromAppContainerName(string name, out nint sid);
    [LibraryImport("advapi32.dll")]
    private static partial nint FreeSid(nint sid);
}
