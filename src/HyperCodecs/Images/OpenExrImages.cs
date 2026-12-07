// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.OpenExr;

namespace HyperCodecs.Images;

/// <summary>Reads single-part OpenEXR images and writes uncompressed scanline FLOAT images.</summary>
public static class OpenExrImages
{
    /// <summary>Reads the dimensions of the data window, not the display window.</summary>
    /// <param name="source">The complete OpenEXR file.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The dimensions of the stored pixel grid.</returns>
    /// <exception cref="InvalidDataException">The file has an invalid header.</exception>
    /// <exception cref="NotSupportedException">The file uses an unsupported OpenEXR layout.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        OpenExrHeader.Read(source, cancellationToken).Size;

    /// <summary>Writes packed, top-down floating-point RGBA without clipping, colour conversion or alpha unassociation.</summary>
    /// <param name="source">The complete OpenEXR file.</param>
    /// <param name="destination">The output buffer, at least four floats per data-window pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the stored pixel grid.</returns>
    /// <exception cref="InvalidDataException">The file violates the OpenEXR format.</exception>
    /// <exception cref="NotSupportedException">The file uses an unsupported layout, channel sampling or compression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too small.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlyMemory<byte> source, Span<float> destination, CancellationToken cancellationToken) =>
        OpenExrImage.Decode(source, new(destination, []), cancellationToken);

    /// <summary>Appends an uncompressed scanline image with no colour, alpha or sample-bit conversion.</summary>
    /// <param name="pixels">Exact top-down, packed linear RGBA FLOAT samples with associated alpha.</param>
    /// <param name="size">The data and display window dimensions.</param>
    /// <param name="destination">The writer receiving the file.</param>
    /// <param name="cancellationToken">Cancels writing. The destination may contain a partial image.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scanline is too wide or the input length does not match the image.</exception>
    /// <exception cref="InvalidDataException">The image dimensions do not fit in one packed span.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<float> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        OpenExrEncoder.Encode(pixels, size, destination, cancellationToken);
}
