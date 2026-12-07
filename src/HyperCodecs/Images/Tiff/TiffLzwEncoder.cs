// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Compression;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes row-predicted LZW strips under TIFF 6.0 sections 13 and 14.</summary>
internal static class TiffLzwEncoder
{
    /// <summary>The residual byte count encoded between cancellation checks.</summary>
    private const int PredictionBatch = 4096;

    /// <summary>The first dictionary code TIFF never assigns before clearing.</summary>
    private const int ClearAt = LzwCode.TableSize - 1;

    /// <summary>Writes or sizes one LZW strip with independent prediction at each row.</summary>
    /// <param name="source">The original packed RGBA8 strip.</param>
    /// <param name="rowBytes">The number of bytes in one complete row.</param>
    /// <param name="destination">The pre-sized strip buffer, or empty for sizing.</param>
    /// <param name="cancellationToken">Cancels prediction and encoding between bounded batches.</param>
    /// <returns>The encoded byte count including the clear and end codes.</returns>
    [SkipLocalsInit]
    internal static int Encode(ReadOnlySpan<byte> source, int rowBytes, Span<byte> destination, CancellationToken cancellationToken)
    {
        Span<uint> lookup = stackalloc uint[LzwWriteDictionary.HashCapacity];
        var encoder = new LzwWriteDictionary(lookup, destination, LzwCode.EarlyChange, ClearAt);
        Span<byte> prediction = stackalloc byte[PredictionBatch];
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteRow(source[..rowBytes], prediction, ref encoder, cancellationToken);
            source = source[rowBytes..];
        }

        return encoder.Finish();
    }

    /// <summary>Encodes or sizes one strip without applying the horizontal predictor.</summary>
    /// <param name="source">The original sample units.</param>
    /// <param name="destination">Space for the encoded strip, or empty for sizing.</param>
    /// <param name="cancellationToken">Cancels between input batches.</param>
    /// <returns>The length of the byte-aligned LZW stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int EncodeRaw(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        LzwWriter.Encode(source, destination, LzwCode.EarlyChange, ClearAt, cancellationToken);

    /// <summary>Preserves the first pixel and feeds horizontal component differences thereafter.</summary>
    /// <param name="row">The packed RGBA8 row.</param>
    /// <param name="scratch">The reusable difference buffer.</param>
    /// <param name="encoder">The strip's uninterrupted LZW state.</param>
    /// <param name="cancellationToken">Cancels between batches.</param>
    private static void WriteRow(scoped ReadOnlySpan<byte> row, scoped Span<byte> scratch, scoped ref LzwWriteDictionary encoder, CancellationToken cancellationToken)
    {
        const int PixelBytes = ImageSize.PixelBytes;
        encoder.Append(row[..PixelBytes]);
        for (var offset = PixelBytes; offset < row.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(scratch.Length, row.Length - offset);
            var residuals = scratch[..count];
            ImageByteDifference.Write(row.Slice(offset, count), row.Slice(offset - PixelBytes, count), residuals, vectorize: true);
            encoder.Append(residuals);
            offset += count;
        }
    }
}
