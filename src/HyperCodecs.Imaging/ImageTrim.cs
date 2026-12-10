// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Finds the part of an image that differs from a background colour, such as the content inside a uniform border, and cuts the
/// border away. The search reads each row once from each end and stops at the first differing pixel.
/// </summary>
public static class ImageTrim
{
    /// <summary>Finds the smallest rectangle holding every pixel that differs from the background by more than the tolerance.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="background">The border colour.</param>
    /// <param name="tolerance">The largest difference on any premultiplied channel that still counts as background.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The content's rectangle, empty when every pixel is background.</returns>
    public static ImageRectangle FindContent(ImageFrame frame, ImageColor background, byte tolerance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return FindContent(frame.Pixels, frame.Layout, background, tolerance, cancellationToken);
    }

    /// <summary>Finds the smallest rectangle of a premultiplied buffer holding every pixel that differs from the background.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="background">The border colour.</param>
    /// <param name="tolerance">The largest difference on any premultiplied channel that still counts as background.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The content's rectangle, empty when every pixel is background.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public static ImageRectangle FindContent(ReadOnlySpan<byte> pixels, ImageBufferLayout layout, ImageColor background, byte tolerance, CancellationToken cancellationToken)
    {
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        var test = new TrimTest(background.PremultipliedWord, tolerance);
        var (width, height) = layout.Size;
        var top = 0;
        while (top < height && TrimRows.FirstDiffering(FrameLayout.Row(pixels, layout, top), test) < 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            top++;
        }

        if (top == height)
        {
            return default;
        }

        var bottom = height - 1;
        while (TrimRows.FirstDiffering(FrameLayout.Row(pixels, layout, bottom), test) < 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bottom--;
        }

        var left = width - 1;
        var right = 0;
        for (var row = top; row <= bottom; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = FrameLayout.Row(pixels, layout, row);

            // Only the pixels outside the edges found so far can move them, so each row reads just those.
            left = Math.Min(left, TrimRows.FirstDiffering(line[..((left + 1) * FramePixel.Bytes)], test) is var first and >= 0 ? first : left);
            var tail = line[((right + 1) * FramePixel.Bytes)..];
            right = Math.Max(right, TrimRows.LastDiffering(tail, test) is var last and >= 0 ? right + 1 + last : right);
        }

        return new(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>Cuts a frame down to the part that differs from the background.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="background">The border colour.</param>
    /// <param name="tolerance">The largest difference on any premultiplied channel that still counts as background.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes, or <see langword="null"/> when every pixel is background.</returns>
    public static ImageFrame? Trim(ImageFrame frame, ImageColor background, byte tolerance, CancellationToken cancellationToken)
    {
        var content = FindContent(frame, background, tolerance, cancellationToken);
        return content.Width == 0 ? null : frame.Crop(content, cancellationToken);
    }
}
