using Microsoft.Gaming.XboxGameBar;
using System.Diagnostics.CodeAnalysis;
using Windows.ApplicationModel.Activation;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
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

    private const string Help = "Gatillos: cambiar de pestaña. B: volver al juego.";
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
        bool there = false, asked = false;
        var claude = new Button { Content = "Abrir Claude (botón Vista)", FontSize = 16, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(12, 8, 12, 8), IsTabStop = false };
        var turnOn = new Button { Content = "Encender SoraKami", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Stretch };
        var without = new StackPanel { Padding = new(20), Spacing = 16, Children = { told, turnOn } };
        var note = new TextBlock { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(12, 6, 12, 0), Visibility = Visibility.Collapsed, Text = Help };
        var failed = new TextBlock { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new(12, 6, 12, 0), Visibility = Visibility.Collapsed, Text = NoClaude };
        // Until it has been tried on the handheld: what gets here, to know why something does not answer.
        var trial = new TextBlock { FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis, // always one line, or it would move the panel
            Margin = new(12, 2, 12, 0) };
        void Tell(string key) => trial.Text = $"Prueba: {key}, {frame.ActualWidth:0} × {frame.ActualHeight:0}, {(_widget is not { } w ? "sin Game Bar" : w.CompactModeEnabled ? "modo compacto" : "modo normal")}";
        frame.SizeChanged += (_, _) => Tell("sin pulsaciones");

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
            (panel.Opacity, note.Visibility) = (now ? 1 : 0, now ? Visibility.Visible : Visibility.Collapsed);
            without.Visibility = now ? Visibility.Collapsed : Visibility.Visible;
            if (now) return;
            if (why.Length > 0) told.Text = why;
            else if (before || !asked && told.Text.StartsWith("Buscando")) told.Text = Off;
            if (before) turnOn.Focus(FocusState.Programmatic);
        };
        if (_widget is { } bar)
        {
            bar.VisibleChanged += async (_, _) => await panel.Dispatcher.RunAsync(global::Windows.UI.Core.CoreDispatcherPriority.Normal, panel.Beat);
            bar.RequestedThemeChanged += async (_, _) => await panel.Dispatcher.RunAsync(global::Windows.UI.Core.CoreDispatcherPriority.Normal, () => frame.RequestedTheme = bar.RequestedTheme);
        }
        Window.Current.Closed += (_, _) => panel.Close(); // there is room for one
        Window.Current.Activated += (_, e) =>
        {
            if (e.WindowActivationState == global::Windows.UI.Core.CoreWindowActivationState.Deactivated) panel.Left();
            else if (there) panel.Focus(FocusState.Programmatic);
        };

        panel.Opacity = 0;
        var all = new Grid { RowDefinitions = { new() { Height = new(1, GridUnitType.Star) }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        Grid.SetRow(note, 1);
        Grid.SetRow(failed, 2);
        Grid.SetRow(trial, 3);
        Grid.SetRow(claude, 4);
        foreach (var part in new UIElement[] { panel, without, note, failed, trial, claude }) all.Children.Add(part);
        // Whatever has the focus, and also when there is no panel: in Xbox mode there is no other way to Claude.
        all.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            Tell($"{e.OriginalKey}");
            if (e.OriginalKey != VirtualKey.GamepadView) return;
            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown) OpenClaude();
        }), handledEventsToo: true);
        frame.Content = all;
        Window.Current.Content = frame;
        Window.Current.Activate();
        if (_widget is not null) turnOn.Loaded += (_, _) => turnOn.Focus(FocusState.Programmatic);
    }
}
