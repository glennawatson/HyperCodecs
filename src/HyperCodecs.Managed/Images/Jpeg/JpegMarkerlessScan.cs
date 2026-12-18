// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Holds a sequential JPEG scan whose container stores the segments separately from the unstuffed entropy bytes.</summary>
/// <param name="quantisation">The local DQT payload, if supplied.</param>
/// <param name="huffman">The local DHT payload, if supplied.</param>
/// <param name="header">The SOS payload.</param>
/// <param name="entropy">The unstuffed Huffman bytes.</param>
internal readonly ref struct JpegMarkerlessScan(ReadOnlySpan<byte> quantisation, ReadOnlySpan<byte> huffman, ReadOnlySpan<byte> header, ReadOnlySpan<byte> entropy)
{
    /// <summary>Gets the local quantisation table definitions.</summary>
    internal ReadOnlySpan<byte> Quantisation { get; } = quantisation;

    /// <summary>Gets the local Huffman table definitions.</summary>
    internal ReadOnlySpan<byte> Huffman { get; } = huffman;

    /// <summary>Gets the scan component selectors and spectral bounds.</summary>
    internal ReadOnlySpan<byte> Header { get; } = header;

    /// <summary>Gets the unstuffed entropy bytes for the scan.</summary>
    internal ReadOnlySpan<byte> Entropy { get; } = entropy;
}
