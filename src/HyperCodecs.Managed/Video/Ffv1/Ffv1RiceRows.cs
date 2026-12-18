// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Reconstructs the Golomb-Rice planes in FFV1 slice order, RFC 9043 §§3.8.2 and 4.7.</summary>
internal static class Ffv1RiceRows
{
    /// <summary>The bit count in a whole byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Decodes one component; its run index does not carry over to the next component.</summary>
    /// <param name="bits">The Rice data after the arithmetic header.</param>
    /// <param name="destination">The plane and slice rectangle receiving samples.</param>
    /// <param name="quantizer">The plane's gradient context table.</param>
    /// <param name="models">The plane's retained scalar model states.</param>
    /// <param name="zeros">The top two padded predictor rows.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="InvalidDataException">A row runs past the end of the packet.</exception>
    internal static void ReadPlane(
        ref MostSignificantBitReader bits,
        in Ffv1SliceDecoderPlane destination,
        Ffv1QuantizationSet quantizer,
        scoped Span<Ffv1RiceState> models,
        scoped ReadOnlySpan<byte> zeros,
        CancellationToken cancellationToken)
    {
        var (pixels, stride, slice) = destination;
        var offset = (slice.Y * stride) + slice.X;
        var above = zeros[..slice.Width];
        var older = above;
        var runIndex = 0;
        for (var row = 0; row < slice.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = pixels.AsSpan(offset, slice.Width);
            ReadRow(ref bits, target, above, older, quantizer, models, ref runIndex);
            if (bits.IsOverrun)
            {
                throw new InvalidDataException("An FFV1 Golomb-Rice slice ended inside a coded row.");
            }

            older = above;
            above = target;
            offset += stride;
        }
    }

    /// <summary>Validates the byte alignment bits at the end of an FFV1 Rice slice.</summary>
    /// <param name="bits">The reader following the last coded sample.</param>
    /// <exception cref="InvalidDataException">The slice has missing or unexpected trailing data.</exception>
    internal static void CheckPadding(ref MostSignificantBitReader bits)
    {
        var count = bits.BitsLeft;
        if (count is < 0 or >= ByteBits || bits.Read((int)count) != 0)
        {
            throw new InvalidDataException("The FFV1 Golomb-Rice slice padding is invalid.");
        }
    }

    /// <summary>Decodes scalar levels and zero-difference runs at their context boundaries.</summary>
    /// <param name="bits">The slice's Rice reader.</param>
    /// <param name="target">The current row to fill.</param>
    /// <param name="above">The preceding row.</param>
    /// <param name="older">The row two rows above the current one.</param>
    /// <param name="quantizer">The gradient context tables.</param>
    /// <param name="models">The initialized states for the quantizer.</param>
    /// <param name="runIndex">The adaptive run index.</param>
    private static void ReadRow(
        ref MostSignificantBitReader bits,
        scoped Span<byte> target,
        scoped ReadOnlySpan<byte> above,
        scoped ReadOnlySpan<byte> older,
        Ffv1QuantizationSet quantizer,
        scoped Span<Ffv1RiceState> models,
        ref int runIndex)
    {
        for (var column = 0; column < target.Length; column++)
        {
            var context = GetContext(quantizer, target, above, older, column);
            var level = false;
            if (context == 0)
            {
                var (length, hasLevel) = Ffv1RiceDecoder.ReadRun(ref bits, target.Length - column, ref runIndex);
                ReconstructRun(target, above, column, length);
                column += length;
                if (!hasLevel)
                {
                    return;
                }

                context = GetContext(quantizer, target, above, older, column);
                level = true;
            }

            var difference = Ffv1RiceDecoder.ReadDifference(ref bits, ref models[Math.Abs(context)]);
            if (level && difference >= 0)
            {
                difference++;
            }

            var prediction = Predict(target, above, column);
            target[column] = (byte)(prediction + (context < 0 ? -difference : difference));
        }
    }

    /// <summary>Reconstructs a zero-difference run, then copies the top row when the predictor becomes identical to it.</summary>
    /// <param name="target">The row being decoded.</param>
    /// <param name="above">The previous row.</param>
    /// <param name="column">The first column of the run.</param>
    /// <param name="length">The decoded run length.</param>
    private static void ReconstructRun(Span<byte> target, ReadOnlySpan<byte> above, int column, int length)
    {
        if (column == 0)
        {
            above[..length].CopyTo(target);
            return;
        }

        var left = target[column - 1];
        var diagonal = above[column - 1];
        while (length > 0)
        {
            if (left == diagonal)
            {
                // Once left equals the upper-left sample, every following median prediction equals top.
                above.Slice(column, length).CopyTo(target[column..]);
                return;
            }

            var top = above[column];
            left = (byte)Ffv1Prediction.Median(left, top, diagonal);
            target[column] = left;
            diagonal = top;
            column++;
            length--;
        }
    }

    /// <summary>Computes a slice-local prediction with the shifted left border from §3.1.</summary>
    /// <param name="target">The row being decoded.</param>
    /// <param name="above">The preceding row.</param>
    /// <param name="column">The sample being predicted.</param>
    /// <returns>The predicted byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Predict(ReadOnlySpan<byte> target, ReadOnlySpan<byte> above, int column) =>
        column == 0 ? above[0] : Ffv1Prediction.Median(target[column - 1], above[column], above[column - 1]);

    /// <summary>Determines the quantized context for the current position, including both slice borders.</summary>
    /// <param name="quantizer">The gradient tables.</param>
    /// <param name="target">The partially reconstructed row.</param>
    /// <param name="above">The preceding row.</param>
    /// <param name="older">The second preceding row.</param>
    /// <param name="column">The current column.</param>
    /// <returns>The signed context.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetContext(Ffv1QuantizationSet quantizer, ReadOnlySpan<byte> target, ReadOnlySpan<byte> above, ReadOnlySpan<byte> older, int column)
    {
        const int Second = 2;
        if (quantizer.ContextCount == 1)
        {
            return 0;
        }

        var left = column == 0 ? above[0] : target[column - 1];
        var diagonal = column == 0 ? older[0] : above[column - 1];
        var farLeft = column switch { 0 => (byte)0, 1 => above[0], _ => target[column - Second] };
        var right = above[Math.Min(column + 1, above.Length - 1)];
        return Ffv1Prediction.Context(quantizer.Values, left, diagonal, above[column], right, farLeft, older[column]);
    }
}
