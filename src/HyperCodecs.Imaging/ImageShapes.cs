// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Fills paths into premultiplied images with exact anti-aliased coverage: each pixel gets the share of its area the shape covers.
/// Drawing allocates nothing; its working memory comes from the shared pool and is sized by the image width and the path's segments.
/// </summary>
public static class ImageShapes
{
    /// <summary>Fills a path in one colour, over what is beneath.</summary>
    /// <param name="frame">The frame drawn into.</param>
    /// <param name="path">The path, in pixel coordinates.</param>
    /// <param name="color">The straight colour.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Fill(ImageFrame frame, ImagePath path, ImageColor color, ImageFillRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Fill(frame.Pixels, frame.Layout, path, Matrix3x2.Identity, color, rule, cancellationToken);
    }

    /// <summary>Fills a moved path in one colour, over what is beneath.</summary>
    /// <param name="pixels">The premultiplied pixels drawn into.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="path">The path.</param>
    /// <param name="transform">The transform from path coordinates to pixel coordinates.</param>
    /// <param name="color">The straight colour.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the rule is unknown.</exception>
    public static void Fill(Span<byte> pixels, ImageBufferLayout layout, ImagePath path, Matrix3x2 transform, ImageColor color, ImageFillRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if ((uint)rule > (uint)ImageFillRule.EvenOdd)
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "The fill rule is not known.");
        }

        if (color.Alpha == 0)
        {
            return;
        }

        ShapeRaster.Fill(pixels, layout, path.GetSegments(), new(transform, rule), new SolidShapePainter(color.PremultipliedWord), cancellationToken);
    }

    /// <summary>Fills a path with a gradient, over what is beneath.</summary>
    /// <param name="frame">The frame drawn into.</param>
    /// <param name="path">The path, in pixel coordinates.</param>
    /// <param name="gradient">The gradient, in pixel coordinates.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Fill(ImageFrame frame, ImagePath path, ImageGradient gradient, ImageFillRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Fill(frame.Pixels, frame.Layout, path, Matrix3x2.Identity, gradient, rule, cancellationToken);
    }

    /// <summary>Fills a moved path with a gradient, over what is beneath.</summary>
    /// <param name="pixels">The premultiplied pixels drawn into.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="path">The path.</param>
    /// <param name="transform">The transform from path coordinates to pixel coordinates; the gradient is not moved.</param>
    /// <param name="gradient">The gradient, in pixel coordinates.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the rule is unknown.</exception>
    public static void Fill(Span<byte> pixels, ImageBufferLayout layout, ImagePath path, Matrix3x2 transform, ImageGradient gradient, ImageFillRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(gradient);
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if ((uint)rule > (uint)ImageFillRule.EvenOdd)
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "The fill rule is not known.");
        }

        var colors = ArrayPool<uint>.Shared.Rent(layout.Size.Width);
        try
        {
            ShapeRaster.Fill(pixels, layout, path.GetSegments(), new(transform, rule), new GradientShapePainter(gradient, colors), cancellationToken);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(colors);
        }
    }
}
