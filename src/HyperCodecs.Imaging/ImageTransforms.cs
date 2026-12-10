// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Maps images through affine transforms: rotation by any angle, scaling, skewing and translation, written as a <see cref="Matrix3x2"/>
/// from source pixel coordinates to destination pixel coordinates. Each destination pixel is mapped back into the source and sampled;
/// pixels that land outside the source are transparent, so the edges of a rotated image are smoothed.
/// </summary>
public static class ImageTransforms
{
    /// <summary>The degrees in half a turn.</summary>
    private const double HalfTurn = 180;

    /// <summary>The share of each side at an image's centre.</summary>
    private const float CentreShare = 0.5F;

    /// <summary>Gets the size of the frame <see cref="ToFrame"/> makes: the transformed image's width and height, rounded up to whole pixels.</summary>
    /// <param name="size">The source size.</param>
    /// <param name="transform">The transform from source to destination coordinates.</param>
    /// <returns>The size.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ImageSize size, Matrix3x2 transform) => TransformExtent.Of(size, transform).Size;

    /// <summary>Rotates a frame about its centre into a new frame just large enough to hold all of it.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="degrees">The angle, clockwise on screen.</param>
    /// <param name="sampler">How the source is read.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes; corners outside the rotated image are transparent.</returns>
    public static ImageFrame Rotate(ImageFrame source, float degrees, ImageSampler sampler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var centre = new Vector2(source.Size.Width, source.Size.Height) * CentreShare;
        return ToFrame(source, Matrix3x2.CreateRotation((float)(degrees * Math.PI / HalfTurn), centre), sampler, cancellationToken);
    }

    /// <summary>Transforms a frame into a new frame just large enough to hold all of it.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="transform">The transform from source to destination coordinates.</param>
    /// <param name="sampler">How the source is read.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    /// <exception cref="ArgumentException">The transform cannot be undone, so it squashes the image to a line or a point.</exception>
    public static ImageFrame ToFrame(ImageFrame source, Matrix3x2 transform, ImageSampler sampler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var extent = TransformExtent.Of(source.Size, transform);
        var result = ImageFrame.CreateUninitialized(extent.Size);
        try
        {
            // Shift by the exact top-left corner, so a turn about the centre lands on whole pixels when its size allows.
            var shifted = transform * Matrix3x2.CreateTranslation(-extent.Corner);
            Copy(source.Pixels, source.Layout, result.Pixels, result.Layout, shifted, sampler, cancellationToken);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>Writes every destination pixel from the source point the transform maps it from.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source dimensions and row pitch.</param>
    /// <param name="destination">The destination pixels, every one of which is written. It must not overlap the source.</param>
    /// <param name="destinationLayout">The destination dimensions and row pitch.</param>
    /// <param name="transform">The transform from source to destination coordinates.</param>
    /// <param name="sampler">How the source is read.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer, or the sampler is unknown.</exception>
    /// <exception cref="ArgumentException">The buffers overlap, or the transform cannot be undone.</exception>
    public static void Copy(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        Matrix3x2 transform,
        ImageSampler sampler,
        CancellationToken cancellationToken)
    {
        FrameLayout.Validate(sourceLayout, source.Length, nameof(source));
        FrameLayout.Validate(destinationLayout, destination.Length, nameof(destination));
        if ((uint)sampler > (uint)ImageSampler.Bicubic)
        {
            throw new ArgumentOutOfRangeException(nameof(sampler), sampler, "The sampler is not known.");
        }

        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The destination must not overlap the source.", nameof(destination));
        }

        if (!Matrix3x2.Invert(transform, out var inverse) || !float.IsFinite(inverse.M11 + inverse.M12 + inverse.M21 + inverse.M22 + inverse.M31 + inverse.M32))
        {
            throw new ArgumentException("The transform squashes the image and cannot be undone.", nameof(transform));
        }

        var image = new TransformSource(source, sourceLayout);
        for (var row = 0; row < destinationLayout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Each row is a straight line through the source; its start and step come from the inverse in double precision so long rows do not drift.
            var line = TransformLine.For(inverse, row);
            TransformRows.Sample(image, line, sampler, FrameLayout.Row(destination, destinationLayout, row));
        }
    }
}
