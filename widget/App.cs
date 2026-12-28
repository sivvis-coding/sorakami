using Microsoft.Gaming.XboxGameBar;
using System.Diagnostics.CodeAnalysis;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using WinRT;

namespace SoraKami.Widget;

/// <summary>The buttons for Game Bar: one opens the panel, and the other Claude, which in Xbox mode has no other way in. Everything else is done by SoraKami itself.</summary>
internal sealed partial class App : Application
{
    private XboxGameBarWidget? _widget; // Game Bar lets go of the widget if nobody holds this

    private static void Main()
    {
        ComWrappersSupport.InitializeComWrappers();
        Start(_ => new App());
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args) => Show(new Frame(), "Ábreme con el botón Xbox: estoy en la lista de widgets.");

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
            Show(frame, "Abre SoraKami encima del juego.");
        }
        catch (Exception e) { Show(frame, $"Game Bar me ha abierto, pero no nos entendemos.\nDetalle técnico: {e.GetType().Name}: {e.Message}"); }
    }

    private const string NotThere = "No he podido abrirlo. Abre SoraKami en el escritorio, entra en «Ajustes» y pon «Abrirme desde Game Bar: sí».";
    private const string NoClaude = "No he podido abrir Claude. Instala su app para Windows, ábrela una vez en el escritorio y vuelve a pulsar.";

    private void Show(Frame frame, string text)
    {
        var told = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 18 };
        Button To(string name, string link, string notThere)
        {
            var button = new Button { Content = $"Abrir {name}", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = _widget is not null };
            button.Click += async (_, _) =>
            {
                string how;
                try { how = await _widget!.LaunchUriAsync(new Uri(link)) ? $"Abriendo {name}…" : notThere; }
                catch (Exception e) { how = $"{notThere}\nDetalle técnico: {e.GetType().Name}: {e.Message}"; }
                await told.Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () => told.Text = how);
            };
            return button;
        }
        frame.Content = new StackPanel { Padding = new Thickness(20), Spacing = 16, Children = { told, To("SoraKami", "sorakami:panel", NotThere), To("Claude", "claude:", NoClaude) } }; // nothing goes with that link
        Window.Current.Content = frame;
        Window.Current.Activate();
    }
}
