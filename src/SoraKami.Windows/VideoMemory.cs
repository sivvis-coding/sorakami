using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SoraKami.Performance;

namespace SoraKami.Windows;

/// <summary>How much memory a game and the rest take, as the Task Manager says it.</summary>
public static unsafe partial class VideoMemory
{
    private const uint Large = 0x00000400, MoreData = 0x800007D2; // a long, and the list does not fit

    /// <param name="video">What is set apart for the graphics, from <see cref="Size"/>.</param>
    /// <returns>Null if Windows does not say it, or the game has closed.</returns>
    public static MemoryUse? Of(int process, int video)
    {
        if (PdhOpenQueryW(0, 0, out var query) != 0) return null;
        try
        {
            // In English whatever the language of Windows is. A game is there once for each card.
            if (Add($@"\GPU Process Memory(pid_{process}_*)\Dedicated Usage") is not { } own || Add($@"\GPU Process Memory(pid_{process}_*)\Shared Usage") is not { } borrowed
                || Add(@"\GPU Adapter Memory(*)\Dedicated Usage") is not { } all || PdhCollectQueryData(query) != 0) return null;
            if (Read(own) is not { Count: > 0 } mine || Read(all) is not { Count: > 0 } everybody) return null;
            using var game = Process.GetProcessById(process);
            return new(video, Mb(everybody.Max()), Mb(mine.Sum()), Mb(Read(borrowed)?.Sum() ?? 0), Mb(game.WorkingSet64), Machine.FreeMemoryMb());
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; } // it has closed meanwhile
        finally { _ = PdhCloseQuery(query); }

        nint? Add(string what) => PdhAddEnglishCounterW(query, what, 0, out var counter) == 0 ? counter : null;
        static int Mb(long bytes) => (int)(bytes >> 20);
    }

    /// <summary>What is set apart for the graphics, in MB, or null. It only changes when the machine starts.</summary>
    public static int? Size(string gpuName)
    {
        try
        {
            using var card = Machine.Card(gpuName);
            return card?.GetValue("HardwareInformation.qwMemorySize") is long bytes and > 0 ? (int)(bytes >> 20) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    private static List<long>? Read(nint counter)
    {
        uint bytes = 0;
        if (PdhGetFormattedCounterArrayW(counter, Large, ref bytes, out _, null) != MoreData) return null;
        var list = new byte[bytes];
        fixed (byte* start = list)
        {
            if (PdhGetFormattedCounterArrayW(counter, Large, ref bytes, out uint count, start) != 0) return null;
            var items = (Item*)start;
            var found = new List<long>();
            for (int i = 0; i < count; i++) if (items[i].Status <= 1) found.Add(items[i].Value); // 0 and 1 are good
            return found;
        }
    }

    // The value is a union as wide as a long, so it begins at 8 after its status.
    [StructLayout(LayoutKind.Sequential)] private struct Item { public nint Name; public uint Status; public long Value; }

    [LibraryImport("pdh.dll")] private static partial uint PdhOpenQueryW(nint source, nint user, out nint query);
    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [LibraryImport("pdh.dll")] private static partial uint PdhCollectQueryData(nint query);
    [LibraryImport("pdh.dll")] private static partial uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bytes, out uint count, byte* items);
    [LibraryImport("pdh.dll")] private static partial uint PdhCloseQuery(nint query);
}
