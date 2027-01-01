using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using SoraKami.Performance;

namespace SoraKami.Windows;

/// <summary>
/// The watts of the ROG Xbox Ally X, through the driver of ASUS. Its maker does not say how to talk to it. How to do it on Windows, with the
/// shape of what is asked and the number of each mode, is known thanks to G-Helper (github.com/seerge/g-helper). The numbers of the methods
/// and of the devices are also in the Linux kernel (asus-wmi.h), and the fewest watts of each kind for this model are the ones listed there
/// (asus-armoury.h). Both are GPL: only those facts come from them, and none of their code is here.
/// Any other model is left alone: nobody has tried it there.
/// </summary>
public sealed unsafe partial class AsusPower : IPower, IDisposable
{
    private const uint Call = 0x0022240C, Set = 0x53564544, Get = 0x53545344; // DEVS and DSTS
    private const uint ModeDevice = 0x00120075, Sustained = 0x001200A3, Slow = 0x001200A0, Fast = 0x001200C1, VideoDevice = 0x000600C4;
    private const int LeastSlow = 14, LeastFast = 19;

    private readonly SafeFileHandle _driver;
    private AsusPower(SafeFileHandle driver) => _driver = driver;

    /// <returns>Null when this is another machine, or the driver does not answer.</returns>
    public static AsusPower? TryOpen()
    {
        try
        {
            using var board = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (board?.GetValue("BaseBoardProduct") is not string name || !name.StartsWith("RC73XA", StringComparison.OrdinalIgnoreCase)) return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
        const uint ReadWrite = 0xC0000000, Shared = 3, Existing = 3;
        var driver = CreateFileW(@"\\.\ATKACPI", ReadWrite, Shared, 0, Existing, 0, 0);
        if (!driver.IsInvalid) return new(driver);
        driver.Dispose();
        return null;
    }

    public int Least => 7;

    // Those of Armoury Crate without the charger. With it Turbo gives more, but here they are only ever taken away.
    public int? WattsOf(int mode) => mode switch { 0 => 17, 1 => 25, 2 => 13, _ => null };

    /// <summary>
    /// The console itself always answers 7 (seen on the ROG Xbox Ally X), which is none of them. Armoury Crate writes down the one that is on,
    /// where nobody has promised that it will stay, and each one brings its power plan. Only when both say the same is one of the three known.
    /// </summary>
    public int? Mode()
    {
        try
        {
            using var kept = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ASUS\ARMOURY CRATE Service\ThrottlePlugin\ROG ATKStatus");
            return kept?.GetValue("ThermalPolicyIndex") is int index ? Which(index, PowerPlan()) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    /// <returns>Null while both do not say the same. Of a mode that is none of the three, as the one by hand, it is enough to know that it is another.</returns>
    internal static int? Which(int index, string? plan) => index is < 0 or > 2 || (index, plan?.Trim().ToLowerInvariant()) is (0, "performance") or (1, "turbo" or "pd turbo") or (2, "silent") ? index : null;

    /// <summary>The name of the power plan that is on, or null.</summary>
    internal static string? PowerPlan()
    {
        if (PowerGetActiveScheme(0, out var scheme) != 0) return null;
        try
        {
            var name = stackalloc char[256];
            uint bytes = 510; // so there is always an end
            new Span<char>(name, 256).Clear();
            return PowerReadFriendlyName(0, scheme, 0, 0, name, ref bytes) == 0 ? new string(name) : null;
        }
        finally { LocalFree(scheme); }
    }

    public void Write(int watts)
    {
        // For a moment it may take more than what it can keep up. The maker does not admit those two as low as the first.
        Put(Sustained, watts);
        Put(Slow, Math.Max(watts, LeastSlow));
        Put(Fast, Math.Max(watts, LeastFast));
    }

    public void Back(int mode) => Put(ModeDevice, mode);

    private void Put(uint device, int value)
    {
        Span<byte> asked = stackalloc byte[16], said = stackalloc byte[16];
        said.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(asked, Set);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[4..], 8); // what follows
        BinaryPrimitives.WriteUInt32LittleEndian(asked[8..], device);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[12..], (uint)value);
        fixed (byte* to = asked, from = said)
            if (!DeviceIoControl(_driver, Call, to, 16, from, 16, out _, 0) || BinaryPrimitives.ReadUInt32LittleEndian(said) != 1)
                throw new PowerException("La consola no me deja cambiar los vatios. Los dejo como estaban.");
    }

    /// <summary>What can be set apart for the graphics, in MB. It is only read: to change it, the console has to start again. Empty if it does not say.</summary>
    public IReadOnlyList<int> VideoSizes()
    {
        Span<byte> asked = stackalloc byte[16], said = stackalloc byte[1024];
        said.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(asked, Get);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[4..], 8);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[8..], VideoDevice);
        BinaryPrimitives.WriteUInt32LittleEndian(asked[12..], 0);
        fixed (byte* to = asked, from = said)
            return DeviceIoControl(_driver, Call, to, 16, from, 1024, out _, 0) ? Sizes(said) : [];
    }

    /// <summary>First how many there are, with what they are; then the one there is now, and the list, where the first one is none.</summary>
    internal static IReadOnlyList<int> Sizes(ReadOnlySpan<byte> said)
    {
        const uint Here = 0x10000, InHalves = 0x20000, Broken = 0x80000;
        uint state = BinaryPrimitives.ReadUInt32LittleEndian(said);
        if ((state & Here) == 0 || (state & Broken) != 0) return [];
        var sizes = new List<int>();
        for (int i = 1; i < (state & 0xFFFF) && 8 + i * 2 <= said.Length; i++)
            if (BinaryPrimitives.ReadUInt16LittleEndian(said[(6 + i * 2)..]) is > 0 and var size) sizes.Add((state & InHalves) != 0 ? size * 512 : size);
        return sizes;
    }

    public void Dispose() => _driver.Dispose();

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [LibraryImport("powrprof.dll")] private static partial uint PowerGetActiveScheme(nint root, out nint scheme);
    [LibraryImport("powrprof.dll")] private static partial uint PowerReadFriendlyName(nint root, nint scheme, nint group, nint setting, char* name, ref uint bytes);
    [LibraryImport("kernel32.dll")] private static partial nint LocalFree(nint what);
    [LibraryImport("kernel32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte* input, uint inputSize, byte* output, uint outputSize, out uint returned, nint overlapped);
}
