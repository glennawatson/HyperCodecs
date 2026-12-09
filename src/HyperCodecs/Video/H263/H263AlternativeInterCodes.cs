// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Determines whether an inter block qualifies for the Annex S alternative table.</summary>
internal static class H263AlternativeInterCodes
{
    /// <summary>Checks whether Table I.2 saves bits and would overrun the block when read under Table 16.</summary>
    /// <param name="block">The quantized inter coefficients in natural order.</param>
    /// <param name="last">The final nonzero coefficient in zigzag order.</param>
    /// <returns>Whether to use Table I.2 for this block.</returns>
    internal static bool IsShorter(ReadOnlySpan<int> block, int last)
    {
        var scan = JpegDiscreteCosineTransformOrder.Zigzag;
        var standardBits = 0;
        var alternativeBits = 0;
        var positionsUnderStandardTable = 0;
        var run = 0;
        for (var index = 0; index <= last; index++)
        {
            var level = block[scan[index]];
            if (level == 0)
            {
                run++;
                continue;
            }

            var endsBlock = index == last;
            var standardCode = H263CoefficientCodes.Find(run, level, endsBlock);
            var alternativeCode = H263AdvancedIntraCodes.Find(run, level, endsBlock);
            standardBits += H263CoefficientWriter.EventBitCount(standardCode, level);
            alternativeBits += H263CoefficientWriter.EventBitCount(alternativeCode, level);
            var runUnderStandardTable = alternativeCode == 0 ? run : (int)(alternativeCode >> H263CoefficientCodes.StandardRunShift);
            positionsUnderStandardTable += runUnderStandardTable + 1;
            run = 0;
        }

        return positionsUnderStandardTable > JpegDiscreteCosineTransformOrder.Coefficients && alternativeBits < standardBits;
    }
}
