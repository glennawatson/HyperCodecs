// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Converts transform coefficients to signed H.263 levels.</summary>
internal static class H263QuantizedBlock
{
    /// <summary>The largest magnitude of a baseline escaped level.</summary>
    private const int MaximumLevel = sbyte.MaxValue;

    /// <summary>Quantizes the coded coefficients and records the last one that survives.</summary>
    /// <param name="levels">The transformed samples, updated in place.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="start">The first coefficient to quantize, in zigzag order.</param>
    /// <param name="modifiedQuantization">Whether Annex T allows extended levels.</param>
    /// <returns>The last nonzero zigzag position or -1 when no coded coefficient survives.</returns>
    internal static int Quantize(Span<int> levels, int quantizer, int start, bool modifiedQuantization)
    {
        var step = quantizer << 1;
        var maximum = modifiedQuantization ? MaximumModifiedLevel(quantizer, step) : MaximumLevel;
        var last = -1;
        var zigzag = JpegDiscreteCosineTransformOrder.Zigzag;
        for (var index = start; index < zigzag.Length; index++)
        {
            var position = zigzag[index];
            var value = Math.Clamp(levels[position] / step, -maximum, maximum);
            levels[position] = value;
            last = value == 0 ? last : index;
        }

        return last;
    }

    /// <summary>Finds the largest level allowed by the escape syntax and reconstruction bound.</summary>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="step">The full quantization step.</param>
    /// <returns>The symmetric limit on the level.</returns>
    private static int MaximumModifiedLevel(int quantizer, int step)
    {
        const int MaximumExtendedLevel = 1_023;
        var reconstructionBound = (H263ModifiedQuantization.ReconstructionLimit - quantizer - (quantizer & 1)) / step;
        var syntaxBound = quantizer < H263ModifiedQuantization.ExtendedLevelQuantizerLimit ? MaximumExtendedLevel : MaximumLevel;
        return Math.Min(reconstructionBound, syntaxBound);
    }
}
