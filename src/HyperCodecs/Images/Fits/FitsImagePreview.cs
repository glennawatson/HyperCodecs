// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Netpbm;

namespace HyperCodecs.Images.Fits;

/// <summary>Projects FITS physical sample values into a linear grayscale RGBA8 preview.</summary>
internal static class FitsImagePreview
{
    /// <summary>The factor used for rounding and to halve an overflowing interval.</summary>
    private const double Half = 0.5;

    /// <summary>The byte index of blue in a pixel.</summary>
    private const int Blue = 2;

    /// <summary>Renders the selected uncompressed image plane.</summary>
    /// <param name="source">The exact FITS pixel data.</param>
    /// <param name="destination">The exact packed RGBA8 output span.</param>
    /// <param name="information">The sample type and calibration.</param>
    /// <param name="window">The optional display window in physical units.</param>
    /// <param name="cancellationToken">Cancels preview rendering.</param>
    internal static void Render(ReadOnlySpan<byte> source, Span<byte> destination, in FitsImageInformation information, FitsPreviewWindow? window, CancellationToken cancellationToken)
    {
        if (window is null && information.SampleType == FitsSampleType.UnsignedByte && information.Scaling == FitsScaling.Identity)
        {
            ExpandBytes(source, destination, cancellationToken);
            return;
        }

        var display = window ?? FindWindow(source, information, cancellationToken);
        var width = FitsSampleStorage.Width(information.SampleType);
        Span<double> values = stackalloc double[FitsPhysicalSamples.BatchSamples];
        while (!source.IsEmpty)
        {
            var count = Math.Min(source.Length / width, values.Length);
            var bytes = count * width;
            var redGreenBlueAlphaBytes = count * ImageSize.PixelBytes;
            FitsPhysicalSamples.Read(source[..bytes], values[..count], information, cancellationToken);
            Paint(values[..count], destination[..redGreenBlueAlphaBytes], display);
            source = source[bytes..];
            destination = destination[redGreenBlueAlphaBytes..];
        }
    }

    /// <summary>Expands unscaled byte values directly, without an extrema pass.</summary>
    /// <param name="source">The exact raster of one-byte samples.</param>
    /// <param name="destination">The exact packed RGBA8 output span.</param>
    /// <param name="cancellationToken">Cancels processing between batches.</param>
    private static void ExpandBytes(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        const int BatchSamples = 4096;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(source.Length, BatchSamples);
            var redGreenBlueAlphaBytes = count * ImageSize.PixelBytes;
            NetpbmByteRaster.ExpandGray(source[..count], destination[..redGreenBlueAlphaBytes], Vector128.IsHardwareAccelerated);
            source = source[count..];
            destination = destination[redGreenBlueAlphaBytes..];
        }
    }

    /// <summary>Finds the smallest and largest finite physical values.</summary>
    /// <param name="source">The exact FITS raster.</param>
    /// <param name="information">The sample type and calibration.</param>
    /// <param name="cancellationToken">Cancels the extrema pass.</param>
    /// <returns>The finite bounds, or a zero-width interval if there are none.</returns>
    private static FitsPreviewWindow FindWindow(ReadOnlySpan<byte> source, in FitsImageInformation information, CancellationToken cancellationToken)
    {
        if (information.Scaling == FitsScaling.Identity && information.SampleType is FitsSampleType.Int16 or FitsSampleType.Int32 or FitsSampleType.Int64)
        {
            return FitsIntegerPreviewBounds.Find(source, information.SampleType, cancellationToken);
        }

        var width = FitsSampleStorage.Width(information.SampleType);
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        Span<double> values = stackalloc double[FitsPhysicalSamples.BatchSamples];
        while (!source.IsEmpty)
        {
            var count = Math.Min(source.Length / width, values.Length);
            var bytes = count * width;
            var physical = values[..count];
            FitsPhysicalSamples.Read(source[..bytes], physical, information, cancellationToken);
            foreach (var sample in physical)
            {
                if (!double.IsFinite(sample))
                {
                    continue;
                }

                minimum = Math.Min(minimum, sample);
                maximum = Math.Max(maximum, sample);
            }

            source = source[bytes..];
        }

        return minimum <= maximum ? new(minimum, maximum) : new(0, 0);
    }

    /// <summary>Maps a bounded batch of physical values to four-byte pixels.</summary>
    /// <param name="values">The calibrated sample values.</param>
    /// <param name="redGreenBlueAlpha">The exact output span.</param>
    /// <param name="window">The black and white calibration points.</param>
    private static void Paint(ReadOnlySpan<double> values, Span<byte> redGreenBlueAlpha, FitsPreviewWindow window)
    {
        // Halving an overflowing range keeps the original distances in the same ratio.
        var factor = double.IsPositiveInfinity(window.White - window.Black) ? Half : 1;
        var low = window.Black * factor;
        var width = (window.White * factor) - low;

        foreach (var value in values)
        {
            var finite = double.IsFinite(value);
            var gray = finite ? Quantize((value * factor) - low, width) : (byte)0;
            redGreenBlueAlpha[0] = gray;
            redGreenBlueAlpha[1] = gray;
            redGreenBlueAlpha[Blue] = gray;
            redGreenBlueAlpha[ImageSize.PixelBytes - 1] = finite ? byte.MaxValue : (byte)0;
            redGreenBlueAlpha = redGreenBlueAlpha[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Clamps and rounds a displacement within the display interval.</summary>
    /// <param name="value">The distance from the low end.</param>
    /// <param name="width">The interval length.</param>
    /// <returns>The grayscale byte.</returns>
    private static byte Quantize(double value, double width)
    {
        if (width <= 0 || value <= 0)
        {
            return 0;
        }

        return value >= width ? byte.MaxValue : (byte)(((value / width) * byte.MaxValue) + Half);
    }
}
