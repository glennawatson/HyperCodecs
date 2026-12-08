// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Opens successive JPEG scans using shared entropy scratch and tables.</summary>
/// <param name="destination">The writer receiving the frame's scans.</param>
/// <param name="sampling">The frame's component count and identifiers.</param>
/// <param name="entropy">The reusable scratch space for the next scan.</param>
/// <param name="codes">The active canonical Huffman encodings.</param>
internal readonly ref struct JpegProgressiveOutput(IBufferWriter<byte> destination, JpegEncoderSampling sampling, Span<byte> entropy, ReadOnlySpan<uint> codes)
{
    /// <summary>The entropy scratch space lent to each scan.</summary>
    private readonly Span<byte> _entropy = entropy;

    /// <summary>The average and detail tables shared by the scans.</summary>
    private readonly ReadOnlySpan<uint> _codes = codes;

    /// <summary>Writes a scan header and opens its entropy stream.</summary>
    /// <param name="band">The coefficients in the scan.</param>
    /// <param name="firstComponent">The first component's frame index.</param>
    /// <param name="count">The number of components in the scan.</param>
    /// <returns>The entropy writer, which must finish before opening another scan.</returns>
    internal JpegHuffmanBitSink<IBufferWriter<byte>> Begin(JpegEncoderBand band, int firstComponent, int count)
    {
        JpegEncoderMarkers.WriteScan(sampling, band, firstComponent, count, destination);
        return new(new(destination, _entropy), _codes);
    }
}
