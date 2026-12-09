// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads and decodes JPEG XL still images.</summary>
internal static class JpegXlImage
{
    /// <summary>Checks for a bare JPEG XL codestream or a JPEG XL file signature.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <returns>Whether the signature is present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => JpegXlContainer.Matches(source);

    /// <summary>Reads the stored dimensions without decoding pixels.</summary>
    /// <param name="source">The encoded JPEG XL image.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The stored dimensions.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        Span<byte> prefix = stackalloc byte[JpegXlHeader.SizePrefixLength];
        var data = JpegXlContainer.Read(source, prefix, cancellationToken);
        var length = Math.Min(data.Length, prefix.Length);
        var bits = new JpegXlBits(data.Offset < 0 ? prefix[..length] : source.Slice(data.Offset, length));
        return JpegXlHeader.ReadSize(ref bits);
    }

    /// <summary>Decodes a supported JPEG XL Modular still image to RGBA8.</summary>
    /// <param name="source">The encoded JPEG XL image.</param>
    /// <param name="destination">The output pixels in stored row order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The stored dimensions.</returns>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var data = JpegXlContainer.Read(source.Span, [], cancellationToken);
        if (data.Offset >= 0)
        {
            return DecodeCodestream(source.Span.Slice(data.Offset, data.Length), destination, cancellationToken);
        }

        var buffer = ArrayPool<byte>.Shared.Rent(data.Length);
        try
        {
            var codestream = buffer.AsSpan(0, data.Length);
            _ = JpegXlContainer.Read(source.Span, codestream, cancellationToken);
            return DecodeCodestream(codestream, destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Decodes a contiguous JPEG XL codestream.</summary>
    /// <param name="source">The codestream bytes.</param>
    /// <param name="destination">The output pixels in stored row order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The stored dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    private static ImageSize DecodeCodestream(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var bits = new JpegXlBits(source);
        var metadata = JpegXlHeader.Read(ref bits);
        var length = metadata.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        var group = JpegXlFrame.Read(ref bits, metadata);
        JpegXlModular.Decode(group, metadata, destination[..length], cancellationToken);
        return metadata.Size;
    }
}
