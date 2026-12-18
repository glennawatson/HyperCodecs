// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The four luma vectors of an Annex F macroblock, in their transmission order.</summary>
/// <param name="TopLeft">The upper left block's vector.</param>
/// <param name="TopRight">The upper right block's vector.</param>
/// <param name="BottomLeft">The lower left block's vector.</param>
/// <param name="BottomRight">The lower right block's vector.</param>
internal readonly record struct H263LumaMotion(
    H263MotionVector TopLeft,
    H263MotionVector TopRight,
    H263MotionVector BottomLeft,
    H263MotionVector BottomRight)
{
    /// <summary>The raster-order index of the lower left block.</summary>
    private const int BottomLeftIndex = 2;

    /// <summary>The half-luma-pixel positions per full chroma pixel across four vectors.</summary>
    private const int ChromaShift = 4;

    /// <summary>The fractional residue mask for Table F.1.</summary>
    private const int ChromaRemainderMask = (1 << ChromaShift) - 1;

    /// <summary>Repeats a single transmitted displacement in all four luma blocks.</summary>
    /// <param name="vector">The vector transmitted for the whole macroblock.</param>
    /// <returns>The four equal displacements.</returns>
    internal static H263LumaMotion FromSingle(H263MotionVector vector) => new(vector, vector, vector, vector);

    /// <summary>Gets one vector using the raster-order luma block index.</summary>
    /// <param name="index">The block index from zero through three.</param>
    /// <returns>The vector for the selected block.</returns>
    internal H263MotionVector Block(int index) => index switch
    {
        0 => TopLeft,
        1 => TopRight,
        BottomLeftIndex => BottomLeft,
        _ => BottomRight,
    };

    /// <summary>Derives the shared chroma motion vector in half-chroma-pixel units.</summary>
    /// <returns>The displacement for both chroma blocks.</returns>
    internal H263MotionVector GetChroma() => new(
        RoundChroma(TopLeft.X + TopRight.X + BottomLeft.X + BottomRight.X),
        RoundChroma(TopLeft.Y + TopRight.Y + BottomLeft.Y + BottomRight.Y));

    /// <summary>Rounds one component of the summed luma motion according to Table F.1.</summary>
    /// <param name="sum">The sum of four half-luma-pixel components.</param>
    /// <returns>The rounded half-chroma-pixel displacement.</returns>
    private static int RoundChroma(int sum)
    {
        ReadOnlySpan<byte> roundedFractions = [0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2];
        return ((sum >> ChromaShift) << 1) + roundedFractions[sum & ChromaRemainderMask];
    }
}
