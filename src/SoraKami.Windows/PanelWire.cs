using System.Buffers.Binary;

namespace SoraKami.Windows;

/// <summary>All that the widget can say. It is a list on purpose: nothing that is not here can be asked of SoraKami from outside.</summary>
public enum PanelSays : byte
{
    /// <summary>Who is there, with the version of this language.</summary>
    Hello = 1,
    /// <summary>How big it is, in dots, and how many hundredths of a dot each unit is.</summary>
    Size,
    /// <summary>It is seen. Said again and again: a widget that Windows has stopped says nothing, and by then nobody is looking.</summary>
    Shown,
    Hidden,
    /// <summary>It is still seen, but the player is at another one.</summary>
    Away,
    /// <summary>A button of the gamepad: one of <see cref="PanelPad"/>.</summary>
    Press,
    /// <summary>A finger or the mouse, in dots.</summary>
    Tap,
    /// <summary>How many units down.</summary>
    Scroll,
    /// <summary>The last picture is on the screen, so there can be another.</summary>
    Got,
}

/// <summary>The ones of <c>Pad</c> that mean something in the panel, with the same numbers. The widget is built without that one.</summary>
public enum PanelPad : short { Up, Down, Left, Right, A, B, X, Y, LB, RB }

/// <summary>
/// What SoraKami and its widget say to each other. This file goes in both programs, which are not updated at the same time: if what is said
/// here changes in a way that the other would not understand, so does <see cref="Version"/>.
/// </summary>
public readonly record struct PanelAct(PanelSays What, short A = 0, short B = 0, short C = 0)
{
    public const short Version = 1;
    public const string Pipe = "SoraKami.Panel";
    public const int Length = 8;
    /// <summary>How often <see cref="PanelSays.Shown"/> is said.</summary>
    public static readonly TimeSpan Each = TimeSpan.FromSeconds(1);

    public byte[] ToBytes()
    {
        var bytes = new byte[Length];
        bytes[0] = (byte)What;
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2), A);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(4), B);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(6), C);
        return bytes;
    }

    /// <returns>Null if it is nothing that can be said.</returns>
    public static PanelAct? Read(ReadOnlySpan<byte> bytes) => bytes.Length != Length || bytes[0] is < (byte)PanelSays.Hello or > (byte)PanelSays.Got || bytes[1] != 0 ? null
        : new((PanelSays)bytes[0], BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]), BinaryPrimitives.ReadInt16LittleEndian(bytes[4..]), BinaryPrimitives.ReadInt16LittleEndian(bytes[6..]));
}

/// <summary>What goes before each picture: how big it is, and how many bytes it takes packed. The picture is BGRA, packed with Deflate.</summary>
public readonly record struct PanelPicture(int Width, int Height, int Packed)
{
    public const int Length = 12;
    /// <summary>More than any widget can be.</summary>
    public const int Most = 4096;
    /// <summary>Instead of a picture: they do not speak the same version.</summary>
    public static readonly PanelPicture Strangers = new(0, 0, 0);
    public int Bytes => Width * Height * 4;

    public byte[] ToBytes()
    {
        var bytes = new byte[Length];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, Width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), Height);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), Packed);
        return bytes;
    }

    /// <returns>Null if there can be no picture like that.</returns>
    public static PanelPicture? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length) return null;
        var it = new PanelPicture(BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]), BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]));
        return it == Strangers || it is { Width: > 0 and <= Most, Height: > 0 and <= Most, Packed: > 0 } && it.Packed <= it.Bytes + 65536 ? it : null;
    }
}
