using System.Runtime.InteropServices;

namespace SoraKami.Windows;

/// <summary>
/// Calls SoraKami from inside a game with the <see cref="Calls"/> of the player, or with <see cref="Call.Always"/>.
/// </summary>
/// <param name="with">Asked all the time: the player may change them.</param>
public sealed unsafe partial class Summon(Func<Calls> with) : IDisposable
{
    private const int HoldMs = 500, RetryMs = 5000;
    private const uint NoRepeat = 0x4000;
    private static readonly CallFor[] Both = [CallFor.Open, CallFor.Talk];
    private readonly CancellationTokenSource _stop = new();
    private Thread? _thread;
    private readonly long[] _since = new long[2];
    private long _sinceKept;
    private ushort _kept;
    private volatile Action<Call, Chosen>? _learn;
    private volatile int _overheard = -1;
    private long _asked;

    /// <summary>Raised from another thread.</summary>
    public event Action<CallFor>? Called;
    /// <summary>Some button has gone down, whichever it is and whoever is in front. From another thread too.</summary>
    public event Action? Heard;

    public void Start() => (_thread = new(Watch) { IsBackground = true, Name = "Summon", Priority = ThreadPriority.BelowNormal }).Start();

    /// <summary>What the player holds or presses next does not call: it is what they want to call with from now on.</summary>
    /// <param name="to">Told once, from another thread. Null to stop listening.</param>
    public void Learn(Action<Call, Chosen>? to) => _learn = to;

    /// <summary>What the gamepads have down, whoever is in front, or null if Windows does not tell. The left stick counts as directions.
    /// It comes from here because Windows only tells one window of each program.</summary>
    public ushort? Overheard { get { Volatile.Write(ref _asked, Environment.TickCount64); return _overheard is >= 0 and var held ? (ushort)held : null; } }

    private void Watch()
    {
        const int Always = 10, Trial = 11;
        const uint HotKeyMessage = 0x0312;
        // If another program has the keys already, the rest still works.
        bool keys = Register(Always, Call.Always);
        var pad = new Gamepad();
        using var raw = new RawPad();
        var on = new (Call? Call, bool Ours, long Tried)[Both.Length]; // whose key has been asked for
        bool learning = false, pressing = false;
        int? resting = null; // the key just chosen, or 0: nothing calls until it has been let go
        while (!_stop.IsCancellationRequested)
        {
            var (calls, held, now) = (with(), (ushort)(pad.Buttons() | raw.Held()), Environment.TickCount64);
            if (raw.Listens) _overheard = held | raw.Ways;
            if (held != 0 && !pressing) Heard?.Invoke();
            pressing = held != 0;
            foreach (var what in Both)
            {
                ref var mine = ref on[(int)what];
                var call = calls[what];
                bool retry = call is { Key: not 0 } && !mine.Ours && now - mine.Tried > RetryMs; // the other program may have ended
                if (call == mine.Call && !retry || IsDown(call?.Key ?? 0)) continue; // while it is down, choosing it would already call
                if (mine.Ours) UnregisterHotKey(0, (int)what);
                mine = (call, call is { Key: not 0 } && Register((int)what, call), now);
            }
            CallFor? pressed = null;
            while (PeekMessageW(out var m, 0, HotKeyMessage, HotKeyMessage, 1))
                if (m.Id == HotKeyMessage) pressed = (int)m.W == (int)CallFor.Talk ? CallFor.Talk : CallFor.Open;
            if (_learn is { } learn)
            {
                if (!learning) foreach (int key in Call.Keys) GetAsyncKeyState(key); // the ones pressed before are forgotten
                (learning, var chosen) = (true, learning ? KeyPressed() ?? Kept(held, now) : null);
                if (chosen is not null)
                {
                    (_learn, learning, resting) = (null, false, chosen.Key);
                    bool ours = chosen == Call.Always || on.Any(o => o.Ours && o.Call == chosen);
                    learn(chosen, !chosen.IsFine ? Chosen.OfTheGames : chosen.Key != 0 && !ours && !IsFree(chosen) ? Chosen.Taken : Chosen.Fine);
                }
            }
            else if (resting is { } key)
            {
                if (held == 0 && !IsDown(key)) resting = null;
            }
            else
            {
                if (learning) (learning, resting) = (false, 0); // they gave up, maybe with something still held
                else if ((Held(held, now) ?? pressed) is { } what) Called?.Invoke(what);
            }
            _stop.Token.WaitHandle.WaitOne(now - Volatile.Read(ref _asked) < 1000 ? 15 : 50); // a quick press must not fall in between
        }
        if (keys) UnregisterHotKey(0, Always);
        foreach (var what in Both) if (on[(int)what].Ours) UnregisterHotKey(0, (int)what);

        static bool Register(int id, Call call) => RegisterHotKey(0, id, NoRepeat | (uint)call.With, (uint)call.Key);
        static bool IsFree(Call call) => Register(Trial, call) && UnregisterHotKey(0, Trial);
        static bool IsDown(int key) => key != 0 && GetAsyncKeyState(key) < 0;
        static Call? KeyPressed()
        {
            // The last bit is for those that have come and gone since it was last asked.
            int key = Call.Keys.FirstOrDefault(k => (GetAsyncKeyState(k) & 0x8001) != 0);
            return key == 0 ? null : new(0, key, (IsDown(0x12) ? Call.Alt : 0) | (IsDown(0x11) ? Call.Ctrl : 0) | (IsDown(0x10) ? Call.Shift : 0));
        }
    }

    /// <summary>What has been called, once each time that all of its buttons have been held long enough.</summary>
    internal CallFor? Held(ushort buttons, long now)
    {
        CallFor? called = null;
        var calls = with();
        foreach (var what in Both)
        {
            ref long since = ref _since[(int)what];
            ushort all = calls[what]?.Buttons ?? 0;
            if (all == 0 || (buttons & all) != all) { since = 0; continue; }
            if (since == 0) since = now;
            if (since < 0 || now - since < HoldMs) continue;
            (since, called) = (-1, what);
        }
        return called;
    }

    /// <summary>The buttons that have been held long enough without changing, if there is more than one: they are never pressed all at the same time.</summary>
    internal Call? Kept(ushort buttons, long now)
    {
        if (buttons != _kept) (_kept, _sinceKept) = (buttons, now);
        return now - _sinceKept >= HoldMs && new Call(buttons) is { IsFine: true } call ? call : null;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(500);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; public uint Private; }
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnregisterHotKey(nint window, int id);
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool PeekMessageW(out Message m, nint window, uint from, uint to, uint remove);
}

/// <summary>Who has the keyboard and the gamepad: the game or the widget.</summary>
public static unsafe partial class FrontWindow
{
    public static nint Current() => GetForegroundWindow();
    public static (int X, int Y)? Middle(nint window) => window != 0 && GetWindowRect(window, out var r) ? ((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2) : null;

    /// <summary>
    /// Windows only lets a program come to the front if it received the last input. A mouse event that
    /// moves nothing counts as one.
    /// </summary>
    public static void Take(nint window)
    {
        var nothing = stackalloc byte[40]; // an INPUT structure of type mouse, all zeros
        new Span<byte>(nothing, 40).Clear();
        SendInput(1, nothing, 40);
        SetForegroundWindow(window);
    }

    /// <summary>The program that the player has just opened may come to the front; this lets another one do it instead.</summary>
    public static void LetOthers() { const uint Any = uint.MaxValue; AllowSetForegroundWindow(Any); }

    /// <summary>It is Game Bar, or a widget of those that are in it.</summary>
    public static bool IsGameBar(nint window)
    {
        if (window == 0) return false;
        GetWindowThreadProcessId(window, out uint process);
        return OfGameBar(GameWatcher.PathOf((int)process));
    }
    internal static bool OfGameBar(string? program) =>
        Path.GetFileNameWithoutExtension(program) is { } name && (name.Contains("GameBar", StringComparison.OrdinalIgnoreCase) || name.Equals("SoraKami.Widget", StringComparison.OrdinalIgnoreCase));

    /// <summary>With its key, as a widget has no way to ask for it. The same key opens it, so first be sure that it is there.</summary>
    public static void PutGameBarAway() { const ushort G = 0x47; PressWithWindows(G); }
    internal static void PressWithWindows(ushort key)
    {
        const ushort Windows = 0x5B;
        const uint Up = 2;
        var keys = stackalloc Key[] { new(Windows), new(key), new(key, Up), new(Windows, Up) };
        SendInput(4, keys, sizeof(Key));
    }
    /// <summary>An INPUT structure of type keyboard.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Key(ushort key, uint how = 0)
    {
        [FieldOffset(0)] public uint Type = 1;
        [FieldOffset(8)] public ushort Code = key;
        [FieldOffset(12)] public uint How = how;
    }

    /// <summary>It is of Windows itself, which in Xbox mode keeps the front when a panel comes.</summary>
    public static bool IsShell(nint window)
    {
        if (window == 0) return true; // nobody has it
        GetWindowThreadProcessId(window, out uint process);
        return Path.GetFileNameWithoutExtension(GameWatcher.PathOf((int)process))?.Equals("explorer", StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>Nobody sees it: it has been put away, or Windows does not show it, as in Xbox mode while something else is in front.</summary>
    public static bool IsHidden(nint window)
    {
        const uint Cloaked = 14;
        return IsPutAway(window) || window != 0 && DwmGetWindowAttribute(window, Cloaked, out uint why, 4) == 0 && why != 0;
    }

    /// <summary>In exclusive full screen, a game puts itself away as soon as something else comes to the front.</summary>
    public static bool IsPutAway(nint window) => window != 0 && IsIconic(window);

    /// <summary>Coming to the front does not bring back a window that has been put away. One that has not is left as it is.</summary>
    public static void GiveBack(nint window)
    {
        if (window == 0) return;
        Unfold(window);
        SetForegroundWindow(window);
    }

    /// <summary>Without waiting for it: a game that is busy would hold us too.</summary>
    internal static void Unfold(nint window) { const int Restore = 9; if (IsPutAway(window)) ShowWindowAsync(window, Restore); }

    /// <summary>What a window has to be so that nobody but the eyes finds it: what is clicked goes to the one under it, it never comes to the front and it is not in any list.</summary>
    public const uint OnlyToLookAt = 0x80000 /* layered */ | 0x20 /* transparent, but only to the mouse */ | 0x08000000 /* never active */ | 0x80 /* not listed */;
    /// <summary>One of those is not drawn until somebody says how much of it is seen: here, all.</summary>
    public static void Reveal(nint window) { const uint HowMuch = 2; SetLayeredWindowAttributes(window, 0, 255, HowMuch); }

    /// <summary>Where a window draws, without its frame, on the screen. Null if there is no such place.</summary>
    public static (int Left, int Top, int Right, int Bottom)? Inside(nint window)
    {
        if (window == 0 || !GetClientRect(window, out var r) || r.Right <= 0 || r.Bottom <= 0) return null;
        Point corner = default;
        return ClientToScreen(window, ref corner) ? (corner.X, corner.Y, corner.X + r.Right, corner.Y + r.Bottom) : null;
    }

    /// <summary>The window of a program, or 0.</summary>
    public static nint Of(int process)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById(process); return p.MainWindowHandle; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return 0; } // it has ended
    }

    /// <summary>Gives the title bar the colour of what is under it, and that of the text to its letters.</summary>
    /// <param name="ground">0xRRGGBB, as the other.</param>
    public static void PaintTitle(nint window, uint ground, uint letters)
    {
        const uint Border = 34, Caption = 35, Text = 36;
        uint back = Turned(ground);
        DwmSetWindowAttribute(window, Border, back, 4);
        DwmSetWindowAttribute(window, Caption, back, 4);
        DwmSetWindowAttribute(window, Text, Turned(letters), 4);
        static uint Turned(uint c) => (c & 0xFF) << 16 | c & 0xFF00 | c >> 16 & 0xFF; // Windows has the red at the other end
    }

    [LibraryImport("dwmapi.dll")] private static partial int DwmSetWindowAttribute(nint window, uint what, in uint value, uint size);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint window, uint what, out uint value, uint size);
    private struct Rect { public int Left, Top, Right, Bottom; }
    private struct Point { public int X, Y; }
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetLayeredWindowAttributes(nint window, uint colour, byte seen, uint what);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetClientRect(nint window, out Rect at);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool ClientToScreen(nint window, ref Point at);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetWindowRect(nint window, out Rect at);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool ShowWindowAsync(nint window, int how);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetForegroundWindow(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool AllowSetForegroundWindow(uint process);
    [LibraryImport("user32.dll")] private static partial uint SendInput(uint count, void* inputs, int size);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint window, out uint process);
}
