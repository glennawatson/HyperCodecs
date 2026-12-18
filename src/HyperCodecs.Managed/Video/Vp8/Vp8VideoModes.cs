// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Reads intra modes carried by interframes as well as contextual keyframe modes.</summary>
internal static class Vp8VideoModes
{
    /// <summary>Gets the interframe macroblock luma intra mode tree.</summary>
    private static ReadOnlySpan<sbyte> Luma => [0, 0x02, 0x04, 0x06, -0x02, -0x03, -1, -0x0A];

    /// <summary>Gets the macroblock chroma intra mode tree.</summary>
    private static ReadOnlySpan<sbyte> Chroma => [0, 0x02, -0x02, 0x04, -0x03, -1];

    /// <summary>Gets the interframe 4×4 luma intra mode tree.</summary>
    private static ReadOnlySpan<sbyte> Subblocks => [0, 0x02, -1, 0x04, -0x02, 0x06, 0x08, 0x0C, -0x03, 0x0A, -0x05, -0x06, -0x04, 0x0E, -0x07, 0x10, -0x08, -0x09];

    /// <summary>Gets the fixed interframe 4×4 intra mode probabilities.</summary>
    private static ReadOnlySpan<byte> SubblockProbabilities => [0x78, 0x5A, 0x4F, 0x85, 0x57, 0x55, 0x50, 0x6F, 0x97];

    /// <summary>Reads the macroblock luma mode and, when signaled, its sixteen subblock modes.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="entropy">The current frame's adaptive probabilities.</param>
    /// <param name="neighbors">The previously decoded contexts beside the current block.</param>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <returns>The decoded luma prediction mode.</returns>
    internal static Vp8BlockMode ReadLuma(scoped ref Vp8Boolean bits, scoped Vp8VideoEntropy entropy, scoped Vp8NeighborState neighbors, bool key)
    {
        if (key)
        {
            return Vp8Modes.ReadLuma(ref bits, neighbors.TopModes, neighbors.LeftModes, neighbors.Subblocks);
        }

        var mode = (Vp8BlockMode)bits.Symbol(Luma, entropy.Luma, 0);
        if (mode == Vp8BlockMode.Subblocks)
        {
            var subblocks = neighbors.Subblocks;
            for (var index = 0; index < subblocks.Length; index++)
            {
                subblocks[index] = (Vp8BlockMode)bits.Symbol(Subblocks, SubblockProbabilities, 0);
            }
        }

        return mode;
    }

    /// <summary>Reads the prediction mode shared by both chroma blocks.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="entropy">The current frame's adaptive probabilities.</param>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <returns>The decoded chroma prediction mode.</returns>
    internal static Vp8BlockMode ReadChroma(scoped ref Vp8Boolean bits, scoped Vp8VideoEntropy entropy, bool key) => key
        ? Vp8Modes.ReadChroma(ref bits)
        : (Vp8BlockMode)bits.Symbol(Chroma, entropy.Chroma, 0);
}
