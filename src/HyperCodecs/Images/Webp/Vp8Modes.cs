// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>Decodes keyframe intra prediction modes.</summary>
internal static class Vp8Modes
{
    /// <summary>The count of subblocks along the edge of a luma macroblock.</summary>
    internal const int BlocksPerEdge = 4;

    /// <summary>The number of subblock prediction modes.</summary>
    private const int ModeCount = 10;

    /// <summary>The number of probabilities used to decode a subblock mode.</summary>
    private const int ModeBranches = ModeCount - 1;

    /// <summary>Gets the fixed luma tree probabilities for a keyframe.</summary>
    internal static ReadOnlySpan<byte> LumaProbabilities => [0x91, 0x9C, 0xA3, 0x80];

    /// <summary>Gets the fixed chroma tree probabilities for a keyframe.</summary>
    internal static ReadOnlySpan<byte> ChromaProbabilities => [0x8E, 0x72, 0xB7];

    /// <summary>Gets the luma tree for keyframes, mapped to the subblock mode numbering.</summary>
    private static ReadOnlySpan<sbyte> LumaTree => [-0x0A, 0x02, 0x04, 0x06, 0x00, -0x02, -0x03, -0x01];

    /// <summary>Gets the chroma tree for keyframes, mapped to the subblock mode numbering.</summary>
    private static ReadOnlySpan<sbyte> ChromaTree => [0x00, 0x02, -0x02, 0x04, -0x03, -0x01];

    /// <summary>Gets the tree for an individual intra subblock mode.</summary>
    private static ReadOnlySpan<sbyte> SubblockTree =>
        [0x00, 0x02, -0x01, 0x04, -0x02, 0x06, 0x08, 0x0C, -0x03, 0x0A, -0x05, -0x06, -0x04, 0x0E, -0x07, 0x10, -0x08, -0x09];

    /// <summary>Reads a luma mode and the optional individual subblock modes.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <param name="above">The subblock modes for the top neighbors, updated for the next row.</param>
    /// <param name="left">The subblock modes for the left neighbors, updated for the next column.</param>
    /// <param name="subblocks">The individually coded modes if subblock prediction is used.</param>
    /// <returns>The luma macroblock mode.</returns>
    internal static Vp8BlockMode ReadLuma(
        scoped ref Vp8Boolean bits,
        scoped Span<Vp8BlockMode> above,
        scoped Span<Vp8BlockMode> left,
        scoped Span<Vp8BlockMode> subblocks)
    {
        var mode = (Vp8BlockMode)bits.Symbol(LumaTree, LumaProbabilities, 0);
        if (mode == Vp8BlockMode.Subblocks)
        {
            ReadSubblocks(ref bits, above, left, subblocks);
        }
        else
        {
            above.Fill(mode);
            left.Fill(mode);
        }

        return mode;
    }

    /// <summary>Reads the mode for both chroma blocks.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <returns>The chroma prediction mode.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vp8BlockMode ReadChroma(scoped ref Vp8Boolean bits) => (Vp8BlockMode)bits.Symbol(ChromaTree, ChromaProbabilities, 0);

    /// <summary>Reads the modes of individually predicted luma subblocks in scan-line order.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <param name="above">The vertical mode contexts.</param>
    /// <param name="left">The horizontal mode contexts.</param>
    /// <param name="subblocks">The 16 predicted subblock modes.</param>
    private static void ReadSubblocks(
        scoped ref Vp8Boolean bits,
        scoped Span<Vp8BlockMode> above,
        scoped Span<Vp8BlockMode> left,
        scoped Span<Vp8BlockMode> subblocks)
    {
        var probabilities = Vp8Tables.ModeProbabilities;
        for (var y = 0; y < BlocksPerEdge; y++)
        {
            for (var x = 0; x < BlocksPerEdge; x++)
            {
                var offset = (((int)above[x] * ModeCount) + (int)left[y]) * ModeBranches;
                var mode = (Vp8BlockMode)bits.Symbol(SubblockTree, probabilities.Slice(offset, ModeBranches), 0);
                subblocks[(y * BlocksPerEdge) + x] = mode;
                above[x] = mode;
                left[y] = mode;
            }
        }
    }
}
