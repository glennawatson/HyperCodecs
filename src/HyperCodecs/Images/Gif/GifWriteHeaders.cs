// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Writes the GIF89a logical screen, image and extension descriptors.</summary>
internal static class GifWriteHeaders
{
    /// <summary>The bytes in a signature and logical screen descriptor.</summary>
    internal const int ScreenLength = 13;

    /// <summary>The bytes in a graphic control extension including its terminator.</summary>
    internal const int ControlLength = 8;

    /// <summary>The bytes in an image descriptor, excluding the optional palette and LZW width byte.</summary>
    internal const int ImageLength = 10;

    /// <summary>The position of the logical screen width.</summary>
    private const int ScreenSizeOffset = 6;

    /// <summary>The position of the packed logical screen flags.</summary>
    private const int ScreenFlagsOffset = 10;

    /// <summary>The position of the global palette background index.</summary>
    private const int BackgroundOffset = 11;

    /// <summary>The position of the disposal and transparency flags in graphic control.</summary>
    private const int ControlFlagsOffset = 3;

    /// <summary>The position of the frame delay in graphic control.</summary>
    private const int DelayOffset = 4;

    /// <summary>The position of the transparent palette index in graphic control.</summary>
    private const int TransparentOffset = 6;

    /// <summary>The bit position of the graphic control disposal method.</summary>
    private const int DisposalShift = 2;

    /// <summary>The logical screen's eight-bit source colour resolution.</summary>
    private const int ColourResolution = 0x70;

    /// <summary>The flag indicating the descriptor is followed by a colour table.</summary>
    private const int TableFlag = 0x80;

    /// <summary>The minimum LZW symbol width even for monochrome images.</summary>
    private const int MinimumLzwWidth = 2;

    /// <summary>Finds how many bits index the padded colour table.</summary>
    /// <param name="redGreenBlue">The unpadded triplets, empty when the table is absent.</param>
    /// <returns>The index width, or zero when no table is present.</returns>
    internal static int PaletteWidth(ReadOnlySpan<byte> redGreenBlue) =>
        redGreenBlue.IsEmpty ? 0 : BitOperations.Log2((uint)Math.Max(1, (redGreenBlue.Length / GifColours.EntryBytes) - 1)) + 1;

    /// <summary>Gets the stored size of a table after padding it to a power of two.</summary>
    /// <param name="width">Its index width, or zero for no table.</param>
    /// <returns>The bytes in the table.</returns>
    internal static int PaletteBytes(int width) => width == 0 ? 0 : GifColours.EntryBytes << width;

    /// <summary>Gets the minimum LZW width from the active colour table.</summary>
    /// <param name="width">The active table index width.</param>
    /// <returns>The width to send in the image data prefix.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MinimumWidth(int width) => Math.Max(MinimumLzwWidth, width);

    /// <summary>Writes the logical screen and its optional global table (GIF89a §§17–19).</summary>
    /// <param name="output">Space for the descriptor and padded palette.</param>
    /// <param name="size">The logical screen size.</param>
    /// <param name="redGreenBlue">The global colour triplets.</param>
    /// <param name="width">The table index width.</param>
    /// <param name="background">The global palette's background index, or zero without a table.</param>
    internal static void WriteScreen(Span<byte> output, ImageSize size, ReadOnlySpan<byte> redGreenBlue, int width, byte background)
    {
        "GIF89a"u8.CopyTo(output);
        WritePair(output[ScreenSizeOffset..], size.Width, size.Height);
        output[ScreenFlagsOffset] = (byte)(ColourResolution | PaletteFlags(width));
        output[BackgroundOffset] = background;
        output[ScreenLength - 1] = 0;
        WritePalette(output[ScreenLength..], redGreenBlue);
    }

    /// <summary>Writes a GIF89a §23 graphic control extension.</summary>
    /// <param name="output">The space preceding the image descriptor.</param>
    /// <param name="disposal">The frame's disposal method.</param>
    /// <param name="delay">The delay in centiseconds.</param>
    /// <param name="index">The transparent palette entry, or -1 when absent.</param>
    internal static void WriteControl(Span<byte> output, GifDisposal disposal, ushort delay, int index)
    {
        ReadOnlySpan<byte> prefix = [0x21, 0xF9, 0x04];
        prefix.CopyTo(output);
        output[ControlFlagsOffset] = (byte)(((int)disposal << DisposalShift) | (index >= 0 ? 1 : 0));
        BinaryPrimitives.WriteUInt16LittleEndian(output[DelayOffset..], delay);
        output[TransparentOffset] = index >= 0 ? (byte)index : (byte)0;
        output[ControlLength - 1] = 0;
    }

    /// <summary>Writes the origin, size and local palette flags of a row-major image (GIF89a §20).</summary>
    /// <param name="output">The image descriptor.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="left">The horizontal origin.</param>
    /// <param name="top">The vertical origin.</param>
    /// <param name="width">The local palette width, or zero to use the global palette.</param>
    internal static void WriteImage(Span<byte> output, ImageSize size, int left, int top, int width)
    {
        output[0] = 0x2C;
        WritePair(output[1..], left, top);
        WritePair(output[(1 + sizeof(uint))..], size.Width, size.Height);
        output[ImageLength - 1] = PaletteFlags(width);
    }

    /// <summary>Copies the colour triplets and clears only the palette padding.</summary>
    /// <param name="output">Space for the power-of-two palette.</param>
    /// <param name="redGreenBlue">The unpadded palette.</param>
    internal static void WritePalette(Span<byte> output, ReadOnlySpan<byte> redGreenBlue)
    {
        redGreenBlue.CopyTo(output);
        output[redGreenBlue.Length..].Clear();
    }

    /// <summary>Writes a Netscape application extension (GIF89a §26) for repeating the animation.</summary>
    /// <param name="destination">The writer positioned before the first frame.</param>
    /// <param name="repeatCount">The additional repetitions, or zero to loop without limit.</param>
    internal static void WriteRepeat(IBufferWriter<byte> destination, ushort repeatCount)
    {
        ReadOnlySpan<byte> prefix = [0x21, 0xFF, 0x0B];
        var identifier = "NETSCAPE2.0"u8;
        ReadOnlySpan<byte> subBlock = [0x03, 1];
        var subBlockAt = prefix.Length + identifier.Length;
        var countAt = subBlockAt + subBlock.Length;
        var length = countAt + sizeof(ushort) + 1;
        var bytes = destination.GetSpan(length);
        prefix.CopyTo(bytes);
        identifier.CopyTo(bytes[prefix.Length..]);
        subBlock.CopyTo(bytes[subBlockAt..]);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[countAt..], repeatCount);
        bytes[length - 1] = 0;
        destination.Advance(length);
    }

    /// <summary>Ends a complete GIF89a data stream.</summary>
    /// <param name="destination">The completed GIF writer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteTrailer(IBufferWriter<byte> destination) => destination.Write<byte>([0x3B]);

    /// <summary>Gets the table-present flag and width field for a descriptor.</summary>
    /// <param name="width">The palette index width.</param>
    /// <returns>The packed flags.</returns>
    private static byte PaletteFlags(int width) => width == 0 ? (byte)0 : (byte)(TableFlag | (width - 1));

    /// <summary>Writes two unsigned little-endian GIF coordinates or dimensions.</summary>
    /// <param name="output">Space for the two fields.</param>
    /// <param name="first">The horizontal value.</param>
    /// <param name="second">The vertical value.</param>
    private static void WritePair(Span<byte> output, int first, int second)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(output, (ushort)first);
        BinaryPrimitives.WriteUInt16LittleEndian(output[sizeof(ushort)..], (ushort)second);
    }
}
