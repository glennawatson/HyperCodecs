// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using HyperCodecs.Compat;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images.Svg;

/// <summary>Writes a self-contained SVG 1.1 image containing lossless RGBA8 data.</summary>
internal static class SvgEncoder
{
    /// <summary>Appends an SVG image with its raster encoded as an inline PNG data URL.</summary>
    /// <param name="pixels">The validated top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The validated raster dimensions.</param>
    /// <param name="destination">The writer to receive the SVG XML.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain a partial document.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = destination.GetSpan(SvgRasterEnvelope.MaximumHeaderBytes);
        destination.Advance(SvgRasterEnvelope.WriteHeader(header, size));
        var base64 = new SvgBase64Writer(destination, cancellationToken);
        PngEncoder.Encode(pixels, size, ref base64, cancellationToken);
        base64.Finish();
        destination.Write(SvgRasterEnvelope.Close);
    }

    /// <summary>Writes a gzip-compressed SVG containing the lossless RGBA raster.</summary>
    /// <param name="pixels">The validated straight RGBA8 pixels.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void EncodeCompressed(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var output = new BufferWriterOutputStream(destination);
        using var compressed = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true);
        using var markup = new SvgzBufferWriter(compressed, cancellationToken);
        Encode(pixels, size, markup, cancellationToken);
    }
}
