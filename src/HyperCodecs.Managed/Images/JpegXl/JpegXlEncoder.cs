// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Writes a bare JPEG XL codestream containing one lossless eight-bit RGBA Modular still.</summary>
internal static class JpegXlEncoder
{
    /// <summary>Appends a single-group JPEG XL still from exact packed straight-alpha RGBA8.</summary>
    /// <param name="pixels">The exact top-down RGBA8 samples, including RGB below fully transparent pixels.</param>
    /// <param name="size">The image dimensions, each from 1 to 1,024 pixels.</param>
    /// <param name="destination">The writer to which the codestream is appended.</param>
    /// <param name="cancellationToken">Cancels group construction or the final write.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or pixel count are not supported.</exception>
    /// <exception cref="ArgumentNullException">The destination writer is null.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, JpegXlEncodeHeaders.MaximumSide);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, JpegXlEncodeHeaders.MaximumSide);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();

        var capacity = ((pixels.Length * JpegXlEncodeModular.MaximumResidualBits) / JpegXlEncodeModular.ByteBits) + JpegXlEncodeModular.GroupOverhead;
        var rented = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            var group = new JpegXlBitWriter(rented.AsSpan(0, capacity));
            JpegXlEncodeModular.Write(ref group, pixels, size, cancellationToken);
            WriteCodestream(size, rented.AsSpan(0, group.Written), destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Writes the header and group after the exact TOC length is known.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="group">The padded frame group bytes.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    private static void WriteCodestream(ImageSize size, ReadOnlySpan<byte> group, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Span<byte> header = stackalloc byte[JpegXlEncodeHeaders.HeaderCapacity];
        var bits = new JpegXlBitWriter(header);
        JpegXlEncodeHeaders.Write(ref bits, size, group.Length);
        cancellationToken.ThrowIfCancellationRequested();
        destination.Write(header[..bits.Written]);
        destination.Write(group);
    }
}
