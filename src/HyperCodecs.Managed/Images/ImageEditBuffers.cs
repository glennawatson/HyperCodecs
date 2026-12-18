// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Checks the caller's buffers for the edits that write into them.</summary>
internal static class ImageEditBuffers
{
    /// <summary>Checks a source holds exactly a packed RGBA image of its size, and a destination holds the output and is separate.</summary>
    /// <param name="pixels">The source pixels.</param>
    /// <param name="size">The source size.</param>
    /// <param name="destination">The destination.</param>
    /// <param name="output">The output size.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is empty, a length is wrong, or the buffers overlap.</exception>
    internal static void Check(ReadOnlySpan<byte> pixels, ImageSize size, ReadOnlySpan<byte> destination, ImageSize output)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(output.Width, nameof(output));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(output.Height, nameof(output));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, output.RedGreenBlueAlphaByteCount, nameof(destination));
        if (pixels.Overlaps(destination))
        {
            throw new ArgumentOutOfRangeException(nameof(destination), "The destination must not overlap the source.");
        }
    }

    /// <summary>Checks a crop lies inside the image.</summary>
    /// <param name="size">The image size.</param>
    /// <param name="area">The crop.</param>
    /// <exception cref="ArgumentOutOfRangeException">The crop is empty or reaches outside the image.</exception>
    internal static void CheckCrop(ImageSize size, ImageRectangle area)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(area.X, nameof(area));
        ArgumentOutOfRangeException.ThrowIfNegative(area.Y, nameof(area));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(area.Width, nameof(area));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(area.Height, nameof(area));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(area.Width, size.Width - area.X, nameof(area));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(area.Height, size.Height - area.Y, nameof(area));
    }
}
