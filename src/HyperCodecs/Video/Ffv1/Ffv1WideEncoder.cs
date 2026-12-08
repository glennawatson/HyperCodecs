// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Writes range-coded YCbCr residuals from 9- to 16-bit samples.</summary>
internal static class Ffv1WideEncoder
{
    /// <summary>Rejects samples outside the declared precision before any frame bytes are written.</summary>
    /// <param name="planes">The high-precision input planes, empty for an 8-bit frame.</param>
    /// <param name="bits">The declared sample precision.</param>
    /// <exception cref="ArgumentOutOfRangeException">A sample exceeds the declared precision.</exception>
    internal static void ValidatePrecision(scoped Ffv1Planes<ushort> planes, int bits)
    {
        if (bits is <= VideoFrame.ByteSampleBits or Ffv1WideSamples.MaximumBits)
        {
            return;
        }

        var maximum = (ushort)new Ffv1WideSamples(bits).Mask;
        if (planes.Y.ContainsAnyExceptInRange((ushort)0, maximum)
            || planes.ChromaBlue.ContainsAnyExceptInRange((ushort)0, maximum)
            || planes.ChromaRed.ContainsAnyExceptInRange((ushort)0, maximum))
        {
            throw new ArgumentOutOfRangeException(nameof(planes), "A sample exceeds the declared FFV1 precision.");
        }
    }

    /// <summary>Writes the luma and chroma payload in the plane order defined by RFC 9043 §§3.6 and 4.7.</summary>
    /// <param name="coder">The writer after the slice header.</param>
    /// <param name="planes">The high-precision source planes.</param>
    /// <param name="format">The frame dimensions and sample precision.</param>
    /// <param name="slice">The sample rectangle.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void WriteContent(scoped ref Ffv1RangeWriter coder, scoped Ffv1Planes<ushort> planes, Ffv1Format format, Ffv1Slice slice, CancellationToken cancellationToken)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        var samples = new Ffv1WideSamples(format.BitsPerSample);
        states.Fill(Ffv1RangeStates.Initial);
        WritePlane(ref coder, states, planes.Y, format.Width, slice, samples, cancellationToken);
        if (format.PixelFormat != Ffv1PixelFormat.LumaChroma444)
        {
            return;
        }

        states.Fill(Ffv1RangeStates.Initial);
        WritePlane(ref coder, states, planes.ChromaBlue, format.Width, slice, samples, cancellationToken);
        WritePlane(ref coder, states, planes.ChromaRed, format.Width, slice, samples, cancellationToken);
    }

    /// <summary>Subtracts the neighbouring predictor, wrapping into the unsigned residual storage.</summary>
    /// <param name="current">The current row of the slice.</param>
    /// <param name="above">The preceding row of the same slice.</param>
    /// <param name="residuals">The wrapped differences.</param>
    /// <param name="bias">The bit to invert to use signed predictor ordering.</param>
    /// <param name="vectorize">Whether to form full vectors of residuals.</param>
    internal static void ComputeResiduals(ReadOnlySpan<ushort> current, ReadOnlySpan<ushort> above, Span<ushort> residuals, ushort bias, bool vectorize)
    {
        residuals[0] = (ushort)(current[0] - above[0]);
        var column = vectorize ? ComputeVectors(current, above, residuals, bias) : 1;
        for (; column < current.Length; column++)
        {
            var predictor = Ffv1WideSamples.Predict(current[column - 1], above[column], above[column - 1], bias);
            residuals[column] = (ushort)(current[column] - predictor);
        }
    }

    /// <summary>Writes modular differences for a single source plane.</summary>
    /// <param name="coder">The slice's range writer.</param>
    /// <param name="states">The group's adaptive probabilities.</param>
    /// <param name="plane">The complete component plane.</param>
    /// <param name="stride">The samples in a full row.</param>
    /// <param name="slice">The source rectangle.</param>
    /// <param name="samples">The sample precision and predictor rules.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WritePlane(
        scoped ref Ffv1RangeWriter coder,
        scoped Span<byte> states,
        scoped ReadOnlySpan<ushort> plane,
        int stride,
        Ffv1Slice slice,
        Ffv1WideSamples samples,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<ushort> scratch = stackalloc ushort[Ffv1SliceGrid.MaximumWideSliceEdge];
        var residuals = scratch[..slice.Width];
        var offset = (slice.Y * stride) + slice.X;
        var above = plane.Slice(offset, slice.Width);
        var mask = samples.Mask;
        var sign = (mask + 1) >> 1;
        var left = 0;
        foreach (var sample in above)
        {
            coder.WriteInteger(states, (((sample - left) & mask) ^ sign) - sign, signed: true);
            left = sample;
        }

        for (var row = 1; row < slice.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            offset += stride;
            var current = plane.Slice(offset, slice.Width);
            WriteRow(ref coder, states, current, above, residuals, samples);
            above = current;
        }
    }

    /// <summary>Bypasses prediction entirely when the current row repeats the preceding row.</summary>
    /// <param name="coder">The slice's range writer.</param>
    /// <param name="states">The group's adaptive probabilities.</param>
    /// <param name="current">The row to encode.</param>
    /// <param name="above">The previous slice row.</param>
    /// <param name="residuals">Reusable scratch for wrapped differences.</param>
    /// <param name="samples">The sample precision and predictor rules.</param>
    private static void WriteRow(
        scoped ref Ffv1RangeWriter coder,
        scoped Span<byte> states,
        scoped ReadOnlySpan<ushort> current,
        scoped ReadOnlySpan<ushort> above,
        scoped Span<ushort> residuals,
        Ffv1WideSamples samples)
    {
        if (current.SequenceEqual(above))
        {
            ref var zero = ref states[0];
            for (var column = 0; column < current.Length; column++)
            {
                coder.WriteBit(ref zero, true);
            }

            return;
        }

        var mask = samples.Mask;
        var sign = (mask + 1) >> 1;
        ComputeResiduals(current, above, residuals, samples.PredictorBias, Vector128.IsHardwareAccelerated);
        foreach (var residual in residuals)
        {
            coder.WriteInteger(states, ((residual & mask) ^ sign) - sign, signed: true);
        }
    }

    /// <summary>Forms the wrapped residuals for full vectors of nonborder samples.</summary>
    /// <param name="current">The current slice row.</param>
    /// <param name="above">The previous slice row.</param>
    /// <param name="residuals">The wrapped differences.</param>
    /// <param name="bias">The bit to invert to use signed predictor ordering.</param>
    /// <returns>The first sample not covered by a full vector.</returns>
    private static int ComputeVectors(ReadOnlySpan<ushort> current, ReadOnlySpan<ushort> above, Span<ushort> residuals, ushort bias)
    {
        var order = Vector128.Create(bias);
        var column = 1;
        for (; column <= current.Length - Vector128<ushort>.Count; column += Vector128<ushort>.Count)
        {
            var source = Vector128.Create(current[column..]);
            var left = Vector128.Create(current[(column - 1)..]) ^ order;
            var top = Vector128.Create(above[column..]) ^ order;
            var diagonal = Vector128.Create(above[(column - 1)..]) ^ order;
            var clamped = Vector128.Max(Vector128.Min(left, top), Vector128.Min(diagonal, Vector128.Max(left, top)));
            (source - ((left + top - clamped) ^ order)).CopyTo(residuals[column..]);
        }

        return column;
    }
}
