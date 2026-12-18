// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Fits;

/// <summary>Maps each two-by-two group to the quadrant mask used by HCOMPRESS bitplanes.</summary>
internal static class FitsHCompressMasks
{
    /// <summary>The width of an occupancy mask on the wire.</summary>
    internal const int Bits = 4;

    /// <summary>The top-left test in raster order.</summary>
    internal const byte UpperLeft = 0x8;

    /// <summary>The top-right test in raster order.</summary>
    internal const byte UpperRight = 0x4;

    /// <summary>The bottom-left test in raster order.</summary>
    internal const byte LowerLeft = 0x2;

    /// <summary>The bottom-right test in raster order.</summary>
    internal const byte LowerRight = 1;

    /// <summary>Packs one coefficient bitplane into raster-ordered two-by-two groups.</summary>
    /// <param name="coefficients">The unsigned coefficient magnitudes.</param>
    /// <param name="area">The active quadrant.</param>
    /// <param name="bit">The coefficient bit to test.</param>
    /// <param name="masks">The packed leaf grid.</param>
    /// <param name="token">Cancels between group rows.</param>
    internal static void Pack(ReadOnlySpan<long> coefficients, FitsHCompressQuadrant area, int bit, Span<byte> masks, CancellationToken token)
    {
        var nibbles = FitsHCompressGeometry.Half(area.Width);
        for (var y = 0; y < area.Height; y += sizeof(short))
        {
            token.ThrowIfCancellationRequested();
            var row = area.Offset + (y * area.Stride);
            var upper = coefficients.Slice(row, area.Width);
            var lower = y + 1 < area.Height ? coefficients.Slice(row + area.Stride, area.Width) : [];
            PackRow(upper, lower, masks[..nibbles], bit, Vector256.IsHardwareAccelerated);
            masks = masks[nibbles..];
        }
    }

    /// <summary>Expands one plane into the corresponding bits of a coefficient quadrant.</summary>
    /// <param name="masks">The packed leaf mask grid.</param>
    /// <param name="coefficients">The partially reconstructed magnitudes.</param>
    /// <param name="area">The active quadrant.</param>
    /// <param name="bit">The destination bit in each coefficient.</param>
    /// <param name="token">Cancels between group rows.</param>
    internal static void Apply(ReadOnlySpan<byte> masks, Span<long> coefficients, FitsHCompressQuadrant area, int bit, CancellationToken token)
    {
        var nibbles = FitsHCompressGeometry.Half(area.Width);
        for (var y = 0; y < area.Height; y += sizeof(short))
        {
            token.ThrowIfCancellationRequested();
            var row = area.Offset + (y * area.Stride);
            var upper = coefficients.Slice(row, area.Width);
            var lower = y + 1 < area.Height ? coefficients.Slice(row + area.Stride, area.Width) : [];
            ApplyRow(masks[..nibbles], upper, lower, bit, Vector256.IsHardwareAccelerated);
            masks = masks[nibbles..];
        }
    }

    /// <summary>Packs one coefficient row pair, including clipped edge groups.</summary>
    /// <param name="upper">The upper coefficient row.</param>
    /// <param name="lower">The lower row, or empty at the bottom.</param>
    /// <param name="masks">The result group row.</param>
    /// <param name="bit">The coefficient bit to test.</param>
    /// <param name="vectorize">Whether to use 256-bit vectors for the leading columns.</param>
    internal static void PackRow(ReadOnlySpan<long> upper, ReadOnlySpan<long> lower, Span<byte> masks, int bit, bool vectorize)
    {
        const int UpperLeftShift = 3;
        const int UpperRightShift = 2;
        var pairs = upper.Length / sizeof(short);
        var column = vectorize ? FitsHCompressMaskVectors.Pack(upper, lower, masks, bit) : 0;
        for (var group = column >> 1; group < pairs; group++)
        {
            var top = (((upper[column] >> bit) & 1) << UpperLeftShift) | (((upper[column + 1] >> bit) & 1) << UpperRightShift);
            var bottom = lower.IsEmpty ? 0 : ((((lower[column] >> bit) & 1) << 1) | ((lower[column + 1] >> bit) & 1));
            masks[group] = (byte)(top | bottom);
            column += sizeof(short);
        }

        if (pairs < masks.Length)
        {
            var top = ((upper[column] >> bit) & 1) << UpperLeftShift;
            var bottom = lower.IsEmpty ? 0 : ((lower[column] >> bit) & 1) << 1;
            masks[pairs] = (byte)(top | bottom);
        }
    }

    /// <summary>Applies one data row that covers one or two coefficient rows.</summary>
    /// <param name="masks">The group row.</param>
    /// <param name="upper">The upper coefficient row.</param>
    /// <param name="lower">The lower row, or empty at the bottom.</param>
    /// <param name="bit">The destination bit.</param>
    /// <param name="vectorize">Whether to use 256-bit vectors for the leading columns.</param>
    internal static void ApplyRow(ReadOnlySpan<byte> masks, Span<long> upper, Span<long> lower, int bit, bool vectorize)
    {
        const int UpperLeftShift = 3;
        const int UpperRightShift = 2;
        var pairs = upper.Length / sizeof(short);
        var column = vectorize ? FitsHCompressMaskVectors.Apply(masks, upper, lower, bit) : 0;
        for (var group = column >> 1; group < pairs; group++)
        {
            var mask = masks[group];
            upper[column] |= (long)((mask >> UpperLeftShift) & 1) << bit;
            upper[column + 1] |= (long)((mask >> UpperRightShift) & 1) << bit;
            if (!lower.IsEmpty)
            {
                lower[column] |= (long)((mask >> 1) & 1) << bit;
                lower[column + 1] |= (long)(mask & 1) << bit;
            }

            column += sizeof(short);
        }

        if (pairs == masks.Length)
        {
            return;
        }

        var edge = masks[pairs];
        upper[column] |= (long)((edge >> UpperLeftShift) & 1) << bit;
        if (!lower.IsEmpty)
        {
            lower[column] |= (long)((edge >> 1) & 1) << bit;
        }
    }
}
