// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Reads the first table-based image from a GIF87a or GIF89a data stream.</summary>
internal static class GifImage
{
    /// <summary>The combined length of the signature and logical screen descriptor.</summary>
    private const int HeaderLength = 13;

    /// <summary>The offset of the dimensions in the logical screen descriptor.</summary>
    private const int SizeOffset = 6;

    /// <summary>The offset of the logical screen descriptor's packed byte.</summary>
    private const int ScreenFlagsOffset = 10;

    /// <summary>The offset of the logical screen background index.</summary>
    private const int BackgroundOffset = 11;

    /// <summary>Tests for the GIF87a or GIF89a signature.</summary>
    /// <param name="source">The encoded data.</param>
    /// <returns>Whether the signature is recognised.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.StartsWith("GIF87a"u8) || source.StartsWith("GIF89a"u8);

    /// <summary>Reads the logical screen dimensions without scanning image blocks.</summary>
    /// <param name="source">The encoded data.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The logical screen dimensions.</returns>
    /// <exception cref="InvalidDataException">The logical screen descriptor is missing or invalid.</exception>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < HeaderLength || !Matches(source))
        {
            throw new InvalidDataException("Invalid GIF logical screen descriptor.");
        }

        var size = new ImageSize(
            BinaryPrimitives.ReadUInt16LittleEndian(source[SizeOffset..]),
            BinaryPrimitives.ReadUInt16LittleEndian(source[(SizeOffset + sizeof(ushort))..]));
        _ = size.RedGreenBlueAlphaByteCount;
        return size;
    }

    /// <summary>Decodes the first table-based image into a caller-owned RGBA8 buffer.</summary>
    /// <param name="source">The encoded data.</param>
    /// <param name="destination">The packed logical screen pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The logical screen dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is shorter than the packed logical screen.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var screen = Open(source.Span, cancellationToken);
        var output = GetOutput(destination, screen.Size);
        var blocks = screen.Blocks;
        var frame = blocks.ReadFirstFrame(screen.Size, cancellationToken);
        return WriteFirstFrame(blocks, frame, screen, output, cancellationToken);
    }

    /// <summary>Writes the first image, including the standalone image's transparent background.</summary>
    /// <param name="blocks">The stream immediately after the first image descriptor.</param>
    /// <param name="frame">The descriptor and control data for the image.</param>
    /// <param name="screen">The logical screen and its global palette.</param>
    /// <param name="output">The logical screen canvas.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The logical screen dimensions.</returns>
    internal static ImageSize WriteFirstFrame(GifBlocks blocks, scoped in GifFrame frame, scoped GifScreen screen, scoped Span<uint> output, CancellationToken cancellationToken)
    {
        if (!frame.Covers(screen.Size))
        {
            output.Fill(GifColours.ReadBackground(screen.GlobalPalette, screen.BackgroundIndex, frame.Control.TransparentIndex));
        }

        blocks = WriteFrame(blocks, frame, screen, output, composite: false, cancellationToken);
        _ = blocks.CountFrames(screen.Size, cancellationToken);
        return screen.Size;
    }

    /// <summary>Reads the logical screen dimensions, global palette and background index.</summary>
    /// <param name="source">The encoded data.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The logical screen and the blocks that follow it.</returns>
    internal static GifScreen Open(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var size = GetSize(source, cancellationToken);
        var blocks = new GifBlocks(source[HeaderLength..]);
        var global = blocks.ReadPalette(source[ScreenFlagsOffset]);
        return new(size, global, source[BackgroundOffset], blocks);
    }

    /// <summary>Validates the output buffer and selects only the logical screen pixels.</summary>
    /// <param name="destination">The caller's output buffer.</param>
    /// <param name="size">The dimensions of the logical screen.</param>
    /// <returns>The packed RGBA words of the logical screen.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is shorter than the packed logical screen.</exception>
    internal static Span<uint> GetOutput(Span<byte> destination, ImageSize size)
    {
        var byteCount = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));
        return MemoryMarshal.Cast<byte, uint>(destination[..byteCount]);
    }

    /// <summary>Decodes an image rectangle into the canvas using its active colour table.</summary>
    /// <param name="blocks">The stream immediately after the image descriptor.</param>
    /// <param name="frame">The descriptor and control data for the image.</param>
    /// <param name="screen">The logical screen and its global palette.</param>
    /// <param name="output">The logical screen canvas.</param>
    /// <param name="composite">Whether transparent indices leave existing pixels in place.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The stream immediately after the image data.</returns>
    internal static GifBlocks WriteFrame(GifBlocks blocks, scoped in GifFrame frame, scoped GifScreen screen, scoped Span<uint> output, bool composite, CancellationToken cancellationToken)
    {
        var data = new GifImageData(blocks, frame.Flags);
        var transparentIndex = frame.Control.TransparentIndex;
        Span<uint> colours = stackalloc uint[GifColours.MaximumColours];
        var palette = GifColours.Read(data.GetTable(screen.GlobalPalette), colours, transparentIndex, data.MinimumWidth);
        var pixels = new GifPixels<uint>(output, palette, screen.Size.Width, frame, composite ? transparentIndex : -1, cancellationToken);
        return GifLzw.Decode(data.Blocks, data.MinimumWidth, pixels);
    }
}
