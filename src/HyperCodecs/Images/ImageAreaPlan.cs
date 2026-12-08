// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The validated geometry for reduction over square blocks.</summary>
/// <param name="Source">The source dimensions.</param>
/// <param name="Destination">The reduced dimensions.</param>
/// <param name="Step">The maximum width and height of a source block.</param>
/// <param name="ChannelCount">The packed bytes per pixel.</param>
/// <param name="Filter">The sample interpretation and arithmetic.</param>
internal readonly record struct ImageAreaPlan(ImageSize Source, ImageSize Destination, int Step, int ChannelCount, ImageAreaFilter Filter)
{
    /// <summary>The largest shift representable as a positive signed integer.</summary>
    private const int MaximumLevels = 30;

    /// <summary>Gets the tightly packed input row size.</summary>
    internal int SourceStride => Source.Width * ChannelCount;

    /// <summary>Gets the tightly packed output row size.</summary>
    internal int DestinationStride => Destination.Width * ChannelCount;

    /// <summary>Gets the byte count of the input raster.</summary>
    internal int SourceBytes => SourceStride * Source.Height;

    /// <summary>Gets the byte count of the output raster.</summary>
    internal int DestinationBytes => DestinationStride * Destination.Height;

    /// <summary>Projects the source bounds onto a grid of square blocks.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <param name="levels">The number of halvings.</param>
    /// <param name="layout">The packed pixel layout.</param>
    /// <returns>The validated input and output geometry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, layout, or reduction level cannot be represented.</exception>
    internal static ImageAreaPlan Create(ImageSize size, int levels, ImageAreaLayout layout)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(levels);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(levels, MaximumLevels);
        var filter = layout switch
        {
            ImageAreaLayout.RedGreenBlueAlpha8 => ImageAreaFilter.LinearRedGreenBlueAlpha,
            ImageAreaLayout.PremultipliedBlueGreenRedAlpha8 => ImageAreaFilter.LinearPremultiplied,
            ImageAreaLayout.Gray8 => ImageAreaFilter.LinearGray,
            ImageAreaLayout.Coverage8 => ImageAreaFilter.ByteGray,
            _ => throw new ArgumentOutOfRangeException(nameof(layout)),
        };
        return CreateBlocks(size, 1 << levels, filter);
    }

    /// <summary>Creates a plan to average stored samples over square blocks of any positive side length.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <param name="factor">The box side length.</param>
    /// <param name="layout">The packed sample layout.</param>
    /// <returns>The validated input and output geometry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, layout or factor cannot be represented.</exception>
    internal static ImageAreaPlan CreateBox(ImageSize size, int factor, ImageResampleLayout layout)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(factor);
        var filter = layout switch
        {
            ImageResampleLayout.Gray8 => ImageAreaFilter.ByteGray,
            ImageResampleLayout.RedGreenBlueAlpha8 => ImageAreaFilter.ByteRedGreenBlueAlpha,
            ImageResampleLayout.RedGreenBlueUnused8 or ImageResampleLayout.PremultipliedBlueGreenRedAlpha8 => ImageAreaFilter.BytePacked,
            _ => throw new ArgumentOutOfRangeException(nameof(layout)),
        };
        return CreateBlocks(size, factor, filter);
    }

    /// <summary>Validates the packed raster and computes the clipped block grid.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <param name="step">The side of a complete block.</param>
    /// <param name="filter">The block averaging filter.</param>
    /// <returns>The validated dimensions and filter.</returns>
    private static ImageAreaPlan CreateBlocks(ImageSize size, int step, ImageAreaFilter filter)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        var channels = filter is ImageAreaFilter.LinearGray or ImageAreaFilter.ByteGray ? 1 : ImageSize.PixelBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, int.MaxValue / (long)channels, nameof(size));
        var output = new ImageSize(((size.Width - 1) / step) + 1, ((size.Height - 1) / step) + 1);
        return new(size, output, step, channels, filter);
    }
}
