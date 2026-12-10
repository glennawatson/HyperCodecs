// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Draws one image into part of another, scaling, clipping and blending it on the way.</summary>
public static class ImageDrawing
{
    /// <summary>
    /// Draws part of a premultiplied four-byte image into a rectangle of another, such as a frame buffer. Alpha is the last byte of
    /// each pixel; the order of the three colour bytes does not matter. Pixels outside the destination or the clip are left alone,
    /// and a target with no visible pixels draws nothing. The draw allocates nothing.
    /// </summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source dimensions and row pitch.</param>
    /// <param name="destination">The destination pixels, which must not overlap the source.</param>
    /// <param name="destinationLayout">The destination dimensions and row pitch.</param>
    /// <param name="options">The source part, where it lands, and how it is sampled and blended.</param>
    /// <param name="cancellationToken">Cancels between rows. Rows already drawn stay drawn.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A layout does not fit its buffer, the buffers overlap, the source rectangle is empty or outside the source, the target or clip
    /// has a negative size, or the sampling or blend mode is not defined.
    /// </exception>
    /// <exception cref="OperationCanceledException">The cancellation token was cancelled.</exception>
    public static void DrawPremultiplied(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        in ImageDrawOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        sourceLayout.Validate(source.Length, nameof(sourceLayout));
        destinationLayout.Validate(destination.Length, nameof(destinationLayout));
        ArgumentOutOfRangeException.ThrowIfEqual(source.Overlaps(destination), true, nameof(destination));
        ValidateOptions(options, sourceLayout.Size);
        var plan = ImageDrawPlan.Create(options, destinationLayout.Size);
        if (plan.Visible.Width == 0 || plan.Visible.Height == 0 || (options.Opacity == 0 && options.Blend != ImageBlendMode.Source))
        {
            return;
        }

        ImageDrawRows.Draw(source, sourceLayout, destination, destinationLayout, plan, cancellationToken);
    }

    /// <summary>Checks the rectangles and modes of a draw.</summary>
    /// <param name="options">The options.</param>
    /// <param name="source">The source dimensions.</param>
    /// <exception cref="ArgumentOutOfRangeException">A rectangle or mode is invalid.</exception>
    private static void ValidateOptions(in ImageDrawOptions options, ImageSize source)
    {
        var (from, target, sampling, blend) = options;
        ArgumentOutOfRangeException.ThrowIfNegative(from.X, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(from.Y, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(from.Width, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(from.Height, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from.Width, source.Width - from.X, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(from.Height, source.Height - from.Y, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(target.Width, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(target.Height, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.Clip?.Width ?? 0, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.Clip?.Height ?? 0, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)sampling, (uint)ImageSampling.Bilinear, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)blend, (uint)ImageBlendMode.Plus, nameof(options));
    }
}
