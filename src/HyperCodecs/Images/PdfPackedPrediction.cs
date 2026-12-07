// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Applies modular TIFF differences to high-bit-first samples that share a byte.</summary>
internal static class PdfPackedPrediction
{
    /// <summary>Filters or restores the components after the first pixel.</summary>
    /// <param name="row">The original samples, or the same backing span as <paramref name="target"/> when decoding.</param>
    /// <param name="target">The row with its first pixel and padding bits already initialized.</param>
    /// <param name="samples">The number of samples to transform.</param>
    /// <param name="options">The layout of the packed components.</param>
    /// <param name="decode">Whether to restore samples rather than storing differences.</param>
    /// <param name="cancellationToken">Cancels between sample batches.</param>
    internal static void Transform(ReadOnlySpan<byte> row, Span<byte> target, long samples, PdfPredictorOptions options, bool decode, CancellationToken cancellationToken)
    {
        var bits = options.BitsPerComponent;
        if (bits == PdfNibblePrediction.NibbleBits && options.Colors == 1)
        {
            PdfNibblePrediction.Transform(row, target, (int)(samples / PdfNibblePrediction.SamplesPerByte), decode, cancellationToken);
            return;
        }

        var mask = (1 << bits) - 1;
        var pixelBits = (long)options.Colors * bits;
        var limit = samples * bits;
        var chunkBits = PdfPredictorLayout.RecoveryChunkBytes * bits;
        for (var start = pixelBits; start < limit; start += chunkBits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Math.Min(start + chunkBits, limit);
            for (var offset = start; offset < end; offset += bits)
            {
                var index = (int)(offset / PdfPredictorLayout.ByteBits);
                var shift = Shift(offset, bits);
                var left = offset - pixelBits;
                var prediction = (row[(int)(left / PdfPredictorLayout.ByteBits)] >> Shift(left, bits)) & mask;
                var current = row[index] >> shift;
                var value = decode ? current + prediction : current - prediction;
                target[index] = (byte)((target[index] & ~(mask << shift)) | ((value & mask) << shift));
            }
        }
    }

    /// <summary>Calculates the low bit of a sample within its byte.</summary>
    /// <param name="offset">The sample's bit offset in the row.</param>
    /// <param name="bits">The width of the packed sample.</param>
    /// <returns>The shift from the least significant bit.</returns>
    private static int Shift(long offset, int bits) => PdfPredictorLayout.ByteBits - bits - (int)(offset % PdfPredictorLayout.ByteBits);
}
