// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Maps Annex D coding passes to the segment boundaries used by packet headers and entropy decoding.</summary>
internal static class Jpeg2000CodingPasses
{
    /// <summary>The number of passes in each bit plane after the first.</summary>
    internal const int PassesPerPlane = 3;

    /// <summary>The number of MQ-coded passes before a bypass pass is possible (T.800 Table D.9).</summary>
    private const int InitialArithmeticPasses = 10;

    /// <summary>The remainder of the refinement pass when its index is divided by three.</summary>
    private const int Refinement = 2;

    /// <summary>Finds the arithmetic or raw codeword segment that contains a coding pass.</summary>
    /// <param name="style">The signalled code-block style.</param>
    /// <param name="pass">The zero-based pass index.</param>
    /// <returns>The first pass in the same segment.</returns>
    internal static int SegmentStart(Jpeg2000BlockStyle style, int pass)
    {
        if ((style & Jpeg2000HighThroughputCoding.Style) != 0)
        {
            return (uint)pass % PassesPerPlane == Refinement ? pass - 1 : pass;
        }

        if ((style & Jpeg2000BlockStyle.TerminateEachPass) != 0)
        {
            return pass;
        }

        if ((style & Jpeg2000BlockStyle.Bypass) == 0 || pass < InitialArithmeticPasses)
        {
            return 0;
        }

        return (uint)pass % PassesPerPlane == Refinement ? pass - 1 : pass;
    }

    /// <summary>Limits the next packet contribution to the end of its codeword segment (T.800 B.10.7.2).</summary>
    /// <param name="style">The signalled code-block style.</param>
    /// <param name="pass">The zero-based first contributed pass.</param>
    /// <param name="available">The number of new passes remaining in this packet.</param>
    /// <returns>The number of consecutive added passes before the next termination or packet boundary.</returns>
    internal static int SegmentPasses(Jpeg2000BlockStyle style, int pass, int available)
    {
        if ((style & Jpeg2000HighThroughputCoding.Style) != 0)
        {
            return (uint)pass % PassesPerPlane == 1 ? Math.Min(available, Refinement) : 1;
        }

        if ((style & Jpeg2000BlockStyle.TerminateEachPass) != 0)
        {
            return 1;
        }

        if ((style & Jpeg2000BlockStyle.Bypass) == 0)
        {
            return available;
        }

        if (pass < InitialArithmeticPasses)
        {
            return Math.Min(available, InitialArithmeticPasses - pass);
        }

        return (uint)pass % PassesPerPlane == 1 ? Math.Min(available, Refinement) : 1;
    }

    /// <summary>Tests whether a propagation or refinement pass bypasses MQ coding (T.800 D.6).</summary>
    /// <param name="style">The signalled code-block style.</param>
    /// <param name="pass">The zero-based pass index.</param>
    /// <returns>Whether the symbols are read directly from the bit stream.</returns>
    internal static bool IsRaw(Jpeg2000BlockStyle style, int pass) =>
        (style & Jpeg2000BlockStyle.Bypass) != 0 && pass >= InitialArithmeticPasses && pass % PassesPerPlane != 0;

    /// <summary>Checks whether this cleanup pass terminates its MQ segment (T.800 Tables D.8 and D.9).</summary>
    /// <param name="style">The signalled code-block style.</param>
    /// <param name="pass">The zero-based cleanup-pass index.</param>
    /// <param name="plane">The cleanup pass's bit-plane index.</param>
    /// <returns>Whether the segment has an encoder termination rather than a possible quality cut.</returns>
    internal static bool IsTerminatedCleanup(Jpeg2000BlockStyle style, int pass, int plane) =>
        plane == 0 || (style & Jpeg2000BlockStyle.TerminateEachPass) != 0
        || ((style & Jpeg2000BlockStyle.Bypass) != 0 && pass >= InitialArithmeticPasses - 1);

    /// <summary>Finds the bit-plane index represented by the indicated pass.</summary>
    /// <param name="bitPlanes">The code-block's significant bit planes.</param>
    /// <param name="pass">The zero-based pass index.</param>
    /// <returns>The zero-based magnitude plane counted from the least significant end.</returns>
    internal static int Plane(int bitPlanes, int pass) => bitPlanes - 1 - ((pass + Refinement) / PassesPerPlane);

    /// <summary>Counts the coding passes through the cleanup of the last included bit plane (T.800 D.3).</summary>
    /// <param name="planes">The included bit planes.</param>
    /// <returns>The initial cleanup followed by three passes per remaining plane.</returns>
    internal static int Count(int planes) => planes == 0 ? 0 : 1 + ((planes - 1) * PassesPerPlane);
}
