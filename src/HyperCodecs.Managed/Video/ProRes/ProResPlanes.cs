// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.ProRes;

/// <summary>Read-only view of three tightly packed 4:2:2 component planes.</summary>
/// <param name="luma">The full-width luma plane.</param>
/// <param name="chromaBlue">The half-width blue chroma plane.</param>
/// <param name="chromaRed">The half-width red chroma plane.</param>
/// <param name="width">The luma width in samples.</param>
/// <param name="height">The common height of the planes.</param>
internal readonly ref struct ProResPlanes(ReadOnlySpan<ushort> luma, ReadOnlySpan<ushort> chromaBlue, ReadOnlySpan<ushort> chromaRed, int width, int height)
{
    /// <summary>Gets the luma component view.</summary>
    internal ProResPlane Luma { get; } = new(luma, width, height);

    /// <summary>Gets the blue chroma component view.</summary>
    internal ProResPlane ChromaBlue { get; } = new(chromaBlue, (width + 1) >> 1, height);

    /// <summary>Gets the red chroma component view.</summary>
    internal ProResPlane ChromaRed { get; } = new(chromaRed, (width + 1) >> 1, height);
}
