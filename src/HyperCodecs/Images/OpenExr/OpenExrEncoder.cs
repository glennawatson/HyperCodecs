// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Appends a single-part OpenEXR image with one raw FLOAT chunk per scanline.</summary>
internal static class OpenExrEncoder
{
    /// <summary>The encoded sample bytes plus the length and offset fields for each row.</summary>
    internal const int RowOverhead = (sizeof(int) * 2) + sizeof(ulong);

    /// <summary>The chunk's absolute scanline coordinate and payload length.</summary>
    private const int ChunkHeaderBytes = sizeof(int) * 2;

    /// <summary>The encoded length of one four-channel FLOAT pixel.</summary>
    private const int StoredPixelBytes = ImageSize.PixelBytes * sizeof(float);

    /// <summary>Writes straight linear RGBA8 as associated FLOAT channels without a transfer curve.</summary>
    /// <param name="pixels">The packed top-down straight RGBA8 input.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the complete image.</param>
    /// <param name="cancellationToken">Cancels writing. The destination may contain a partial image.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        WriteImage(new(pixels, []), size, destination, cancellationToken);
    }

    /// <summary>Writes associated linear RGBA FLOAT samples without clipping or changing their bits.</summary>
    /// <param name="pixels">The packed top-down linear input, with associated alpha.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the complete image.</param>
    /// <param name="cancellationToken">Cancels writing. The destination may contain a partial image.</param>
    internal static void Encode(ReadOnlySpan<float> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        WriteImage(new([], pixels), size, destination, cancellationToken);
    }

    /// <summary>Writes the header, computes file-relative offsets and emits the scanline chunks.</summary>
    /// <param name="source">The source pixels in their caller-selected representation.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the image.</param>
    /// <param name="cancellationToken">Cancels writing between offset entries and scanlines.</param>
    private static void WriteImage(OpenExrEncoderInput source, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int MaximumWidth = (int.MaxValue - ChunkHeaderBytes) / StoredPixelBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, MaximumWidth, nameof(size));
        var sampleCount = size.Width * ImageSize.PixelBytes;
        var scanlineBytes = size.Width * StoredPixelBytes;
        var chunkBytes = ChunkHeaderBytes + scanlineBytes;
        var headerBytes = OpenExrEncoderHeader.Write(size, destination);
        WriteOffsets(headerBytes + ((long)size.Height * sizeof(ulong)), size.Height, chunkBytes, destination, cancellationToken);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = destination.GetSpan(chunkBytes);
            BinaryPrimitives.WriteInt32LittleEndian(chunk, row);
            BinaryPrimitives.WriteInt32LittleEndian(chunk[sizeof(int)..], scanlineBytes);
            source.WriteRow(row * sampleCount, sampleCount, chunk.Slice(ChunkHeaderBytes, scanlineBytes));
            destination.Advance(chunkBytes);
        }
    }

    /// <summary>Writes one offset per line, relative to this file rather than the start of the writer.</summary>
    /// <param name="chunkOffset">The offset of the first scanline chunk.</param>
    /// <param name="rows">The number of scanlines.</param>
    /// <param name="chunkBytes">The byte length of each chunk, including its header.</param>
    /// <param name="destination">The writer at the end of the header.</param>
    /// <param name="cancellationToken">Cancels table writing.</param>
    private static void WriteOffsets(long chunkOffset, int rows, int chunkBytes, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        const int TableBatch = 256;
        while (rows > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(rows, TableBatch);
            var bytes = length * sizeof(ulong);
            var table = destination.GetSpan(bytes);
            for (var index = 0; index < length; index++)
            {
                BinaryPrimitives.WriteInt64LittleEndian(table[(index * sizeof(ulong))..], chunkOffset);
                chunkOffset += chunkBytes;
            }

            destination.Advance(bytes);
            rows -= length;
        }
    }
}
