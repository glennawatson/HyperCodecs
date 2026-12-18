// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Reconstructs range-coded YCbCr planes without reducing their precision.</summary>
internal static class Ffv1WideDecoder
{
    /// <summary>Fills the portion of a high-precision plane belonging to one slice.</summary>
    /// <param name="reader">The slice's range decoder.</param>
    /// <param name="destination">The plane and rectangle being reconstructed.</param>
    /// <param name="quantizer">The selected gradient tables.</param>
    /// <param name="models">The reusable adaptive states.</param>
    /// <param name="zeros">An all-zero sample row.</param>
    /// <param name="samples">The sample precision and predictor rules.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="InvalidDataException">The slice ends inside a row.</exception>
    internal static void ReadPlane(
        ref Ffv1RangeReader reader,
        in Ffv1SliceDecoderRangePlane destination,
        Ffv1QuantizationSet quantizer,
        scoped Span<byte> models,
        scoped ReadOnlySpan<ushort> zeros,
        Ffv1WideSamples samples,
        CancellationToken cancellationToken)
    {
        var (_, pixels, stride, slice) = destination;
        var offset = (slice.Y * stride) + slice.X;
        var above = zeros[..slice.Width];
        var older = above;
        for (var row = 0; row < slice.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = pixels.AsSpan(offset, slice.Width);
            if (quantizer.ContextCount == 1)
            {
                ReadConstantContextRow(ref reader, target, above, older[0], ref models[0], samples);
            }
            else
            {
                ReadRow(ref reader, target, above, older, quantizer.Values, models, samples);
            }

            if (!reader.IsValid)
            {
                throw new InvalidDataException("An FFV1 slice ended inside a coded row.");
            }

            older = above;
            above = target;
            offset += stride;
        }
    }

    /// <summary>Decodes symbols and reconstructs one row under RFC 9043 §§3.1, 3.3 and 3.8.</summary>
    /// <param name="reader">The slice's range decoder.</param>
    /// <param name="target">The row to reconstruct.</param>
    /// <param name="above">The previous row in the slice or its zero border.</param>
    /// <param name="older">The row before that or the zero border.</param>
    /// <param name="quantizers">The selected gradient tables.</param>
    /// <param name="models">The reusable adaptive states.</param>
    /// <param name="samples">The sample precision and predictor rules.</param>
    private static void ReadRow(
        ref Ffv1RangeReader reader,
        scoped Span<ushort> target,
        scoped ReadOnlySpan<ushort> above,
        scoped ReadOnlySpan<ushort> older,
        int[] quantizers,
        scoped Span<byte> models,
        Ffv1WideSamples samples)
    {
        var left = (int)above[0];
        var diagonal = (int)older[0];
        var farLeft = 0;
        var mask = samples.Mask;
        var bias = samples.PredictorBias;
        var exponent = samples.Bits - 1;
        ref var contexts = ref MemoryMarshal.GetReference(models);
        for (var column = 0; column < target.Length; column++)
        {
            var top = above[column];
            var context = Ffv1Prediction.Context(quantizers, left, diagonal, top, above[Math.Min(column + 1, above.Length - 1)], farLeft, older[column]);
            var difference = reader.ReadWideDifference(ref Unsafe.Add(ref contexts, Math.Abs(context) * Ffv1RangeStates.SymbolContexts), exponent);
            var prediction = Ffv1WideSamples.Predict(left, top, diagonal, bias);
            var sample = (prediction + (context < 0 ? -difference : difference)) & mask;
            target[column] = (ushort)sample;
            farLeft = left;
            left = sample;
            diagonal = top;
        }
    }

    /// <summary>Reconstructs a row whose quantizer always selects the same group of states.</summary>
    /// <param name="reader">The slice's range decoder.</param>
    /// <param name="target">The row to reconstruct.</param>
    /// <param name="above">The previous row in the slice or its zero border.</param>
    /// <param name="diagonal">The shifted upper-left border sample.</param>
    /// <param name="model">The first of the 32 states for every symbol of this row.</param>
    /// <param name="samples">The sample precision and predictor rules.</param>
    private static void ReadConstantContextRow(
        ref Ffv1RangeReader reader,
        scoped Span<ushort> target,
        scoped ReadOnlySpan<ushort> above,
        int diagonal,
        scoped ref byte model,
        Ffv1WideSamples samples)
    {
        var left = (int)above[0];
        var mask = samples.Mask;
        var bias = samples.PredictorBias;
        var exponent = samples.Bits - 1;
        for (var column = 0; column < target.Length; column++)
        {
            if (left == diagonal)
            {
                // The median is the top sample until a nonzero symbol breaks the run.
                var start = column;
                while (column < target.Length && reader.ReadBit(ref model))
                {
                    column++;
                }

                above[start..column].CopyTo(target[start..]);
                if (column == target.Length)
                {
                    return;
                }

                left = (above[column] + reader.ReadWideNonzero(ref model, exponent)) & mask;
            }
            else
            {
                var predictor = Ffv1WideSamples.Predict(left, above[column], diagonal, bias);
                left = (predictor + reader.ReadWideDifference(ref model, exponent)) & mask;
            }

            target[column] = (ushort)left;
            diagonal = above[column];
        }
    }
}
