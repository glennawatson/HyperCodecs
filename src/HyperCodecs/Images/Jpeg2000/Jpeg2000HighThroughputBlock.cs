// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes an high throughput set into its tile plane and restores coefficient precision as in T.814 7.6.</summary>
internal static class Jpeg2000HighThroughputBlock
{
    /// <summary>The deepest coded magnitude whose tagged and doubled value still fits a signed 64-bit coefficient.</summary>
    internal const int MaximumWideBitPlanes = 60;

    /// <summary>The maximum depth supported by the current high throughput coefficient path.</summary>
    private const int MaximumBitPlanes = 22;

    /// <summary>The cleanup depth that leaves enough room for the signed refinement tags.</summary>
    private const int MaximumRegionCleanupDepth = 28;

    /// <summary>Decodes the cleanup segment and optional refinements directly into the existing tile plane.</summary>
    /// <param name="segments">The packet contributions in codeword order.</param>
    /// <param name="packet">The included passes and number of remaining bit planes.</param>
    /// <param name="band">The block bounds and subband's quantization.</param>
    /// <param name="destination">The backing coefficient plane.</param>
    /// <param name="planeWidth">The row stride in the backing plane.</param>
    /// <param name="style">Whether propagation uses stripe-causal context.</param>
    /// <param name="token">Cancels block decoding.</param>
    /// <exception cref="InvalidDataException">The cleanup segment is absent or the pass count is invalid for this set.</exception>
    /// <exception cref="NotSupportedException">The high throughput block requires more coefficient bits than supported.</exception>
    internal static void Decode(
        scoped ref Jpeg2000BlockSegments segments,
        Jpeg2000Packet packet,
        in Jpeg2000TileBand band,
        scoped Span<int> destination,
        int planeWidth,
        Jpeg2000BlockStyle style,
        CancellationToken token)
    {
        var precision = band.Quantization;
        if (precision.BitPlanes > MaximumBitPlanes)
        {
            throw new NotSupportedException("JPEG 2000 HT block requires deeper coefficients.");
        }

        var firstPass = segments.NextPass;
        if (firstPass < 0)
        {
            return;
        }

        var plane = packet.BitPlanes - 1 - (firstPass / Jpeg2000HighThroughputCoding.PassesPerSet);
        var cleanupDepth = precision.CodedBitPlanes - plane;
        if (cleanupDepth > MaximumRegionCleanupDepth)
        {
            throw new NotSupportedException("JPEG 2000 HT cleanup requires deeper magnitudes.");
        }

        var block = new Jpeg2000HighThroughputRectangle<int>(destination[((band.Top * planeWidth) + band.Left)..], band.Width, band.Height, planeWidth);
        Jpeg2000HighThroughputCleanup.Decode(segments.Read(firstPass), block, cleanupDepth, token);
        var refinement = segments.Read(firstPass + 1);
        if (refinement.IsEmpty)
        {
            if (precision.RegionShift == 0)
            {
                RestoreCleanup(block, plane, precision.Scale, token);
            }
            else
            {
                Jpeg2000HighThroughputRegion.Restore(block, precision, plane, refined: false, token);
            }

            return;
        }

        var passes = packet.Passes - firstPass;
        if (plane < 1 || passes <= 1)
        {
            throw new InvalidDataException("JPEG 2000 HT refinement has no available bit-plane.");
        }

        ShiftRows(block, Jpeg2000HighThroughputRefinement.TagBits, token);
        Jpeg2000HighThroughputRefinement.Decode(block, refinement, (style & Jpeg2000BlockStyle.VerticalCausal) != 0, passes >= Jpeg2000HighThroughputCoding.PassesPerSet, token);
        if (precision.RegionShift == 0)
        {
            RestoreRefined(block, plane, precision.Scale, token);
        }
        else
        {
            Jpeg2000HighThroughputRegion.Restore(block, precision, plane, refined: true, token);
        }
    }

    /// <summary>Decodes an high throughput set into a 64-bit coefficient plane for components deeper than the 32-bit path.</summary>
    /// <param name="segments">The packet contributions in codeword order.</param>
    /// <param name="packet">The included passes and number of remaining bit planes.</param>
    /// <param name="band">The block bounds and subband's quantization.</param>
    /// <param name="destination">The backing 64-bit integer or binary64 coefficient plane.</param>
    /// <param name="planeWidth">The row stride in the backing plane.</param>
    /// <param name="style">Whether propagation uses stripe-causal context.</param>
    /// <param name="token">Cancels block decoding.</param>
    /// <exception cref="InvalidDataException">The pass count is invalid for this set.</exception>
    /// <exception cref="NotSupportedException">The subband needs more than the 64-bit workspace holds.</exception>
    internal static void DecodeWide(
        scoped ref Jpeg2000BlockSegments segments,
        Jpeg2000Packet packet,
        in Jpeg2000TileBand band,
        scoped Span<long> destination,
        int planeWidth,
        Jpeg2000BlockStyle style,
        CancellationToken token)
    {
        var precision = band.Quantization;
        if (precision.CodedBitPlanes > MaximumWideBitPlanes)
        {
            throw new NotSupportedException("JPEG 2000 HT block requires more than 64-bit coefficients.");
        }

        var firstPass = segments.NextPass;
        if (firstPass < 0)
        {
            return;
        }

        var plane = packet.BitPlanes - 1 - (firstPass / Jpeg2000HighThroughputCoding.PassesPerSet);
        if (plane < 0)
        {
            throw new InvalidDataException("JPEG 2000 HT set lies below the coded bit-planes.");
        }

        var block = new Jpeg2000HighThroughputRectangle<long>(destination[((band.Top * planeWidth) + band.Left)..], band.Width, band.Height, planeWidth);
        Jpeg2000HighThroughputCleanup.Decode(segments.Read(firstPass), block, precision.CodedBitPlanes - plane, token);
        var refinement = segments.Read(firstPass + 1);
        var refined = !refinement.IsEmpty;
        if (refined)
        {
            if (plane < 1 || packet.Passes - firstPass <= 1)
            {
                throw new InvalidDataException("JPEG 2000 HT refinement has no available bit-plane.");
            }

            ShiftRows(block, Jpeg2000HighThroughputRefinement.TagBits, token);
            Jpeg2000HighThroughputRefinement.Decode(block, refinement, (style & Jpeg2000BlockStyle.VerticalCausal) != 0, packet.Passes - firstPass >= Jpeg2000HighThroughputCoding.PassesPerSet, token);
        }

        Jpeg2000HighThroughputWideRestore.Restore(block, precision, new(plane, refined), token);
    }

    /// <summary>Applies the unrefined coefficient shift and optional irreversible quantizer.</summary>
    /// <param name="block">The untagged cleanup coefficients.</param>
    /// <param name="plane">The absolute cleanup bit position.</param>
    /// <param name="scale">The irreversible quantization step, or zero for reversible coding.</param>
    /// <param name="token">Cancels reconstruction.</param>
    private static void RestoreCleanup(Jpeg2000HighThroughputRectangle<int> block, int plane, float scale, CancellationToken token)
    {
        if (plane != 0)
        {
            ShiftRows(block, plane, token);
        }

        if (scale == 0)
        {
            return;
        }

        var step = Jpeg2000QuantizationReconstruction.AtPlane(plane, false, scale);
        for (var y = 0; y < block.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = block.GetRow(y);
            Jpeg2000Quantization.ReconstructRow(row, MemoryMarshal.Cast<int, float>(row), step);
        }
    }

    /// <summary>Moves all coefficients to the declared bit-plane or reserves low tag bits.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The current code-block's signed coefficient rectangle.</param>
    /// <param name="shift">The number of low bits to insert.</param>
    /// <param name="token">Cancels reconstructing the block.</param>
    private static void ShiftRows<T>(Jpeg2000HighThroughputRectangle<T> block, int shift, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var y = 0; y < block.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = block.GetRow(y);
            var x = 0;
            if (Vector128.IsHardwareAccelerated)
            {
                for (; x <= row.Length - Vector128<T>.Count; x += Vector128<T>.Count)
                {
                    (Vector128.LoadUnsafe(ref row[x]) << shift).StoreUnsafe(ref row[x]);
                }
            }

            for (; x < row.Length; x++)
            {
                row[x] <<= shift;
            }
        }
    }

    /// <summary>Restores coefficients with the precision selected for each sample by SigProp and MagRef.</summary>
    /// <param name="block">The signed coefficients with two low tag bits.</param>
    /// <param name="plane">The bit position represented by the cleanup pass.</param>
    /// <param name="scale">The irreversible quantization step or zero.</param>
    /// <param name="token">Cancels reconstruction.</param>
    private static void RestoreRefined(Jpeg2000HighThroughputRectangle<int> block, int plane, float scale, CancellationToken token)
    {
        const float Half = 0.5F;
        for (var y = 0; y < block.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = block.GetRow(y);
            for (var x = 0; x < row.Length; x++)
            {
                var signed = row[x];
                var raw = Math.Abs(signed);
                var magnitude = ((raw >> Jpeg2000HighThroughputRefinement.TagBits) << plane) | (((raw >> 1) & 1) << (plane - 1));
                var value = signed < 0 ? -magnitude : magnitude;
                row[x] = scale == 0 || value == 0 ? value : RestoreIrreversible(value, plane - (raw & 1), scale * Half);
            }
        }
    }

    /// <summary>Applies the quantizer from T.800 E-6 at the midpoint of the available coefficient interval.</summary>
    /// <param name="value">The signed quantized coefficient.</param>
    /// <param name="plane">The last decoded bit position for this coefficient.</param>
    /// <param name="halfScale">Half of the subband quantization step.</param>
    /// <returns>The binary single-precision representation used by the inverse transform.</returns>
    private static int RestoreIrreversible(int value, int plane, float halfScale)
    {
        var midpoint = 1 << plane;
        return BitConverter.SingleToInt32Bits(((value + value) + (value < 0 ? -midpoint : midpoint)) * halfScale);
    }
}
