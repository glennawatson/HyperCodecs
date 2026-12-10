// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Sizes content into a box: stretched, contained with background bars, or covering the box with the overflow cut off. The resample
/// reads the kept part of the source and writes the target part of the result in place, so no cropped or padded copy is made.
/// </summary>
public static class ImageFitting
{
    /// <summary>Works out which part of the content is drawn and where it lands in the box.</summary>
    /// <param name="content">The content's size.</param>
    /// <param name="box">The box's size.</param>
    /// <param name="fit">How the content is sized.</param>
    /// <param name="anchor">Where contained content sits, or which part of covering content is kept.</param>
    /// <returns>The placement.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive, or the fit or anchor is unknown.</exception>
    public static ImageFitPlacement Place(ImageSize content, ImageSize box, ImageFit fit, ImageAnchor anchor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(content.Width, nameof(content));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(content.Height, nameof(content));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(box.Width, nameof(box));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(box.Height, nameof(box));
        ImageAnchors.Check(anchor);
        return fit switch
        {
            ImageFit.Stretch => new(ImageRectangle.Cover(content), ImageRectangle.Cover(box)),
            ImageFit.Contain => new(ImageRectangle.Cover(content), ImageAnchors.Place(Contained(content, box), box, anchor)),
            ImageFit.Cover => new(ImageAnchors.Place(Contained(box, content), content, anchor), ImageRectangle.Cover(box)),
            _ => throw new ArgumentOutOfRangeException(nameof(fit), fit, "The fit is not known."),
        };
    }

    /// <summary>Sizes a frame into a new frame the size of the box.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="box">The result size.</param>
    /// <param name="fit">How the source is sized.</param>
    /// <param name="anchor">Where contained content sits, or which part of covering content is kept.</param>
    /// <param name="kernel">The resampling curve.</param>
    /// <param name="background">The colour of any bars a contained fit leaves.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    public static ImageFrame ToFrame(ImageFrame source, ImageSize box, ImageFit fit, ImageAnchor anchor, ImageResampleKernel kernel, ImageColor background, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var placement = Place(source.Size, box, fit, anchor);
        var result = ImageFrame.CreateUninitialized(box);
        try
        {
            ImageCanvas.FillAround(result.Pixels, result.Layout, placement.TargetArea, background, cancellationToken);
            var from = source.GetArea(placement.SourceArea);
            var to = result.GetArea(placement.TargetArea);
            ImageResample.Copy(from.Pixels, from.Layout, to.Pixels, to.Layout, kernel, cancellationToken);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>Gets the largest size with one size's proportions that fits inside another, at least one pixel each way.</summary>
    /// <param name="shape">The size whose proportions are kept.</param>
    /// <param name="limit">The size it must fit inside.</param>
    /// <returns>The fitted size.</returns>
    private static ImageSize Contained(ImageSize shape, ImageSize limit)
    {
        // Cross-multiplying in 64 bits compares the proportions exactly; rounding the scaled side to nearest keeps the shape closest.
        var (width, height) = shape;
        var (limitWidth, limitHeight) = limit;
        return (long)width * limitHeight >= (long)height * limitWidth
            ? new(limitWidth, Math.Clamp((int)((((long)height * limitWidth) + (width >> 1)) / width), 1, limitHeight))
            : new(Math.Clamp((int)((((long)width * limitHeight) + (height >> 1)) / height), 1, limitWidth), limitHeight);
    }
}
