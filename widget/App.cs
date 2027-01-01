using Microsoft.Gaming.XboxGameBar;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using WinRT;

namespace SoraKami.Widget;

/// <summary>SoraKami inside Game Bar: its panel, which it paints itself, and a button for Claude, which in Xbox mode has no other way in.</summary>
internal sealed partial class App : Application
{
    private XboxGameBarWidget? _widget; // Game Bar lets go of the widget if nobody holds this

    private static void Main()
    {
        ComWrappersSupport.InitializeComWrappers();
        Start(_ => new App());
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args) => Show(new Frame());

    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(XboxGameBarWidgetActivatedEventArgs))]
    protected override void OnActivated(IActivatedEventArgs args)
    {
        if (args is not IProtocolActivatedEventArgs { Uri.Scheme: "ms-gamebarwidget" }) return;
        var frame = new Frame();
        try
        {
            var game = args as XboxGameBarWidgetActivatedEventArgs ?? XboxGameBarWidgetActivatedEventArgs.FromAbi(((IWinRTObject)args).NativeObject.ThisPtr);
            if (!game.IsLaunchActivation) return; // it is already there
            Window.Current.Content = frame;
            _widget = new XboxGameBarWidget(game, Window.Current.CoreWindow, frame);
            frame.RequestedTheme = _widget.RequestedTheme;
            Show(frame);
        }
        catch (Exception e)
        {
            frame.Content = new TextBlock { Text = $"Game Bar me ha abierto, pero no nos entendemos. Cierra el widget y vuelve a abrirlo.\nDetalle técnico: {e.GetType().Name}: {e.Message}", TextWrapping = TextWrapping.Wrap, FontSize = 18, Margin = new(20) };
            Window.Current.Content = frame;
            Window.Current.Activate();
        }
    }

    /// <summary>Game Bar takes the focus from what it has just brought, some 85 ms later, although the buttons still get here. That is not the player leaving.</summary>
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(1);
    private const string Lost = "Toca aquí para usar el mando.";
    private static readonly Size Fits = new(480, 400); // as in Package.appxmanifest
    private const string Off = "SoraKami no está encendido. Enciéndelo aquí, y el panel sale solo.";
    private const string NotThere = "No he podido encenderlo. Abre SoraKami en el escritorio, entra en «Ajustes» y pon «Abrirme desde Game Bar: sí».";
    private const string Old = "SoraKami no contesta. Si ya está abierto, actualízalo desde su biblioteca. Y en «Ajustes» tiene que poner «Abrirme desde Game Bar: sí».";
    private const string NoClaude = "No he podido abrir Claude. Instala su app para Windows, ábrela una vez en el escritorio y vuelve a pulsar.";

    private void Show(Frame frame)
    {
        // With it, what comes after waiting is on the thread of the screen too. Only the Main that is made by itself puts it.
        SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
        var panel = new Panel(() => _widget?.Visible ?? Window.Current.Visible);
        var told = new TextBlock { Text = "Buscando a SoraKami…", TextWrapping = TextWrapping.Wrap, FontSize = 18 };
        bool there = false, asked = false, active = true;
        long came = Stopwatch.GetTimestamp();
        var claude = new Button { Content = "Claude (botón Vista)", FontSize = 15, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(10, 0, 10, 8), IsTabStop = false };
        var turnOn = new Button { Content = "Encender SoraKami", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Stretch };
        var without = new StackPanel { Padding = new(20), Spacing = 16, Children = { told, turnOn } };
        // Over the panel, so that it does not move, and so that touching it presses nothing of what is under it.
        var note = new Border
        {
            Background = new SolidColorBrush(global::Windows.UI.Color.FromArgb(255, 27, 31, 36)), Padding = new(12), VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed,
            Child = new TextBlock { FontSize = 18, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = new SolidColorBrush(global::Windows.UI.Colors.White), Text = Lost },
        };
        var failed = new TextBlock { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(12, 6, 12, 0), Visibility = Visibility.Collapsed, Text = NoClaude };
        // There is one place to be: the panel, or the button that turns it on. Without the focus there no button gets to it, so whatever takes it, it comes back.
        void Hold() { Control on = there ? panel : turnOn; if (on.FocusState == FocusState.Unfocused) on.Focus(FocusState.Programmatic); }
        note.Tapped += (_, _) => { active = true; note.Visibility = Visibility.Collapsed; Hold(); };
        var mind = new DispatcherTimer { Interval = TimeSpan.FromSeconds(.5) };
        mind.Tick += (_, _) => { Hold(); note.Visibility = there && !active ? Visibility.Visible : Visibility.Collapsed; };

        async Task<bool> Open(string link)
        {
            var to = new Uri(link); // nothing goes with it
            try { return _widget is { } widget ? await widget.LaunchUriAsync(to) : await global::Windows.System.Launcher.LaunchUriAsync(to); }
            catch (Exception) { return false; } // whoever asked says what to do
        }
        async void OpenClaude()
        {
            failed.Visibility = await Open("claude:") ? Visibility.Collapsed : Visibility.Visible;
        }
        claude.Click += (_, _) => OpenClaude();
        turnOn.Click += async (_, _) =>
        {
            told.Text = "Encendiendo SoraKami…";
            bool opened = await Open("sorakami:bar");
            if (opened) await Task.Delay(15_000); // the first time it takes a while
            asked = true;
            if (!there) told.Text = opened ? Old : NotThere;
        };
        panel.Changed += (now, why) =>
        {
            bool before = there;
            there = now;
            panel.Opacity = now ? 1 : 0;
            without.Visibility = now ? Visibility.Collapsed : Visibility.Visible;
            Hold(); // what had it has just gone
            if (now) return;
            if (why.Length > 0) told.Text = why;
            else if (before || !asked && told.Text.StartsWith("Buscando")) told.Text = Off;
        };
        if (_widget is { } bar)
        {
            bar.VisibleChanged += async (_, _) => await panel.Dispatcher.RunAsync(global::Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (bar.Visible) (active, came) = (true, Stopwatch.GetTimestamp());
                panel.Beat();
            });
            bar.RequestedThemeChanged += async (_, _) => await panel.Dispatcher.RunAsync(global::Windows.UI.Core.CoreDispatcherPriority.Normal, () => frame.RequestedTheme = bar.RequestedTheme);
        }
        Window.Current.Closed += (_, _) => { mind.Stop(); panel.Close(); }; // there is room for one
        Window.Current.Activated += (_, e) =>
        {
            bool here = e.WindowActivationState != global::Windows.UI.Core.CoreWindowActivationState.Deactivated;
            if (!here && Stopwatch.GetElapsedTime(came) < Settling) return;
            active = here;
            if (active) Hold(); else panel.Left();
        };

        panel.Opacity = 0;
        var all = new Grid { RowDefinitions = { new() { Height = new(1, GridUnitType.Star) }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        Grid.SetRow(failed, 1);
        Grid.SetRow(claude, 2);
        foreach (var part in new UIElement[] { panel, note, without, failed, claude }) all.Children.Add(part);
        // Whatever has the focus, and also when there is no panel: in Xbox mode there is no other way to Claude.
        // Before anybody else, or Windows moves the focus with the directions.
        all.PreviewKeyDown += (_, e) =>
        {
            active = true; // whatever Windows has said
            if (e.OriginalKey != VirtualKey.GamepadView) { if (there) panel.Press(e); return; }
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) OpenClaude();
        };
        frame.Content = all;
        Window.Current.Content = frame;
        Window.Current.Activate();
        mind.Start();
        if (_widget is not { } sized) return;
        // Game Bar remembers the size of the version before. Only once: the player may want another.
        panel.Loaded += async (_, _) =>
        {
            try
            {
                var kept = global::Windows.Storage.ApplicationData.Current.LocalSettings.Values;
                string fits = $"{Fits.Width}x{Fits.Height}";
                if (kept["size"] as string != fits && await sized.TryResizeWindowAsync(Fits)) kept["size"] = fits;
            }
            catch (Exception) { } // then it is as big as it was
        };
    }
}
