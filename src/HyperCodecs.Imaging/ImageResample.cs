// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Changes the size of premultiplied images with a chosen curve, weighing across each row and then down each column.
/// Working memory is a few rows from the shared pool, whatever the image size.
/// </summary>
public static class ImageResample
{
    /// <summary>Resamples a frame into a new frame.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="size">The result size.</param>
    /// <param name="kernel">The curve.</param>
    /// <param name="cancellationToken">Cancels between result rows.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    public static ImageFrame ToFrame(ImageFrame source, ImageSize size, ImageResampleKernel kernel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var result = ImageFrame.CreateUninitialized(size);
        try
        {
            Copy(source.Pixels, source.Layout, result.Pixels, result.Layout, kernel, cancellationToken);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>Resamples a premultiplied buffer into a caller's buffer, leaving the destination's row padding alone.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source dimensions and row pitch.</param>
    /// <param name="destination">The destination pixels. It must not overlap the source.</param>
    /// <param name="destinationLayout">The destination dimensions, which set the result size, and row pitch.</param>
    /// <param name="kernel">The curve.</param>
    /// <param name="cancellationToken">Cancels between result rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer, or the curve is unknown.</exception>
    /// <exception cref="ArgumentException">The buffers overlap.</exception>
    public static void Copy(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        ImageResampleKernel kernel,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Check(source, sourceLayout, destination, destinationLayout);
        _ = ResampleKernels.Radius(kernel);
        if (sourceLayout.Size == destinationLayout.Size)
        {
            CopyRows(source, sourceLayout, destination, destinationLayout, cancellationToken);
            return;
        }

        // A one-off resize keeps its weights in pooled arrays held by stack values, so unlike a reusable plan it allocates nothing.
        using var across = ResampleAxis.Create(sourceLayout.Size.Width, destinationLayout.Size.Width, kernel);
        using var down = ResampleAxis.Create(sourceLayout.Size.Height, destinationLayout.Size.Height, kernel);
        Run(source, sourceLayout, destination, destinationLayout, new(across, down), cancellationToken);
    }

    /// <summary>Resamples a premultiplied buffer into a caller's buffer with weights worked out beforehand.</summary>
    /// <param name="source">The source pixels, the size of the plan's source.</param>
    /// <param name="sourceLayout">The source dimensions and row pitch.</param>
    /// <param name="destination">The destination pixels, the size of the plan's result. It must not overlap the source.</param>
    /// <param name="destinationLayout">The destination dimensions and row pitch.</param>
    /// <param name="plan">The weights.</param>
    /// <param name="cancellationToken">Cancels between result rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer.</exception>
    /// <exception cref="ArgumentException">The buffers overlap, or their sizes differ from the plan's.</exception>
    /// <exception cref="ObjectDisposedException">The plan was disposed.</exception>
    public static void Copy(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        ImageResamplePlan plan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();
        plan.ThrowIfDisposed();
        Check(source, sourceLayout, destination, destinationLayout);
        if (sourceLayout.Size != plan.Source || destinationLayout.Size != plan.Result)
        {
            throw new ArgumentException("The buffer sizes must match the plan.", nameof(plan));
        }

        // Same as a one-off resample: an unchanged size copies the pixels, since a smoothing curve such as Mitchell would
        // otherwise soften an image that is not being resized.
        if (plan.Source == plan.Result)
        {
            CopyRows(source, sourceLayout, destination, destinationLayout, cancellationToken);
            return;
        }

        Run(source, sourceLayout, destination, destinationLayout, plan.Axes, cancellationToken);
    }

    /// <summary>Resamples one frame into another with weights worked out beforehand.</summary>
    /// <param name="source">The source frame, the size of the plan's source.</param>
    /// <param name="destination">The destination frame, the size of the plan's result.</param>
    /// <param name="plan">The weights.</param>
    /// <param name="cancellationToken">Cancels between result rows.</param>
    /// <exception cref="ArgumentException">The frames are the same, or their sizes differ from the plan's.</exception>
    /// <exception cref="ObjectDisposedException">A frame or the plan was disposed.</exception>
    public static void Copy(ImageFrame source, ImageFrame destination, ImageResamplePlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        Copy(source.Pixels, source.Layout, destination.Pixels, destination.Layout, plan, cancellationToken);
    }

    /// <summary>Checks the layouts and that the buffers are apart.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source layout.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="destinationLayout">The destination layout.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer.</exception>
    /// <exception cref="ArgumentException">The buffers overlap.</exception>
    private static void Check(ReadOnlySpan<byte> source, ImageBufferLayout sourceLayout, Span<byte> destination, ImageBufferLayout destinationLayout)
    {
        FrameLayout.Validate(sourceLayout, source.Length, nameof(source));
        FrameLayout.Validate(destinationLayout, destination.Length, nameof(destination));
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The destination must not overlap the source.", nameof(destination));
        }
    }

    /// <summary>Weighs each result row from a ring of rows already weighed across.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source layout.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="destinationLayout">The destination layout.</param>
    /// <param name="axes">The weights.</param>
    /// <param name="cancellationToken">Cancels between result rows.</param>
    private static void Run(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        in ResampleAxes axes,
        CancellationToken cancellationToken)
    {
        var (width, height) = destinationLayout.Size;
        using var ring = ResampleRing.Rent(axes.Down.Taps, width * FramePixel.Bytes, sourceLayout.Size.Width * FramePixel.Bytes);
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var weights = ResamplePasses.Gather(source, sourceLayout, axes, ring, row);
            ResampleRows.Down(ring.Rows, ring.Offsets[..weights.Length], weights, FrameLayout.Row(destination, destinationLayout, row));
        }
    }

    /// <summary>Copies rows unchanged between buffers of the same size.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source layout.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="destinationLayout">The destination layout.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void CopyRows(ReadOnlySpan<byte> source, ImageBufferLayout sourceLayout, Span<byte> destination, ImageBufferLayout destinationLayout, CancellationToken cancellationToken)
    {
        for (var row = 0; row < sourceLayout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FrameLayout.Row(source, sourceLayout, row).CopyTo(FrameLayout.Row(destination, destinationLayout, row));
        }
    }
}
