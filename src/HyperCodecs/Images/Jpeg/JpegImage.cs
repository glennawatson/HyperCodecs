// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes a JPEG into caller-owned RGBA storage.</summary>
internal static class JpegImage
{
    /// <summary>Decodes a single JPEG frame.</summary>
    /// <param name="source">The encoded JPEG.</param>
    /// <param name="destination">The packed RGBA pixel buffer.</param>
    /// <param name="cancellationToken">Cancels parsing, decoding and pixel conversion.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the image.</exception>
    /// <exception cref="NotSupportedException">The frame does not define enough components for RGBA output.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = JpegHeader.Read(source.Span, sizeOnly: false, cancellationToken);
        DecodeFrame(source.Span, destination, header, [], cancellationToken);
        return header.Size;
    }

    /// <summary>Decodes a parsed frame with color and optional initial tables supplied by its container.</summary>
    /// <param name="source">The complete or abbreviated JPEG frame.</param>
    /// <param name="destination">The packed RGBA pixel buffer.</param>
    /// <param name="header">The frame layout with its authoritative component interpretation.</param>
    /// <param name="tables">A tables-only datastream, or empty for an entire interchange JPEG.</param>
    /// <param name="cancellationToken">Cancels decoding and sample conversion.</param>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the image.</exception>
    /// <exception cref="NotSupportedException">The frame does not define enough components for RGBA output.</exception>
    internal static void DecodeFrame(ReadOnlySpan<byte> source, Span<byte> destination, in JpegHeader header, ReadOnlySpan<byte> tables, CancellationToken cancellationToken)
    {
        const int RawComponentPair = 2;
        if (header.Components == RawComponentPair)
        {
            throw new NotSupportedException("Two-component JPEG does not define an RGBA colour interpretation.");
        }

        var length = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        DecodePlanes(source, destination[..length], header, tables, cancellationToken);
    }

    /// <summary>Reconstructs and converts the frame's component samples.</summary>
    /// <param name="source">The encoded JPEG.</param>
    /// <param name="destination">The packed RGBA pixel buffer.</param>
    /// <param name="header">The validated frame layout.</param>
    /// <param name="tables">The optional tables shared by the containing image.</param>
    /// <param name="cancellationToken">Cancels decoding and sample conversion.</param>
    private static void DecodePlanes(ReadOnlySpan<byte> source, Span<byte> destination, in JpegHeader header, ReadOnlySpan<byte> tables, CancellationToken cancellationToken)
    {
        var sampleCount = destination.Length / ImageSize.PixelBytes * header.Components;
        var samples = ArrayPool<byte>.Shared.Rent(sampleCount);
        try
        {
            var components = samples.AsSpan(0, sampleCount);
            if (header.Process == JpegMarker.StartOfFrame3)
            {
                JpegLossless.Decode(source, components, header, tables, cancellationToken);
            }
            else
            {
                JpegDiscreteCosineTransform.Decode(source, components, header, tables, recoverTruncated: false, cancellationToken);
            }

            JpegPixels.Convert(components, destination, header, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(samples);
        }
    }
}
