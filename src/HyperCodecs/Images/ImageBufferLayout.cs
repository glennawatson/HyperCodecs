// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>The dimensions and row pitch of a buffer of four-byte pixels.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Stride">The bytes from the start of one row to the start of the next, at least four times the width.</param>
[DebuggerDisplay("{Size}, stride {Stride}")]
public readonly record struct ImageBufferLayout(ImageSize Size, int Stride)
{
    /// <summary>Gets the layout of a buffer whose rows follow each other with no padding.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <returns>The layout with a stride of four bytes per pixel.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is too large for a row of four-byte pixels.</exception>
    public static ImageBufferLayout Packed(ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, int.MaxValue / ImageSize.PixelBytes, nameof(size));
        return new(size, size.Width * ImageSize.PixelBytes);
    }

    /// <summary>Gets the byte offset of a pixel.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The offset of the pixel's first byte.</returns>
    internal int Offset(int x, int y) => (y * Stride) + (x * ImageSize.PixelBytes);

    /// <summary>Checks that the layout describes a buffer of the given length.</summary>
    /// <param name="length">The buffer length in bytes.</param>
    /// <param name="parameterName">The parameter named in an exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, stride or buffer length are invalid.</exception>
    internal void Validate(int length, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Size.Width, parameterName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Size.Height, parameterName);
        ArgumentOutOfRangeException.ThrowIfLessThan((long)Stride, (long)Size.Width * ImageSize.PixelBytes, parameterName);
        var required = ((long)(Size.Height - 1) * Stride) + ((long)Size.Width * ImageSize.PixelBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(length, required, parameterName);
    }
}
