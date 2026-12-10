// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Blurs premultiplied images in place, across each row and then down each column, as Filter Effects 9.14 describes for
/// <c>feGaussianBlur</c>. Near an edge only the pixels inside are weighed, so borders keep their brightness and opacity.
/// Working memory is a few rows from the shared pool.
/// </summary>
public static class ImageBlur
{
    /// <summary>The largest standard deviation accepted.</summary>
    private const float DeviationLimit = 256;

    /// <summary>How many standard deviations a Gaussian reaches before its weights are left out, as Filter Effects suggests.</summary>
    private const double GaussianReach = 3;

    /// <summary>Gets the largest standard deviation accepted, which keeps the weight table and working rows bounded.</summary>
    public static float MaximumDeviation => DeviationLimit;

    /// <summary>Blurs a frame with a Gaussian.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="deviation">The standard deviation in pixels. Zero changes nothing.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Gaussian(ImageFrame frame, float deviation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Gaussian(frame.Pixels, frame.Layout, deviation, cancellationToken);
    }

    /// <summary>Blurs a premultiplied buffer with a Gaussian, leaving row padding alone.</summary>
    /// <param name="pixels">The premultiplied pixels, changed in place.</param>
    /// <param name="layout">The buffer's dimensions and row pitch.</param>
    /// <param name="deviation">The standard deviation in pixels. Zero changes nothing.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the deviation is not from 0 to <see cref="MaximumDeviation"/>.</exception>
    public static void Gaussian(Span<byte> pixels, ImageBufferLayout layout, float deviation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        CheckDeviation(deviation);
        if (deviation == 0)
        {
            return;
        }

        var table = GaussianTable(deviation);
        try
        {
            Convolve(pixels, layout, table.AsSpan(0, TableLength(deviation)), cancellationToken);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(table);
        }
    }

    /// <summary>Blurs a frame by averaging each pixel with its neighbours.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="reach">How many pixels each side are averaged in. Zero changes nothing.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Box(ImageFrame frame, int reach, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Box(frame.Pixels, frame.Layout, reach, cancellationToken);
    }

    /// <summary>Blurs a premultiplied buffer by averaging each pixel with its neighbours, leaving row padding alone.</summary>
    /// <param name="pixels">The premultiplied pixels, changed in place.</param>
    /// <param name="layout">The buffer's dimensions and row pitch.</param>
    /// <param name="reach">How many pixels each side are averaged in. Zero changes nothing.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the reach is negative or above three times <see cref="MaximumDeviation"/>.</exception>
    public static void Box(Span<byte> pixels, ImageBufferLayout layout, int reach, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfNegative(reach);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(reach, (int)(DeviationLimit * GaussianReach));
        if (reach == 0)
        {
            return;
        }

        var length = reach + reach + 1;
        var table = ArrayPool<double>.Shared.Rent(length);
        try
        {
            table.AsSpan(0, length).Fill(1);
            Convolve(pixels, layout, table.AsSpan(0, length), cancellationToken);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(table);
        }
    }

    /// <summary>Throws unless a standard deviation can be used.</summary>
    /// <param name="deviation">The standard deviation.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is not a number from 0 to <see cref="MaximumDeviation"/>.</exception>
    internal static void CheckDeviation(float deviation)
    {
        if (deviation is not (>= 0 and <= DeviationLimit))
        {
            throw new ArgumentOutOfRangeException(nameof(deviation), deviation, "The standard deviation must be from 0 to 256.");
        }
    }

    /// <summary>Gets the length of a Gaussian table: three deviations each side, rounded up, and the centre.</summary>
    /// <param name="deviation">The standard deviation, above zero.</param>
    /// <returns>The table length, odd.</returns>
    internal static int TableLength(float deviation)
    {
        var reach = (int)Math.Ceiling(deviation * GaussianReach);
        return reach + reach + 1;
    }

    /// <summary>Rents and fills a Gaussian table, unnormalised.</summary>
    /// <param name="deviation">The standard deviation, above zero.</param>
    /// <returns>The pooled table, <see cref="TableLength"/> long, which the caller returns.</returns>
    internal static double[] GaussianTable(float deviation)
    {
        var length = TableLength(deviation);
        var reach = length >> 1;
        var table = ArrayPool<double>.Shared.Rent(length);
        var variance = (double)deviation * deviation;
        var scale = -1.0 / (variance + variance);
        for (var offset = -reach; offset <= reach; offset++)
        {
            table[offset + reach] = Math.Exp(offset * offset * scale);
        }

        return table;
    }

    /// <summary>Weighs every pixel with a centred table, across and then down, writing each result row back once its rows are gathered.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="table">The weights.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Convolve(Span<byte> pixels, ImageBufferLayout layout, ReadOnlySpan<double> table, CancellationToken cancellationToken)
    {
        var (width, height) = layout.Size;
        using var across = ResampleAxis.CreateCentred(width, table);
        using var down = ResampleAxis.CreateCentred(height, table);
        using var ring = ResampleRing.Rent(down.Taps, width * FramePixel.Bytes, width * FramePixel.Bytes);
        var axes = new ResampleAxes(across, down);
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var weights = ResamplePasses.Gather(pixels, layout, axes, ring, row);
            ResampleRows.Down(ring.Rows, ring.Offsets[..weights.Length], weights, FrameLayout.Row(pixels, layout, row));
        }
    }
}
