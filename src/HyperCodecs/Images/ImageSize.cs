// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>The dimensions of a raster image in pixels.</summary>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
[DebuggerDisplay("{Width} x {Height}")]
public readonly record struct ImageSize(int Width, int Height)
{
    /// <summary>The number of bytes per RGBA pixel.</summary>
    internal const int PixelBytes = 4;

    /// <summary>The number of one-bit pixels in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Gets the byte count of a bilevel raster with each row aligned to a byte.</summary>
    /// <exception cref="InvalidDataException">The dimensions do not fit in one output span.</exception>
    public int BilevelByteCount
    {
        get
        {
            if (Width <= 0 || Height <= 0 || BilevelRowBytes(Width) > int.MaxValue / Height)
            {
                throw new InvalidDataException("The image dimensions do not fit in a packed bilevel buffer.");
            }

            return BilevelRowBytes(Width) * Height;
        }
    }

    /// <summary>Gets the buffer length for packed RGBA8 pixels.</summary>
    /// <exception cref="InvalidDataException">The dimensions do not fit in one output span.</exception>
    public int RedGreenBlueAlphaByteCount => RedGreenBlueAlphaSampleCount;

    /// <summary>Gets the number of channel samples for packed RGBA pixels.</summary>
    /// <exception cref="InvalidDataException">The dimensions do not fit in one output span.</exception>
    public int RedGreenBlueAlphaSampleCount
    {
        get
        {
            if (Width <= 0 || Height <= 0 || Width > int.MaxValue / PixelBytes / Height)
            {
                throw new InvalidDataException("The image dimensions do not fit in a packed RGBA buffer.");
            }

            return Width * Height * PixelBytes;
        }
    }

    /// <summary>Gets the packed byte count of a row with a positive bilevel width.</summary>
    /// <param name="width">The number of pixels.</param>
    /// <returns>The number of bytes including the final partial byte.</returns>
    internal static int BilevelRowBytes(int width) => ((width - 1) / BitsPerByte) + 1;
}
