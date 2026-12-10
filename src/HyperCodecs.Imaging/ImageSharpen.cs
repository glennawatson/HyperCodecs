// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Sharpens premultiplied images in place with an unsharp mask: each pixel moves away from a Gaussian blur of itself by a chosen amount.
/// Working memory is a few rows from the shared pool.
/// </summary>
public static class ImageSharpen
{
    /// <summary>The largest amount accepted.</summary>
    private const float AmountLimit = 16;

    /// <summary>Sharpens a frame.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="deviation">The standard deviation of the blur, which sets the size of the detail sharpened.</param>
    /// <param name="amount">How far each pixel moves away from the blur: 0 changes nothing, 1 doubles the difference.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Unsharp(ImageFrame frame, float deviation, float amount, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Unsharp(frame.Pixels, frame.Layout, deviation, amount, cancellationToken);
    }

    /// <summary>Sharpens a premultiplied buffer, leaving row padding alone. Colours are kept no greater than alpha.</summary>
    /// <param name="pixels">The premultiplied pixels, changed in place.</param>
    /// <param name="layout">The buffer's dimensions and row pitch.</param>
    /// <param name="deviation">The standard deviation of the blur, from 0 to <see cref="ImageBlur.MaximumDeviation"/>.</param>
    /// <param name="amount">How far each pixel moves away from the blur, from 0 to 16.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the deviation or amount is out of range.</exception>
    public static void Unsharp(Span<byte> pixels, ImageBufferLayout layout, float deviation, float amount, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        ImageBlur.CheckDeviation(deviation);
        if (amount is not (>= 0 and <= AmountLimit))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "The amount must be from 0 to 16.");
        }

        if (deviation == 0 || amount == 0)
        {
            return;
        }

        var rowBytes = layout.Size.Width * FramePixel.Bytes;
        var blurred = ArrayPool<byte>.Shared.Rent(Math.Max(1, rowBytes));
        double[]? table = null;
        try
        {
            if (deviation >= GaussianBoxes.SmallestDeviation)
            {
                GaussianBoxPasses.Run(pixels, layout, new(GaussianBoxes.For(deviation), blurred.AsSpan(0, rowBytes), amount), cancellationToken);
                return;
            }

            table = ImageBlur.GaussianTable(deviation);
            Sharpen(pixels, layout, new(table.AsSpan(0, ImageBlur.TableLength(deviation)), blurred.AsSpan(0, rowBytes), amount), cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(blurred);
            if (table is not null)
            {
                ArrayPool<double>.Shared.Return(table);
            }
        }
    }

    /// <summary>Blurs each row into the working row, then moves the untouched original away from it and writes the result back.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="mask">The blur weights, the working row and the amount.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Sharpen(Span<byte> pixels, ImageBufferLayout layout, in SharpenMask mask, CancellationToken cancellationToken)
    {
        var (table, blurred, amount) = mask;
        var (width, height) = layout.Size;
        using var across = ResampleAxis.CreateCentred(width, table);
        using var down = ResampleAxis.CreateCentred(height, table);
        using var ring = ResampleRing.Rent(down.Taps, width * FramePixel.Bytes, width * FramePixel.Bytes);
        var axes = new ResampleAxes(across, down);
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var weights = ResamplePasses.Gather(pixels, layout, axes, ring, row);
            ResampleRows.Down(ring.Rows, ring.Offsets[..weights.Length], weights, blurred);
            SharpenRows.Apply(FrameLayout.Row(pixels, layout, row), blurred, amount);
        }
    }
}
