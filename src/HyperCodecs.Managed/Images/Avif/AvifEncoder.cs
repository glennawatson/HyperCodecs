// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Writes lossless opaque grayscale AVIF stills with at most eight distinct values per tile.</summary>
internal static class AvifEncoder
{
    /// <summary>Capacity for a complete AV1 item including its headers and arithmetic termination.</summary>
    internal const int PacketCapacity = Av1StillHeaderWriter.TileStart + Av1PaletteWriter.MaximumTileBytes;

    /// <summary>Encodes a monochrome AV1 key frame or a grid of independently coded tiles.</summary>
    /// <param name="pixels">Packed, top-down, straight RGBA8 pixels. All pixels must be opaque grayscale.</param>
    /// <param name="size">The visible image dimensions.</param>
    /// <param name="destination">The writer receiving the AVIF file.</param>
    /// <param name="cancellationToken">Cancels validation and encoding before the file is committed to the writer.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or the input size does not match the dimensions.</exception>
    /// <exception cref="NotSupportedException">The pixels or dimensions are outside the lossless monochrome subset.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(size.Width, 1, nameof(size));
        ArgumentOutOfRangeException.ThrowIfLessThan(size.Height, 1, nameof(size));
        var blockSize = GetBlockSize(size, out var paddedSize);
        if (blockSize == 0)
        {
            AvifGridEncoder.Encode(pixels, AvifGridLayout.Create(size), destination, cancellationToken);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        Span<byte> packet = stackalloc byte[PacketCapacity];
        var length = EncodePacket(pixels, size, paddedSize, blockSize, packet, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var output = destination.GetSpan(AvifStillContainer.HeaderCapacity + length);
        destination.Advance(AvifStillContainer.Write(output, size, packet[..length]));
    }

    /// <summary>Writes one independently decodable monochrome tile item.</summary>
    /// <param name="pixels">The visible RGBA samples in packed row order.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="paddedSize">The dimensions rounded for palette syntax.</param>
    /// <param name="blockSize">The square prediction block side.</param>
    /// <param name="packet">Storage for the complete item.</param>
    /// <param name="cancellationToken">Cancels palette mapping and coding.</param>
    /// <returns>The AV1 item length in bytes.</returns>
    [SkipLocalsInit]
    internal static int EncodePacket(ReadOnlySpan<byte> pixels, ImageSize size, ImageSize paddedSize, int blockSize, Span<byte> packet, CancellationToken cancellationToken)
    {
        Span<byte> palette = stackalloc byte[Av1Palette.MaximumColors];
        var count = Av1PaletteInput.Read(MemoryMarshal.Cast<byte, uint>(pixels), palette, out var uniform);
        var colors = palette[..count];
        Span<byte> map = stackalloc byte[Av1PaletteWriter.MaximumIndices];
        FillMap(pixels, size, paddedSize, colors, uniform, map, cancellationToken);

        var tileLength = Av1PaletteWriter.Write(packet[Av1StillHeaderWriter.TileStart..], map, paddedSize, blockSize, colors, cancellationToken);
        Av1StillHeaderWriter.Write(packet, size, tileLength);
        return Av1StillHeaderWriter.TileStart + tileLength;
    }

    /// <summary>Checks that the frame has exactly one coded square partition.</summary>
    /// <param name="size">The visible dimensions in pixels.</param>
    /// <param name="paddedSize">Receives the dimensions rounded to the mode grid.</param>
    /// <returns>The AV1 prediction block dimension, or zero if a grid is needed.</returns>
    private static int GetBlockSize(ImageSize size, out ImageSize paddedSize)
    {
        paddedSize = default;
        if (size.Width is < Av1StillHeaderWriter.MinimumLevelDimension or > Av1Palette.MaximumBlock
            || size.Height is < Av1StillHeaderWriter.MinimumLevelDimension or > Av1Palette.MaximumBlock)
        {
            return 0;
        }

        paddedSize = Av1StillBlock.Pad(size);
        return Av1StillBlock.GetSquareBlockSize(paddedSize);
    }

    /// <summary>Fills the rounded map with indices for the chosen palette.</summary>
    /// <param name="source">The visible RGBA pixels.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="paddedSize">The mode-grid dimensions.</param>
    /// <param name="colors">The luma values in increasing order.</param>
    /// <param name="uniform">Whether every visible pixel has the same luma.</param>
    /// <param name="map">The palette index buffer.</param>
    /// <param name="cancellationToken">Cancels map generation.</param>
    private static void FillMap(ReadOnlySpan<byte> source, ImageSize size, ImageSize paddedSize, ReadOnlySpan<byte> colors, bool uniform, Span<byte> map, CancellationToken cancellationToken)
    {
        if (uniform)
        {
            map[..(paddedSize.Width * paddedSize.Height)].Fill(source[0] == colors[0] ? (byte)0 : (byte)1);
            return;
        }

        Av1PaletteInput.Map(source, size, paddedSize, colors, map, cancellationToken);
    }
}
