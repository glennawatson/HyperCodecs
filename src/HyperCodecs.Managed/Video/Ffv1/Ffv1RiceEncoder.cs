// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Writes FFV1 Golomb-Rice samples using the writer's single gradient context.</summary>
internal static class Ffv1RiceEncoder
{
    /// <summary>Writes a plane with the zero-context run and level codes in RFC 9043 §3.8.2.</summary>
    /// <param name="writer">The bit sink following the slice header.</param>
    /// <param name="plane">The full component plane.</param>
    /// <param name="stride">The number of samples in a full row.</param>
    /// <param name="slice">The slice's portion of that plane.</param>
    /// <param name="state">The scalar context, shared by Cb and Cr when present.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void WritePlane(
        scoped ref Ffv1RiceBitWriter writer,
        scoped ReadOnlySpan<byte> plane,
        int stride,
        Ffv1Slice slice,
        ref Ffv1RiceState state,
        CancellationToken cancellationToken)
    {
        Span<byte> scratch = stackalloc byte[Ffv1SliceGrid.MaximumSliceEdge];
        var residuals = scratch[..slice.Width];
        var offset = (slice.Y * stride) + slice.X;
        var previous = plane.Slice(offset, slice.Width);
        var index = 0;
        Ffv1Prediction.SubtractFirstRow(previous, residuals, Vector128.IsHardwareAccelerated);
        WriteRow(ref writer, residuals, ref index, ref state);
        for (var row = 1; row < slice.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            offset += stride;
            var current = plane.Slice(offset, slice.Width);
            if (current.SequenceEqual(previous))
            {
                WriteRun(ref writer, slice.Width, ref index, hasLevel: false);
                previous = current;
                continue;
            }

            Ffv1Prediction.Subtract(current, previous, residuals, Vector128.IsHardwareAccelerated);
            WriteRow(ref writer, residuals, ref index, ref state);
            previous = current;
        }
    }

    /// <summary>Writes the runs and optionally the biased level that terminates each run.</summary>
    /// <param name="writer">The slice's bit sink.</param>
    /// <param name="residuals">The already predicted differences in row order.</param>
    /// <param name="index">The plane's adaptive run index.</param>
    /// <param name="state">The current scalar context.</param>
    private static void WriteRow(scoped ref Ffv1RiceBitWriter writer, scoped ReadOnlySpan<byte> residuals, ref int index, ref Ffv1RiceState state)
    {
        while (!residuals.IsEmpty)
        {
            if (residuals[0] != 0)
            {
                // A 512-sample slice bounds the run prefix to 11 bits, so the prefix and level fit in one word.
                var prefix = 1 + Ffv1RiceModel.RunExponents[index];
                index = Math.Max(0, index - 1);
                WriteLevel(ref writer, (sbyte)residuals[0], prefix, ref state);
                residuals = residuals[1..];
                continue;
            }

            var run = residuals.IndexOfAnyExcept((byte)0);
            var hasLevel = run >= 0;
            WriteRun(ref writer, hasLevel ? run : residuals.Length, ref index, hasLevel);
            if (!hasLevel)
            {
                return;
            }

            WriteLevel(ref writer, (sbyte)residuals[run], 0, ref state);
            residuals = residuals[(run + 1)..];
        }
    }

    /// <summary>Writes the run decisions and optional remainder in §3.8.2.2.1.</summary>
    /// <param name="writer">The slice's bit sink.</param>
    /// <param name="length">The number of zero differences.</param>
    /// <param name="index">The adaptive run index.</param>
    /// <param name="hasLevel">Whether the run is followed by a residual in the same row.</param>
    private static void WriteRun(scoped ref Ffv1RiceBitWriter writer, int length, ref int index, bool hasLevel)
    {
        var exponent = Ffv1RiceModel.RunExponents[index];
        var step = 1 << exponent;
        while (length >= step)
        {
            writer.Write(1, 1);
            length -= step;
            index++;
            exponent = Ffv1RiceModel.RunExponents[index];
            step = 1 << exponent;
        }

        if (hasLevel)
        {
            writer.Write((uint)length, 1 + exponent);
            index = Math.Max(0, index - 1);
        }
        else if (length > 0)
        {
            writer.Write(1, 1);
        }
    }

    /// <summary>Writes a difference with the zero level removed and the context's predicted bias subtracted.</summary>
    /// <param name="writer">The slice's bit sink.</param>
    /// <param name="level">The signed nonzero level.</param>
    /// <param name="prefix">Any leading zero bits from a zero-length run.</param>
    /// <param name="state">The scalar context, advanced by this level.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteLevel(scoped ref Ffv1RiceBitWriter writer, int level, int prefix, ref Ffv1RiceState state)
    {
        var (error, drift, bias, count) = state;
        var difference = (sbyte)((level > 0 ? level - 1 : level) - bias);
        var order = Ffv1RiceModel.Order(error, count);
        var folded = Ffv1RiceModel.Fold(Ffv1RiceModel.ApplySign(difference, drift, count));
        var quotient = (int)(folded >> order);
        if (quotient >= Ffv1RiceModel.EscapePrefix)
        {
            writer.Write(folded - Ffv1RiceModel.EscapeOffset, prefix + Ffv1RiceModel.EscapePrefix + Ffv1RiceModel.SampleBits);
        }
        else
        {
            var stop = 1U << order;
            writer.Write(stop | (folded & (stop - 1)), prefix + quotient + 1 + order);
        }

        state = Ffv1RiceModel.Advance(error + Math.Abs((int)difference), drift + difference, bias, count);
    }
}
