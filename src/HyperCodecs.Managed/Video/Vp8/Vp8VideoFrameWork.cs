// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>The bounded state shared across all rows in one VP8 frame.</summary>
/// <param name="picture">The current decoder's retained workspace.</param>
/// <param name="planes">The padded luma and chroma reconstruction planes.</param>
/// <param name="header">The frame-wide compressed header values.</param>
/// <param name="entropy">The current frame's adaptive probabilities.</param>
/// <param name="quantizers">The dequantization multipliers indexed by segment.</param>
internal readonly ref struct Vp8VideoFrameWork(
    Vp8VideoPicture picture,
    Vp8Planes planes,
    Vp8VideoFrameHeader header,
    Vp8VideoEntropy entropy,
    ReadOnlySpan<Vp8Quantization> quantizers)
{
    /// <summary>Gets the workspace owned by the current decoder.</summary>
    internal Vp8VideoPicture Picture { get; } = picture;

    /// <summary>Gets the padded reconstruction planes.</summary>
    internal Vp8Planes Planes { get; } = planes;

    /// <summary>Gets the decoded frame-wide mode values.</summary>
    internal Vp8VideoFrameHeader Header { get; } = header;

    /// <summary>Gets the adaptive probability tables for the current frame.</summary>
    internal Vp8VideoEntropy Entropy { get; } = entropy;

    /// <summary>Gets the dequantization multipliers for each segment.</summary>
    internal ReadOnlySpan<Vp8Quantization> Quantizers { get; } = quantizers;
}
