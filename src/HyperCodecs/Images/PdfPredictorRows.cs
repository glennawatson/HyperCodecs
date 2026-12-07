// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Applies PDF image predictors before compression or reverses them after decompression.</summary>
public static class PdfPredictorRows
{
    /// <summary>Gets the number of bytes needed to store the predicted rows.</summary>
    /// <param name="sampleBytes">The number of original bytes, including any row padding bits.</param>
    /// <param name="options">The PDF predictor and sample layout.</param>
    /// <returns>The number of bytes to supply to the compressor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetEncodedLength(int sampleBytes, PdfPredictorOptions options) => GetEncodedLength(sampleBytes, PdfPredictorLayout.Create(options));

    /// <summary>Writes predicted rows for PDF Flate or LZW compression (ISO 32000-2, 7.4.4.4).</summary>
    /// <param name="samples">Complete rows of high-bit-first samples, including any row padding bits.</param>
    /// <param name="destination">Receives the predicted rows. It cannot overlap the source.</param>
    /// <param name="options">The PDF predictor and sample layout.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The number of bytes written.</returns>
    public static int Encode(ReadOnlySpan<byte> samples, Span<byte> destination, PdfPredictorOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var layout = PdfPredictorLayout.Create(options);
        var length = GetEncodedLength(samples.Length, layout);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        destination = destination[..length];
        ArgumentOutOfRangeException.ThrowIfEqual(samples.Overlaps(destination), true, nameof(destination));

        switch (options.Predictor)
        {
            case PdfImagePredictor.None:
            {
                samples.CopyTo(destination);
                break;
            }

            case PdfImagePredictor.TiffHorizontal:
            {
                PdfTiffPrediction.Encode(samples, destination, layout, options, cancellationToken);
                break;
            }

            default:
            {
                PdfPngPrediction.Encode(samples, destination, layout, options.Predictor, cancellationToken);
                break;
            }
        }

        return length;
    }

    /// <summary>Reconstructs high-bit-first samples in the same buffer (ISO 32000-2, 7.4.4.4).</summary>
    /// <param name="data">The decompressed predicted rows, which are overwritten.</param>
    /// <param name="options">The PDF predictor and sample layout. PNG decoding uses each row's tag.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The length of the reconstructed prefix of <paramref name="data"/>.</returns>
    /// <exception cref="InvalidDataException">A row is incomplete or has an invalid PNG tag. Earlier rows may already have been reconstructed.</exception>
    public static int Decode(Span<byte> data, PdfPredictorOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var layout = PdfPredictorLayout.Create(options);
        if (data.Length % layout.EncodedRowBytes != 0)
        {
            throw new InvalidDataException("The PDF predictor stream ends in a partial row.");
        }

        return DecodeRows(data, layout, options, 0, PdfPredictorRecovery.None, cancellationToken);
    }

    /// <summary>Reconstructs the available bytes in place, including an incomplete final row.</summary>
    /// <param name="data">The decompressed predicted bytes, which are overwritten.</param>
    /// <param name="options">The PDF predictor and sample layout.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The decoded prefix length, excluding PNG tags. A lone byte of an incomplete TIFF 16-bit sample is left unchanged.</returns>
    /// <exception cref="InvalidDataException">A PNG tag is invalid. Earlier rows may already have been reconstructed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DecodeAvailable(Span<byte> data, PdfPredictorOptions options, CancellationToken cancellationToken) =>
        DecodeAvailable(data, options, PdfPredictorRecovery.None, cancellationToken);

    /// <summary>Reconstructs the available bytes in place with the requested PDF recovery rules.</summary>
    /// <param name="data">The decompressed predicted bytes, which are overwritten.</param>
    /// <param name="options">The PDF predictor and sample layout.</param>
    /// <param name="recovery">How to treat unknown PNG tags and packed TIFF padding.</param>
    /// <param name="cancellationToken">Cancels row reconstruction.</param>
    /// <returns>The decoded prefix length, excluding PNG tags.</returns>
    /// <exception cref="InvalidDataException">An invalid PNG tag was encountered and recovery does not allow it.</exception>
    public static int DecodeAvailable(Span<byte> data, PdfPredictorOptions options, PdfPredictorRecovery recovery, CancellationToken cancellationToken)
    {
        const PdfPredictorRecovery AllRules = PdfPredictorRecovery.TreatUnknownPngFiltersAsNone | PdfPredictorRecovery.IncludePackedTiffPadding;
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)recovery, (uint)AllRules, nameof(recovery));
        var layout = PdfPredictorLayout.Create(options);
        return DecodeRows(data, layout, options, data.Length % layout.EncodedRowBytes, recovery, cancellationToken);
    }

    /// <summary>Routes validated inputs to the matching row decoder.</summary>
    /// <param name="data">The decompressed predicted bytes.</param>
    /// <param name="layout">The validated lengths and strides.</param>
    /// <param name="options">The PDF predictor and sample layout.</param>
    /// <param name="tailBytes">The length of the incomplete last row, including any tag.</param>
    /// <param name="recovery">The rules for unreadable tags and packed padding.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The decoded prefix length.</returns>
    private static int DecodeRows(Span<byte> data, PdfPredictorLayout layout, PdfPredictorOptions options, int tailBytes, PdfPredictorRecovery recovery, CancellationToken cancellationToken) =>
        options.Predictor switch
        {
            PdfImagePredictor.None => data.Length,
            PdfImagePredictor.TiffHorizontal => PdfTiffPrediction.Decode(data, layout, options, tailBytes, (recovery & PdfPredictorRecovery.IncludePackedTiffPadding) != 0, cancellationToken),
            _ => DecodePng(data, layout, tailBytes, (recovery & PdfPredictorRecovery.TreatUnknownPngFiltersAsNone) != 0, cancellationToken),
        };

    /// <summary>Reconstructs and compacts tagged rows without a separate previous-row buffer.</summary>
    /// <param name="data">The decompressed rows.</param>
    /// <param name="layout">The validated lengths and byte strides.</param>
    /// <param name="tailBytes">The length of the incomplete final tagged row.</param>
    /// <param name="allowUnknownFilters">Whether unknown tags mark unfiltered bytes.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The total length of reconstructed rows.</returns>
    private static int DecodePng(Span<byte> data, PdfPredictorLayout layout, int tailBytes, bool allowUnknownFilters, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> above = [];
        var written = 0;
        var completeBytes = data.Length - tailBytes;
        for (var source = 0; source < completeBytes; source += layout.EncodedRowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = data.Slice(written, layout.RowBytes);
            var tagged = data.Slice(source, layout.EncodedRowBytes);
            PdfPngRowDecoder.Decode(tagged, row, above, layout.PixelBytes, allowUnknownFilters, cancellationToken);
            above = row;
            written += row.Length;
        }

        if (tailBytes == 0)
        {
            return written;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var length = tailBytes - 1;
        var previous = above.IsEmpty ? above : above[..length];
        PdfPngRowDecoder.Decode(data[completeBytes..], data.Slice(written, length), previous, layout.PixelBytes, allowUnknownFilters, cancellationToken);
        return written + length;
    }

    /// <summary>Counts the bytes for an integral number of rows.</summary>
    /// <param name="sampleBytes">The number of bytes of original samples.</param>
    /// <param name="layout">The validated sizes before and after prediction.</param>
    /// <returns>The number of bytes after prediction.</returns>
    private static int GetEncodedLength(int sampleBytes, PdfPredictorLayout layout)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sampleBytes);
        var rows = Math.DivRem(sampleBytes, layout.RowBytes, out var remainder);
        ArgumentOutOfRangeException.ThrowIfNotEqual(remainder, 0, nameof(sampleBytes));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, int.MaxValue / layout.EncodedRowBytes, nameof(sampleBytes));
        return rows * layout.EncodedRowBytes;
    }
}
