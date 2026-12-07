// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Video.H263;

/// <summary>Builds an Annex P reference picture from the previous decoded picture.</summary>
internal static class H263ReferenceResampler
{
    /// <summary>The motion-parameter scale from half-pixel units to 1/32-pixel units.</summary>
    private const int DisplacementScale = 16;

    /// <summary>The size-displacement scale from pixels to 1/32-pixel units.</summary>
    private const int ResizeScale = 32;

    /// <summary>The width shift that accounts for chroma and displacement scaling.</summary>
    private const int CoordinateScaleBits = 6;

    /// <summary>The fractional bits for a sixteenth-sample displacement.</summary>
    private const int SixteenthPixelBits = 4;

    /// <summary>Resamples all three planes and fills any new right or bottom padding as specified in Annex P.1.</summary>
    /// <param name="reference">The original decoded reference, including its coded padding.</param>
    /// <param name="referenceFormat">The original visible geometry.</param>
    /// <param name="target">The scratch picture that receives the resampled reference.</param>
    /// <param name="targetFormat">The new visible geometry.</param>
    /// <param name="warp">The explicit warp, or the default for an implicit resize.</param>
    /// <param name="roundingType">The current picture's RTYPE bit, used as RCRPR by Annex P.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Resample(
        VideoFrame reference,
        H263Format referenceFormat,
        VideoFrame target,
        H263Format targetFormat,
        in H263ReferenceWarp warp,
        bool roundingType,
        CancellationToken cancellationToken)
    {
        var interpolator = CreateInterpolator(referenceFormat, targetFormat, warp, roundingType);
        var isUnwarpedResize = warp == default;
        var luma = new H263WarpPlane(reference.Y, reference.Width, referenceFormat.Width, referenceFormat.Height);
        var targetLuma = new H263WarpPlane(target.Y, target.Width, targetFormat.Width, targetFormat.Height);
        var fill = FillColor(warp);
        Render(luma, targetLuma, interpolator, isUnwarpedResize, subsampled: false, fill?.Luma, cancellationToken);
        var referenceChromaWidth = referenceFormat.Width >> 1;
        var referenceChromaHeight = referenceFormat.Height >> 1;
        var targetChromaWidth = targetFormat.Width >> 1;
        var targetChromaHeight = targetFormat.Height >> 1;
        var blueDifference = new H263WarpPlane(reference.U, reference.ChromaWidth, referenceChromaWidth, referenceChromaHeight);
        var targetBlueDifference = new H263WarpPlane(target.U, target.ChromaWidth, targetChromaWidth, targetChromaHeight);
        Render(blueDifference, targetBlueDifference, interpolator, isUnwarpedResize, subsampled: true, fill?.BlueDifference, cancellationToken);
        var redDifference = new H263WarpPlane(reference.V, reference.ChromaWidth, referenceChromaWidth, referenceChromaHeight);
        var targetRedDifference = new H263WarpPlane(target.V, target.ChromaWidth, targetChromaWidth, targetChromaHeight);
        Render(redDifference, targetRedDifference, interpolator, isUnwarpedResize, subsampled: true, fill?.RedDifference, cancellationToken);
    }

    /// <summary>Combines the size change and signalled warp into the virtual corner displacements.</summary>
    /// <param name="reference">The original visible geometry.</param>
    /// <param name="target">The new visible geometry.</param>
    /// <param name="warp">The chosen reference warp.</param>
    /// <param name="roundingType">The current picture's RTYPE bit.</param>
    /// <returns>The interpolator used by all three planes.</returns>
    private static H263WarpInterpolator CreateInterpolator(H263Format reference, H263Format target, in H263ReferenceWarp warp, bool roundingType)
    {
        var grid = H263WarpGrid.Create(target);
        var horizontal = H263WarpAxis.Extrapolate(
            grid,
            warp.Translation.Horizontal * DisplacementScale,
            (warp.Across.Horizontal * DisplacementScale) + ((reference.Width - target.Width) * ResizeScale),
            warp.Down.Horizontal * DisplacementScale,
            warp.CrossTerm.Horizontal * DisplacementScale);
        var vertical = H263WarpAxis.Extrapolate(
            grid,
            warp.Translation.Vertical * DisplacementScale,
            warp.Across.Vertical * DisplacementScale,
            (warp.Down.Vertical * DisplacementScale) + ((reference.Height - target.Height) * ResizeScale),
            warp.CrossTerm.Vertical * DisplacementScale);
        var fractionBits = warp.Precision == H263WarpPrecision.HalfPixel ? 1 : SixteenthPixelBits;
        var rowShift = BitOperations.Log2((uint)grid.VirtualWidth) + CoordinateScaleBits - fractionBits;
        return new(grid, horizontal, vertical, fractionBits, rowShift, roundingType);
    }

    /// <summary>Gets the constant reference fill samples, or null for edge extension.</summary>
    /// <param name="warp">The chosen fill mode and color.</param>
    /// <returns>The constant samples or null for clipping.</returns>
    private static H263WarpColor? FillColor(in H263ReferenceWarp warp)
    {
        const byte NeutralChroma = 128;
        const byte GrayLuma = 128;
        const byte BlackLuma = 16;
        return warp.Fill switch
        {
            H263WarpFill.Gray => new(GrayLuma, NeutralChroma, NeutralChroma),
            H263WarpFill.Black => new(BlackLuma, NeutralChroma, NeutralChroma),
            H263WarpFill.Color => warp.FillColor,
            _ => null,
        };
    }

    /// <summary>Writes one plane using the Annex P.4.2 scanline accumulators.</summary>
    /// <param name="reference">The plane to resample.</param>
    /// <param name="target">The output plane including its coded padding.</param>
    /// <param name="interpolator">The corner and rounding parameters.</param>
    /// <param name="isUnwarpedResize">Whether the prediction uses default warp parameters.</param>
    /// <param name="subsampled">Whether this is a half-resolution chroma plane.</param>
    /// <param name="fill">The constant fill sample, or null to repeat the nearest border sample.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Render(
        in H263WarpPlane reference,
        in H263WarpPlane target,
        in H263WarpInterpolator interpolator,
        bool isUnwarpedResize,
        bool subsampled,
        byte? fill,
        CancellationToken cancellationToken)
    {
        if (isUnwarpedResize && H263FactorFourResampling.TryResize(reference, target, interpolator.RoundingType, cancellationToken))
        {
            PadBottom(target, fill, cancellationToken);
            return;
        }

        var area = target.Samples.AsSpan();
        for (var row = 0; row < target.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scanline = interpolator.Scanline(row, subsampled);
            var output = area.Slice(row * target.Stride, target.Stride);
            RenderRow(reference, interpolator, scanline, output[..target.Width], fill);
            output[target.Width..].Fill(fill ?? output[target.Width - 1]);
        }

        PadBottom(target, fill, cancellationToken);
    }

    /// <summary>Transforms the visible samples of one plane row.</summary>
    /// <param name="reference">The plane to sample.</param>
    /// <param name="interpolator">The fractional precision and rounding.</param>
    /// <param name="scanline">The initial coordinates and their per-pixel increments.</param>
    /// <param name="output">Receives the visible samples of the row.</param>
    /// <param name="fill">The constant fill sample, or null to repeat the nearest border sample.</param>
    private static void RenderRow(
        in H263WarpPlane reference,
        in H263WarpInterpolator interpolator,
        in H263WarpScanline scanline,
        Span<byte> output,
        byte? fill)
    {
        var horizontal = scanline.Horizontal;
        var vertical = scanline.Vertical;
        var fractionBits = interpolator.FractionBits;
        var factor = 1 << fractionBits;
        var rounding = interpolator.Rounding;
        for (var column = 0; column < output.Length; column++)
        {
            var horizontalPosition = (int)(horizontal >> interpolator.RowShift);
            var verticalPosition = (int)(vertical >> interpolator.RowShift);
            var position = new H263WarpSamplePosition(
                Left: horizontalPosition >> fractionBits,
                Top: verticalPosition >> fractionBits,
                RightWeight: horizontalPosition & (factor - 1),
                BottomWeight: verticalPosition & (factor - 1));
            var sum = Sample(reference, position, factor, fill) + rounding;
            output[column] = (byte)(sum >> (fractionBits << 1));
            horizontal += scanline.HorizontalStep;
            vertical += scanline.VerticalStep;
        }
    }

    /// <summary>Filters a two-by-two neighborhood, testing the entire interior neighborhood once.</summary>
    /// <param name="reference">The original reference plane.</param>
    /// <param name="position">The sample coordinates and fractional weights.</param>
    /// <param name="factor">The weight representing one full sample on each axis.</param>
    /// <param name="fill">The constant outside sample, or null for edge extension.</param>
    /// <returns>The weighted sample before rounding and division.</returns>
    private static int Sample(in H263WarpPlane reference, H263WarpSamplePosition position, int factor, byte? fill)
    {
        var (left, top, rightWeight, bottomWeight) = position;
        var leftWeight = factor - rightWeight;
        int upper;
        int lower;
        if ((uint)left < (uint)(reference.Width - 1) && (uint)top < (uint)(reference.Height - 1))
        {
            var upperStart = (top * reference.Stride) + left;
            var lowerStart = upperStart + reference.Stride;
            var samples = reference.Samples;
            upper = (leftWeight * samples[upperStart]) + (rightWeight * samples[upperStart + 1]);
            lower = (leftWeight * samples[lowerStart]) + (rightWeight * samples[lowerStart + 1]);
        }
        else
        {
            upper = (leftWeight * ReadSample(reference, left, top, fill)) + (rightWeight * ReadSample(reference, left + 1, top, fill));
            lower = (leftWeight * ReadSample(reference, left, top + 1, fill)) + (rightWeight * ReadSample(reference, left + 1, top + 1, fill));
        }

        return ((factor - bottomWeight) * upper) + (bottomWeight * lower);
    }

    /// <summary>Reads one tap, extending the visible reference only when the coordinates lie outside it.</summary>
    /// <param name="reference">The reference plane.</param>
    /// <param name="column">The requested integer column.</param>
    /// <param name="row">The requested integer row.</param>
    /// <param name="fill">The constant fill sample, or null to repeat the nearest border sample.</param>
    /// <returns>The requested or extrapolated sample.</returns>
    private static byte ReadSample(in H263WarpPlane reference, int column, int row, byte? fill)
    {
        if ((uint)column < (uint)reference.Width && (uint)row < (uint)reference.Height)
        {
            return reference.Samples[(row * reference.Stride) + column];
        }

        var clampedColumn = Math.Clamp(column, 0, reference.Width - 1);
        var clampedRow = Math.Clamp(row, 0, reference.Height - 1);
        return fill ?? reference.Samples[(clampedRow * reference.Stride) + clampedColumn];
    }

    /// <summary>Extends the resampled visible picture to its last coded row.</summary>
    /// <param name="target">The output plane whose visible rows have already been filled.</param>
    /// <param name="fill">The constant fill sample, or null to repeat the last row.</param>
    /// <param name="cancellationToken">Cancels between repeated rows.</param>
    private static void PadBottom(in H263WarpPlane target, byte? fill, CancellationToken cancellationToken)
    {
        var firstPadding = target.Height * target.Stride;
        var samples = target.Samples.AsSpan();
        if (fill is { } value)
        {
            samples[firstPadding..].Fill(value);
            return;
        }

        var lastRow = samples.Slice(firstPadding - target.Stride, target.Stride);
        for (var offset = firstPadding; offset < samples.Length; offset += target.Stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lastRow.CopyTo(samples[offset..]);
        }
    }
}
