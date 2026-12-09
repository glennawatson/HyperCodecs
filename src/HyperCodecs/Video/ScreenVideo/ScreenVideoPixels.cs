// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Moves the pixels of blocks into the picture, which is held top row first as blue, green and red bytes.</summary>
internal static class ScreenVideoPixels
{
    /// <summary>The bytes of one pixel.</summary>
    internal const int BytesPerPixel = 3;

    /// <summary>The offset of the green byte in a pixel, after the blue byte.</summary>
    internal const int GreenOffset = 1;

    /// <summary>The offset of the red byte in a pixel.</summary>
    internal const int RedOffset = 2;

    /// <summary>The most bytes a hybrid pixel takes.</summary>
    internal const int HybridPixelBytes = 2;

    /// <summary>The flag in a hybrid pixel's first byte that says the pixel is a 15-bit colour rather than a palette index.</summary>
    private const int ColorFlag = 0x80;

    /// <summary>The bits of the first byte of a 15-bit colour that carry the colour.</summary>
    private const int ColorHighMask = 0x7F;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits in each channel of a 15-bit colour.</summary>
    private const int ChannelBits = 5;

    /// <summary>The mask of one channel of a 15-bit colour.</summary>
    private const int ChannelMask = (1 << ChannelBits) - 1;

    /// <summary>The shift that moves a 5-bit channel to the top of a byte.</summary>
    private const int ChannelWidenShift = 3;

    /// <summary>The shift that repeats the top bits of a 5-bit channel in the low bits of a byte.</summary>
    private const int ChannelRepeatShift = 2;

    /// <summary>The shift of the green channel of a 15-bit colour.</summary>
    private const int GreenShift = ChannelBits;

    /// <summary>The shift of the red channel of a 15-bit colour.</summary>
    private const int RedShift = 10;

    /// <summary>The shift of the red channel of a palette colour.</summary>
    private const int PaletteRedShift = 16;

    /// <summary>Finds where a line of a block starts in the picture.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">The block.</param>
    /// <param name="line">The line of the block, counted from its bottom.</param>
    /// <returns>The offset of the line's first byte in the picture.</returns>
    internal static int LineOffset(ScreenVideoState state, in ScreenVideoBlock block, int line)
    {
        var row = state.Geometry.ImageHeight - 1 - (block.BottomLine + line);
        return ((row * state.Geometry.ImageWidth) + block.X) * BytesPerPixel;
    }

    /// <summary>Copies lines of 24-bit pixels from a block into the picture.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">The block.</param>
    /// <param name="startLine">The first line of the block the data covers, counted from the bottom.</param>
    /// <param name="lines">The number of lines the data covers.</param>
    /// <param name="pixels">The expanded block data, one line after another.</param>
    /// <exception cref="InvalidDataException">The data does not hold exactly the covered pixels.</exception>
    internal static void WriteTrueColor(ScreenVideoState state, in ScreenVideoBlock block, int startLine, int lines, ReadOnlySpan<byte> pixels)
    {
        var lineBytes = block.Width * BytesPerPixel;
        if (pixels.Length != lines * lineBytes)
        {
            throw new InvalidDataException("A Screen Video block does not hold the pixels it covers.");
        }

        for (var line = 0; line < lines; line++)
        {
            pixels.Slice(line * lineBytes, lineBytes).CopyTo(state.Canvas.AsSpan(LineOffset(state, block, startLine + line)));
        }
    }

    /// <summary>Expands lines of hybrid pixels from a block into the picture.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">The block.</param>
    /// <param name="startLine">The first line of the block the data covers, counted from the bottom.</param>
    /// <param name="lines">The number of lines the data covers.</param>
    /// <param name="pixels">The expanded block data.</param>
    /// <exception cref="InvalidDataException">The data ends before every pixel is read.</exception>
    internal static void WriteHybrid(ScreenVideoState state, in ScreenVideoBlock block, int startLine, int lines, ReadOnlySpan<byte> pixels)
    {
        var position = 0;
        for (var line = 0; line < lines; line++)
        {
            var destination = state.Canvas.AsSpan(LineOffset(state, block, startLine + line), block.Width * BytesPerPixel);
            for (var column = 0; column < block.Width; column++)
            {
                position += ReadHybridPixel(pixels[position..], state.Palette, destination.Slice(column * BytesPerPixel, BytesPerPixel));
            }
        }
    }

    /// <summary>Copies a block's lines from one picture to another of the same size.</summary>
    /// <param name="state">The picture, which says where the block lies.</param>
    /// <param name="block">The block.</param>
    /// <param name="source">The picture to copy from.</param>
    /// <param name="destination">The picture to copy into.</param>
    internal static void CopyBlock(ScreenVideoState state, in ScreenVideoBlock block, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var lineBytes = block.Width * BytesPerPixel;
        for (var line = 0; line < block.Height; line++)
        {
            var offset = LineOffset(state, block, line);
            source.Slice(offset, lineBytes).CopyTo(destination[offset..]);
        }
    }

    /// <summary>Reads one hybrid pixel and writes it as blue, green and red.</summary>
    /// <param name="pixels">The data from the pixel on.</param>
    /// <param name="palette">The palette that indices name.</param>
    /// <param name="destination">Receives the three bytes.</param>
    /// <returns>The bytes the pixel took.</returns>
    /// <exception cref="InvalidDataException">The data ends inside the pixel.</exception>
    private static int ReadHybridPixel(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, Span<byte> destination)
    {
        if (pixels.IsEmpty)
        {
            throw new InvalidDataException("A Screen Video block holds too few pixels.");
        }

        var first = pixels[0];
        if ((first & ColorFlag) == 0)
        {
            var color = palette[first];
            destination[0] = (byte)color;
            destination[GreenOffset] = (byte)(color >> ByteBits);
            destination[RedOffset] = (byte)(color >> PaletteRedShift);
            return 1;
        }

        if (pixels.Length < HybridPixelBytes)
        {
            throw new InvalidDataException("A Screen Video block ends inside a 15-bit colour.");
        }

        var packed = ((first & ColorHighMask) << ByteBits) | pixels[1];
        destination[0] = Widen(packed & ChannelMask);
        destination[GreenOffset] = Widen((packed >> GreenShift) & ChannelMask);
        destination[RedOffset] = Widen(packed >> RedShift);
        return HybridPixelBytes;
    }

    /// <summary>Widens a 5-bit channel to a byte by repeating its top bits, so 31 becomes 255.</summary>
    /// <param name="channel">The channel, from 0 to 31.</param>
    /// <returns>The byte.</returns>
    private static byte Widen(int channel) => (byte)((channel << ChannelWidenShift) | (channel >> ChannelRepeatShift));
}
