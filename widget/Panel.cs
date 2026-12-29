using System.IO.Compression;
using System.IO.Pipes;
using System.Runtime.InteropServices.WindowsRuntime;
using SoraKami.Windows;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace SoraKami.Widget;

/// <summary>
/// The panel of SoraKami, which paints it: here it is only shown, and what the player presses is said back. See PanelWire.cs. What comes
/// from the pipe is not trusted either: it can be nothing but a picture.
/// </summary>
internal sealed partial class Panel : UserControl
{
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Grid _place = new() { Background = new SolidColorBrush(global::Windows.UI.Colors.Transparent), ManipulationMode = ManipulationModes.TranslateY | ManipulationModes.TranslateInertia };
    private readonly DispatcherTimer _beat = new() { Interval = PanelAct.Each };
    private readonly SemaphoreSlim _writing = new(1);
    private readonly Func<bool> _seen;
    private NamedPipeClientStream? _pipe;
    private WriteableBitmap? _picture;
    private double _drag;
    private bool _closed;

    /// <summary>Whether there is a panel to show, and if not, what is known of it. On the thread of the screen.</summary>
    public event Action<bool, string>? Changed;

    /// <param name="seen">Whether Game Bar shows it.</param>
    public Panel(Func<bool> seen)
    {
        _seen = seen;
        IsTabStop = true;
        UseSystemFocusVisuals = false; // the panel has its own
        _place.Children.Add(_image);
        Content = _place;
        _place.SizeChanged += (_, _) => SaySize();
        _place.Tapped += (_, e) => { Focus(FocusState.Programmatic); var at = e.GetPosition(_place); Say(PanelSays.Tap, at.X * Scale_, at.Y * Scale_); };
        _place.ManipulationDelta += (_, e) => Drag(-e.Delta.Translation.Y);
        _place.PointerWheelChanged += (_, e) => Say(PanelSays.Scroll, -e.GetCurrentPoint(_place).Properties.MouseWheelDelta / 2.0);
        AddHandler(KeyDownEvent, new KeyEventHandler(Pressed), handledEventsToo: true);
        _beat.Tick += (_, _) => Beat();
        Loaded += (_, _) => { Focus(FocusState.Programmatic); _beat.Start(); };
        _ = Connect();
    }

    /// <summary>The widget goes, and leaves the place for the next one.</summary>
    public void Close()
    {
        _closed = true;
        _beat.Stop();
        _pipe?.Dispose();
    }

    private double Scale_ => XamlRoot?.RasterizationScale ?? 1;

    /// <summary>Whether the player sees it. Said again and again while they do.</summary>
    public void Beat() => Say(_seen() ? PanelSays.Shown : PanelSays.Hidden);
    /// <summary>The player has gone to another widget.</summary>
    public void Left() => Say(PanelSays.Away);
    private void SaySize() => Say(PanelSays.Size, _place.ActualWidth * Scale_, _place.ActualHeight * Scale_, Scale_ * 100);

    private void Drag(double by)
    {
        _drag += by;
        if (Math.Abs(_drag) < 1) return;
        Say(PanelSays.Scroll, Math.Truncate(_drag));
        _drag -= Math.Truncate(_drag);
    }

    private void Pressed(object sender, KeyRoutedEventArgs e)
    {
        // The bumpers are for going from one widget to another, so the triggers change the tab. In the order of Pad.
        int? pad = e.OriginalKey switch
        {
            VirtualKey.GamepadDPadUp or VirtualKey.GamepadLeftThumbstickUp or VirtualKey.NavigationUp or VirtualKey.Up => 0,
            VirtualKey.GamepadDPadDown or VirtualKey.GamepadLeftThumbstickDown or VirtualKey.NavigationDown or VirtualKey.Down => 1,
            VirtualKey.GamepadDPadLeft or VirtualKey.GamepadLeftThumbstickLeft or VirtualKey.NavigationLeft or VirtualKey.Left => 2,
            VirtualKey.GamepadDPadRight or VirtualKey.GamepadLeftThumbstickRight or VirtualKey.NavigationRight or VirtualKey.Right => 3,
            VirtualKey.GamepadA or VirtualKey.NavigationAccept or VirtualKey.Enter or VirtualKey.Space => 4,
            VirtualKey.GamepadB or VirtualKey.NavigationCancel or VirtualKey.Escape => 5,
            VirtualKey.GamepadX => 6,
            VirtualKey.GamepadY => 7,
            VirtualKey.GamepadLeftTrigger or VirtualKey.GamepadLeftShoulder or VirtualKey.PageUp => 8,
            VirtualKey.GamepadRightTrigger or VirtualKey.GamepadRightShoulder or VirtualKey.PageDown => 9,
            _ => null,
        };
        bool again = e.KeyStatus.WasKeyDown;
        if (e.OriginalKey is VirtualKey.GamepadRightThumbstickUp) Say(PanelSays.Scroll, -60);
        else if (e.OriginalKey is VirtualKey.GamepadRightThumbstickDown) Say(PanelSays.Scroll, 60);
        else if (pad is not { } which || _pipe is null) return;
        else if (!again || which < 4) Say(PanelSays.Press, which); // only the directions repeat
        e.Handled = true;
    }

    private void Say(PanelSays what, double a = 0, double b = 0, double c = 0)
    {
        if (_pipe is { } pipe) _ = Write(pipe, new(what, To(a), To(b), To(c)));
        static short To(double value) => (short)Math.Clamp(Math.Round(value), short.MinValue, short.MaxValue);
    }

    private async Task Write(NamedPipeClientStream pipe, PanelAct act)
    {
        await _writing.WaitAsync();
        try { await pipe.WriteAsync(act.ToBytes()); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { } // whoever reads says so
        finally { _writing.Release(); }
    }

    /// <summary>For as long as the widget is there: SoraKami may be opened, closed or updated meanwhile.</summary>
    private async Task Connect()
    {
        while (!_closed)
        {
            string why = "";
            try
            {
                using var pipe = new NamedPipeClientStream(".", PanelAct.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await Task.Run(() => pipe.ConnectAsync(500));
                await Write(pipe, new(PanelSays.Hello, PanelAct.Version));
                _pipe = pipe;
                SaySize();
                Beat();
                why = await Pictures(pipe);
            }
            catch (TimeoutException) { }
            catch (Exception e) { why = $"No me entiendo con SoraKami. Ciérralo, vuelve a abrirlo y espera un momento aquí.\nDetalle técnico: {e.GetType().Name}: {e.Message}"; }
            _pipe = null;
            if (_closed) return;
            Changed?.Invoke(false, why);
            Log(why);
            await Task.Delay(1000);
        }
    }

    private static void Log(string why) { try { File.WriteAllText(Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "panel.txt"), why); } catch (Exception) { } }

    /// <returns>What there is to tell when there are no more.</returns>
    private async Task<string> Pictures(NamedPipeClientStream pipe)
    {
        var head = new byte[PanelPicture.Length];
        byte[] packed = [], picture = [];
        for (bool first = true; ; first = false)
        {
            if (await pipe.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false) < head.Length) return "";
            if (PanelPicture.Read(head) is not { } it) throw new InvalidDataException("?");
            if (it == PanelPicture.Strangers) return "SoraKami y este widget son de versiones distintas. Actualiza los dos: SoraKami desde su biblioteca, y el widget en «Ajustes».";
            if (packed.Length < it.Packed) packed = new byte[it.Packed];
            if (picture.Length != it.Bytes) picture = new byte[it.Bytes];
            await pipe.ReadExactlyAsync(packed.AsMemory(0, it.Packed));
            await Task.Run(() =>
            {
                using var inflate = new DeflateStream(new MemoryStream(packed, 0, it.Packed), CompressionMode.Decompress);
                inflate.ReadExactly(picture);
            });
            if (_picture is null || _picture.PixelWidth != it.Width || _picture.PixelHeight != it.Height) _image.Source = _picture = new(it.Width, it.Height);
            using (var to = _picture.PixelBuffer.AsStream()) to.Write(picture);
            _picture.Invalidate();
            if (first) { Changed?.Invoke(true, ""); Focus(FocusState.Programmatic); }
            Say(PanelSays.Got);
        }
    }
}
