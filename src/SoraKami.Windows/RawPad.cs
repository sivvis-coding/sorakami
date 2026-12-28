using System.Runtime.InteropServices;

namespace SoraKami.Windows;

/// <summary>
/// The buttons of the gamepads that work with XInput, whoever is in front. In Xbox mode XInput says that nothing is pressed to a program
/// that is not in front, and Raw Input still tells it (seen on the ROG Xbox Ally X with its own controls). Of one thread only: the window
/// that Windows asks for belongs to whoever makes it.
/// </summary>
internal sealed unsafe partial class RawPad : IDisposable
{
    private const uint Input = 0x00FF, Changed = 0x00FE, Name = 0x20000007;
    private const ushort Desktop = 1, GamepadUsage = 5, Buttons = 9;
    private readonly nint _window;
    // What each one needs to be understood, or null if it is not one of those, and what it had down the last time.
    private readonly Dictionary<nint, (byte[]? How, ushort Held, ushort Ways)> _pads = [];
    private readonly Dictionary<nint, byte[]> _last = [];

    public RawPad()
    {
        const nint OnlyForMessages = -3;
        const uint EvenIfNotInFront = 0x0100, TellChanges = 0x2000;
        _window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, OnlyForMessages, 0, 0, 0);
        if (_window == 0) return; // without it there is still XInput
        var pads = new Kind { Page = Desktop, Usage = GamepadUsage, Flags = EvenIfNotInFront | TellChanges, Window = _window };
        Listens = RegisterRawInputDevices(&pads, 1, (uint)sizeof(Kind));
    }

    internal bool Listens { get; }

    /// <summary>Where the left stick was pushed when it was last asked, as if it were the pad.</summary>
    public ushort Ways { get; private set; }

    /// <summary>What is down now, as XInput would say it.</summary>
    public ushort Held()
    {
        if (_window == 0) return 0;
        // A stick that moves sends hundreds in a second, and only the last one of each gamepad counts.
        while (PeekMessageW(out var m, _window, Changed, Input, 1))
        {
            if (m.Id == Input) Keep(m.L);
            else { _pads.Remove(m.L); _last.Remove(m.L); } // it has come or gone, and what it had down with it
            DispatchMessageW(m); // Windows tidies up there
        }
        foreach (var (pad, report) in _last)
        {
            if (!_pads.TryGetValue(pad, out var it)) it = (Describe(pad), 0, 0);
            var (down, ways) = it.How is { } how ? Read(how, report) : default;
            _pads[pad] = (it.How, down, ways);
        }
        _last.Clear();
        ushort held = Ways = 0;
        foreach (var (pad, it) in _pads)
        {
            if ((it.Held | it.Ways) == 0) continue;
            uint size = 0; // unplugged with something down, nobody else may say that it has gone
            if (GetRawInputDeviceInfoW(pad, Name, null, ref size) == 0) { held |= it.Held; Ways |= it.Ways; } else _pads.Remove(pad);
        }
        return held;
    }

    private readonly byte[] _data = new byte[4096]; // the same for all of them

    private void Keep(nint input)
    {
        const uint All = 0x10000003, OfAnother = 2;
        uint head = (uint)sizeof(Header), size = (uint)_data.Length;
        fixed (byte* p = _data)
        {
            uint got = GetRawInputData(input, All, p, ref size, head);
            if (got == uint.MaxValue || got < head + 8) return; // it does not fit, or says nothing
            var from = (Header*)p;
            if (_pads.TryGetValue(from->Device, out var pad) && pad.How is null) return; // not one of those
            uint each = *(uint*)(p + head), count = *(uint*)(p + head + 4);
            if (from->Type != OfAnother || each == 0 || count == 0 || head + 8 + (ulong)each * count > got) return;
            _last[from->Device] = _data[(int)(head + 8 + each * (count - 1))..(int)(head + 8 + each * count)];
        }
    }

    /// <returns>Null if it does not work with XInput: its buttons could be in any order.</returns>
    private static byte[]? Describe(nint pad)
    {
        const uint How = 0x20000005;
        uint letters = 0, size = 0;
        if (GetRawInputDeviceInfoW(pad, Name, null, ref letters) != 0 || letters is 0 or > 1024) return null;
        var name = new char[letters];
        fixed (char* n = name) if (GetRawInputDeviceInfoW(pad, Name, n, ref letters) is 0 or uint.MaxValue) return null;
        if (!new string(name).Contains("IG_", StringComparison.OrdinalIgnoreCase)) return null;
        if (GetRawInputDeviceInfoW(pad, How, null, ref size) != 0 || size is 0 or > 65536) return null;
        var how = new byte[size];
        fixed (byte* h = how) return GetRawInputDeviceInfoW(pad, How, h, ref size) == how.Length ? how : null;
    }

    private static (ushort Held, ushort Ways) Read(byte[] how, byte[] report)
    {
        const int Done = 0x00110000;
        const ushort X = 0x30, Y = 0x31, Z = 0x32, Hat = 0x39;
        var down = stackalloc ushort[32];
        uint count = 32;
        fixed (byte* h = how, r = report)
        {
            uint length = (uint)report.Length;
            if (HidP_GetUsages(0, Buttons, 0, down, ref count, h, r, length) != Done) count = 0;
            int hat = HidP_GetUsageValue(0, Desktop, 0, Hat, out uint way, h, r, length) == Done ? (int)way : 0;
            return (As(new(down, (int)count), hat, Axis(Z, h, r, length)), Way(Axis(X, h, r, length), Axis(Y, h, r, length)));

            static int Axis(ushort which, byte* h, byte* r, uint length) => HidP_GetUsageValue(0, Desktop, 0, which, out uint at, h, r, length) == Done ? (int)Math.Min(at, 0xFFFF) : Middle;
        }
    }

    private const int Middle = 0x8000;
    private static ReadOnlySpan<ushort> InOrder => [0x1000, 0x2000, 0x4000, 0x8000, Call.LB, 0x0200, Call.View, Call.Menu, 0x0040, 0x0080];
    private static ReadOnlySpan<ushort> Around => [0x0001, 0x0009, 0x0008, 0x000A, 0x0002, 0x0006, 0x0004, 0x0005];

    /// <summary>From the order in which <see href="https://learn.microsoft.com/windows/win32/xinput/directinput-and-xusb-devices">Windows
    /// gives them</see> to that of XInput.</summary>
    /// <param name="hat">From 1, up, and round to 8. Any other is none.</param>
    /// <param name="z">Both triggers in one: the left one pushes it up and the right one down, so with both it looks as if there were none.</param>
    internal static ushort As(ReadOnlySpan<ushort> buttons, int hat, int z)
    {
        const int Down = 0x4000; // as far as Gamepad wants them with XInput
        int held = z - Middle > Down ? Call.LT : Middle - z > Down ? Call.RT : 0;
        foreach (var b in buttons) if (b >= 1 && b <= InOrder.Length) held |= InOrder[b - 1];
        if (hat is >= 1 and <= 8) held |= Around[hat - 1];
        return (ushort)held;
    }

    /// <summary>Both grow to the right and down.</summary>
    internal static ushort Way(int x, int y)
    {
        int ways = y < Middle - Gamepad.StickThreshold ? 0x0001 : y > Middle + Gamepad.StickThreshold ? 0x0002 : 0;
        return (ushort)(ways | (x < Middle - Gamepad.StickThreshold ? 0x0004 : x > Middle + Gamepad.StickThreshold ? 0x0008 : 0));
    }

    public void Dispose() { if (_window != 0) DestroyWindow(_window); }

    [StructLayout(LayoutKind.Sequential)] private struct Kind { public ushort Page, Usage; public uint Flags; public nint Window; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public uint Type, Size; public nint Device, W; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; public uint Private; }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint extra, string kind, string? name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint with);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyWindow(nint window);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool RegisterRawInputDevices(Kind* kinds, uint count, uint size);
    [LibraryImport("user32.dll")] private static partial uint GetRawInputData(nint input, uint what, void* data, ref uint size, uint head);
    [LibraryImport("user32.dll")] private static partial uint GetRawInputDeviceInfoW(nint device, uint what, void* data, ref uint size);
    [LibraryImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool PeekMessageW(out Message m, nint window, uint from, uint to, uint remove);
    [LibraryImport("user32.dll")] private static partial nint DispatchMessageW(in Message m);
    [LibraryImport("hid.dll")] private static partial int HidP_GetUsages(int kind, ushort page, ushort link, ushort* list, ref uint count, byte* how, byte* report, uint length);
    [LibraryImport("hid.dll")] private static partial int HidP_GetUsageValue(int kind, ushort page, ushort link, ushort usage, out uint value, byte* how, byte* report, uint length);
}
