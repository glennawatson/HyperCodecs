// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Looks up the prefix codes used when writing MPEG intra coefficients.</summary>
/// <param name="luma">The luminance constant coefficient size codes.</param>
/// <param name="chroma">The chrominance constant coefficient size codes.</param>
/// <param name="runs">The run and level codes for the remaining coefficients.</param>
internal readonly ref struct MpegVideoIntraWriteMaps(ReadOnlySpan<uint> luma, ReadOnlySpan<uint> chroma, ReadOnlySpan<uint> runs)
{
    /// <summary>Gets the luminance DC size codebook.</summary>
    internal ReadOnlySpan<uint> Luma { get; } = luma;

    /// <summary>Gets the chrominance DC size codebook.</summary>
    internal ReadOnlySpan<uint> Chroma { get; } = chroma;

    /// <summary>Gets the run and level codebook for the default coefficient table.</summary>
    internal ReadOnlySpan<uint> Runs { get; } = runs;
}
