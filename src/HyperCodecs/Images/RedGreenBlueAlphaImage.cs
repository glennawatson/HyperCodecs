// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Owns a packed, top-down RGBA8 raster with straight alpha.</summary>
[DebuggerDisplay("{Size}")]
public sealed class RedGreenBlueAlphaImage
{
    /// <summary>Initializes a new instance of the <see cref="RedGreenBlueAlphaImage"/> class.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="pixels">The owned pixel buffer.</param>
    internal RedGreenBlueAlphaImage(ImageSize size, byte[] pixels)
    {
        Size = size;
        Pixels = pixels;
    }

    /// <summary>Gets the image dimensions in pixels.</summary>
    public ImageSize Size { get; }

    /// <summary>Gets the RGBA8 pixels in top-to-bottom row order, without row padding.</summary>
    public ReadOnlyMemory<byte> Pixels { get; }

    /// <summary>Copies a packed RGBA8 raster into an image.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="pixels">The top-down pixels with straight alpha.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>An image independent of the input buffer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The pixel buffer length does not agree with the dimensions.</exception>
    public static RedGreenBlueAlphaImage CopyFrom(ImageSize size, ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        return new(size, pixels.ToArray());
    }

    /// <summary>Copies a top-down BGRA8 raster and removes premultiplication.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="pixels">The premultiplied BGRA8 source. Zero-opacity pixels become transparent black.</param>
    /// <param name="stride">The byte distance between source rows.</param>
    /// <param name="cancellationToken">Cancels processing between rows.</param>
    /// <returns>A packed RGBA8 image with straight alpha.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The source stride or buffer is too short.</exception>
    public static RedGreenBlueAlphaImage CopyFromPremultipliedBlueGreenRedAlpha(ImageSize size, ReadOnlySpan<byte> pixels, int stride, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = size.RedGreenBlueAlphaByteCount;
        var rowBytes = size.Width * ImageSize.PixelBytes;
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, rowBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan((long)pixels.Length, ((size.Height - 1L) * stride) + rowBytes, nameof(pixels));
        var output = GC.AllocateUninitializedArray<byte>(length);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PremultipliedBlueGreenRedAlpha.ConvertRow(pixels.Slice(row * stride, rowBytes), output.AsSpan(row * rowBytes, rowBytes), Vector128.IsHardwareAccelerated);
        }

        return new(size, output);
    }
}
