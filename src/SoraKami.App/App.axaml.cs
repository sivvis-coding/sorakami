using System.Globalization;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using SoraKami.App.Models;
using SoraKami.App.Views;
using SoraKami.Windows;

namespace SoraKami.App;

public sealed class App : Application
{
    internal static bool Demo { get; set; }
    /// <summary>Started by Windows: stay by the clock.</summary>
    internal static bool Background { get; set; }
    /// <summary>Shows the widget after a while, to look at it without a gamepad.</summary>
    internal static bool ShowWidget { get; set; }
    /// <summary>A new version could not take the place of this one.</summary>
    internal static bool NotReplaced { get; set; }

    /// <summary>Signalled by a second copy of the program before it leaves.</summary>
    internal static WaitHandle? Again { get; set; }

    /// <summary>There are a real gamepad and real windows to talk to.</summary>
    [SupportedOSPlatformGuard("windows")] internal static bool OnWindows => !Pretends && OperatingSystem.IsWindows();
    /// <summary>For the tests: whoever runs them may be holding the gamepad, or have Game Bar open.</summary>
    internal static bool Pretends { get; set; }

    /// <summary>Opened by the link of Game Bar: out of sight, but for the panel.</summary>
    internal static bool FromLink { get; set; }
    /// <summary>Opened by Game Bar to have the panel inside: there is nothing to show here.</summary>
    internal static bool ForGameBar { get; set; }
    /// <summary>Signalled by a second copy that was opened by that link.</summary>
    internal static WaitHandle? AskedForPanel { get; set; }

    public override void Initialize()
    {
        // The words are in Spanish, so the numbers are too, whatever the language of Windows.
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("es-ES");
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var hub = new GameHub(Demo ? DemoHandheld.Sample() : new WindowsHandheld());
            hub.Tidy();
            Action<Action> onScreen = a => Dispatcher.UIThread.Post(a);
            var voice = new ListenModel(hub, onScreen);
            var model = new MainModel(hub, voice, onScreen) { Shown = !Background };
            var window = new MainWindow { DataContext = model };
            var widget = new WidgetWindow();
            var sizes = new Sizes(hub, widget, window);
            PanelPipe? pipe = null;
            GameBarPanel? bar = null;
            var beside = new WidgetModel(hub, voice, onScreen, () => { if (bar?.IsShown == true) bar.GoAway(); else widget.Leave(); }, sizes.Grow);
            widget.DataContext = beside;
            bar = new((w, h, picture) => Task.Run(() => pipe?.Show(w, h, picture) ?? Task.CompletedTask)) { Model = beside, Coming = sizes.GiveWay, Leave = sizes.PutGameBarAway };
            sizes.Bar = bar;
            if (OnWindows)
            {
                pipe = new() { Wanted = PanelLink.Get };
                pipe.Said += act => onScreen(() => bar.Say(act));
                pipe.Start();
            }
            var counter = new CounterWindow { DataContext = new CounterModel(hub, onScreen, () => widget.IsVisible || window.IsActive) };
            model.GameAsked += sizes.ToGame;
            model.SmallAsked += sizes.Shrink;
            sizes.CameInBar += () => model.Settings.Came(DateTime.Now, front: true);
            sizes.CameInstead += Came;
            var stop = new CancellationTokenSource();
            var summon = new Summon(() => hub.Calls);
            summon.Called += what => onScreen(() =>
            {
                if (sizes.Call(what) is { } brought) Came(brought); // if not, it was to put it away, or Game Bar brings it
            });
            void Came(Window brought)
            {
                var when = DateTime.Now;
                DispatcherTimer.RunOnce(() => // Windows takes a moment
                {
                    if (brought.IsVisible) model.Settings.Came(when, widget.IsActive || window.IsActive); // if not, the player has been quick to go back
                }, TimeSpan.FromSeconds(1));
            }
            // With SoraKami in front they always arrive, so those do not tell anything.
            summon.Heard += () => { if (!model.Settings.HearsOutside) onScreen(() => { if (!widget.IsActive && !window.IsActive) model.Settings.HearsOutside = true; }); };
            _ = Task.Run(() => hub.Watch(stop.Token));
            model.Settings.Learn = summon.Learn;
            widget.Raw = () => summon.Overheard;
            if (OperatingSystem.IsWindows()) summon.Start();

            // Closing the window leaves SoraKami by the clock, or there would be nobody to call from a game.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.Closing += (_, e) =>
            {
                if (e.CloseReason != WindowCloseReason.WindowClosing) return; // the app is ending, and closes it itself
                e.Cancel = true;
                if (Demo) onScreen(() => desktop.Shutdown());
                else sizes.ToGame();
            };
            model.Settings.QuitAsked += () => desktop.Shutdown();
            model.Wanted += sizes.OpenLater;
            var icon = new TrayIcon { ToolTipText = "SoraKami", Menu = [Item("Abrir", sizes.Open), Item("Widget", sizes.Toggle), Item("Salir", () => desktop.Shutdown())] };
            icon.Clicked += (_, _) => sizes.Open();
            bool? light = null;
            Paint();
            // Nobody says when only the taskbar changes.
            var paint = DispatcherTimer.Run(() => { Paint(); return true; }, TimeSpan.FromSeconds(15));
            TrayIcon.SetIcons(this, [icon]);
            if (!Background) window.Show();
            else if (ForGameBar) { } // it asks for what it wants
            else if (FromLink) onScreen(sizes.Bring);
            else if (model.Settings.OpenedAlone(DateTime.Now) is { } ready) new NoticeWindow(ready).Show();
            if (NotReplaced) model.Library.Update.Failed();
            // By then this version works, and the one before is not needed.
            DispatcherTimer.RunOnce(() => Task.Run(hub.Handheld.Updates.Tidy), TimeSpan.FromMinutes(1));
            if (ShowWidget) DispatcherTimer.RunOnce(sizes.Toggle, TimeSpan.FromSeconds(12));
            // Opening the program again brings back the one that is by the clock.
            var again = Again is { } a ? ThreadPool.RegisterWaitForSingleObject(a, (_, _) => onScreen(sizes.Open), null, Timeout.Infinite, executeOnlyOnce: false) : null;
            var asked = AskedForPanel is { } p ? ThreadPool.RegisterWaitForSingleObject(p, (_, _) => onScreen(sizes.Bring), null, Timeout.Infinite, executeOnlyOnce: false) : null;
            desktop.Exit += (_, _) => { again?.Unregister(null); asked?.Unregister(null); paint.Dispose(); icon.Dispose(); counter.Close(); stop.Cancel(); summon.Dispose(); pipe?.Dispose(); };

            // On a dark taskbar the dark one would not be seen.
            void Paint()
            {
                bool now = OperatingSystem.IsWindows() && Taskbar.IsLight();
                if (now == light) return;
                light = now;
                using var file = AssetLoader.Open(new($"avares://SoraKami/Assets/{(now ? "black" : "white")}.ico"));
                window.Icon = icon.Icon = new(file);
            }

            // Whatever ends the app, the driver goes back to how it was.
            desktop.Exit += (_, _) => hub.Dispose();
            AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log(hub.Handheld.DataFolder, e.ExceptionObject); hub.Dispose(); };
        }
        base.OnFrameworkInitializationCompleted();

        static NativeMenuItem Item(string text, Action run)
        {
            var item = new NativeMenuItem(text);
            item.Click += (_, _) => run();
            return item;
        }

        static void Log(string folder, object error)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Facts.CrashPath(folder), $"{DateTime.Now:u}\n{error}");
            }
            catch (Exception e) when (Trouble.Expected(e)) { }
        }
    }
}
