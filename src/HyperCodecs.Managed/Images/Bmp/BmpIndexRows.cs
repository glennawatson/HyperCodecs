// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Bmp;

/// <summary>Validates palette indices and writes packed index rows.</summary>
internal static class BmpIndexRows
{
    /// <summary>The number of index bytes converted between cancellation checks, divisible by eight.</summary>
    private const int ChunkPixels = 4_096;

    /// <summary>Checks the index raster and palette shape before encoding.</summary>
    /// <param name="indices">One byte per pixel.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="paletteRedGreenBlue">The packed RGB palette.</param>
    /// <param name="depth">The maximum number of bits in an index.</param>
    /// <returns>The highest valid index.</returns>
    internal static byte Validate(ReadOnlySpan<byte> indices, ImageSize size, ReadOnlySpan<byte> paletteRedGreenBlue, int depth)
    {
        const int EntryBytes = BmpBlueGreenRedRows.BlueGreenRedBytes;
        ArgumentOutOfRangeException.ThrowIfNotEqual(indices.Length, size.RedGreenBlueAlphaByteCount / PixelSizes.RgbaBytes, nameof(indices));
        ArgumentOutOfRangeException.ThrowIfZero(paletteRedGreenBlue.Length, nameof(paletteRedGreenBlue));
        ArgumentOutOfRangeException.ThrowIfNotEqual(paletteRedGreenBlue.Length % EntryBytes, 0, nameof(paletteRedGreenBlue));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paletteRedGreenBlue.Length, (1 << depth) * EntryBytes, nameof(paletteRedGreenBlue));
        return (byte)((paletteRedGreenBlue.Length / EntryBytes) - 1);
    }

    /// <summary>Rejects an index that has no palette entry.</summary>
    /// <param name="indices">A span of palette indices.</param>
    /// <param name="maximumIndex">The last index in the palette.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="ArgumentException">An index has no matching palette entry.</exception>
    internal static void ValidateColours(ReadOnlySpan<byte> indices, byte maximumIndex, CancellationToken cancellationToken)
    {
        while (!indices.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(indices.Length, ChunkPixels);
            if (maximumIndex != byte.MaxValue && indices[..length].ContainsAnyExceptInRange((byte)0, maximumIndex))
            {
                throw new ArgumentException("A BMP palette index has no matching colour.", nameof(indices));
            }

            indices = indices[length..];
        }
    }

    /// <summary>Gets the stored bytes needed for the indices before alignment padding.</summary>
    /// <param name="count">The number of indices.</param>
    /// <param name="depth">The bits per index.</param>
    /// <returns>The number of bytes including the final partial byte.</returns>
    internal static int PackedLength(int count, int depth) => ((count - 1) / (BmpHeader.IndexDepth / depth)) + 1;

    /// <summary>Writes packed indices from most to least significant bits.</summary>
    /// <param name="source">The indices.</param>
    /// <param name="destination">The exact number of packed bytes.</param>
    /// <param name="depth">The bits per index.</param>
    internal static void Pack(ReadOnlySpan<byte> source, Span<byte> destination, int depth)
    {
        if (depth == BmpHeader.IndexDepth)
        {
            source.CopyTo(destination);
            return;
        }

        var perByte = BmpHeader.IndexDepth / depth;
        foreach (ref var packed in destination)
        {
            var count = Math.Min(source.Length, perByte);
            var value = 0;
            for (var index = 0; index < count; index++)
            {
                value |= source[index] << (BmpHeader.IndexDepth - ((index + 1) * depth));
            }

            packed = (byte)value;
            source = source[count..];
        }
    }

    /// <summary>Writes one uncompressed scanline in bounded blocks.</summary>
    /// <param name="source">The scanline indices, without padding.</param>
    /// <param name="depth">The bits per index.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    internal static void Write(ReadOnlySpan<byte> source, int depth, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(source.Length, ChunkPixels);
            var length = PackedLength(count, depth);
            Pack(source[..count], destination.GetSpan(length)[..length], depth);
            destination.Advance(length);
            source = source[count..];
        }
    }
}
