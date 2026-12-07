// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The two contributors along a resampling axis and the weight of the second.</summary>
/// <param name="First">The lower input coordinate after extending the edge pixels.</param>
/// <param name="Second">The upper input coordinate after extending the edge pixels.</param>
/// <param name="Weight">The contribution of the upper input coordinate.</param>
internal readonly record struct BilinearSample(int First, int Second, float Weight)
{
    /// <summary>Maps an output pixel centre to its input neighbours.</summary>
    /// <param name="offset">The output column or row index.</param>
    /// <param name="input">The input axis length.</param>
    /// <param name="output">The output axis length.</param>
    /// <returns>The two contributors, with edge extension.</returns>
    internal static BilinearSample Locate(int offset, int input, int output)
    {
        const int Twice = 2;
        var denominator = Twice * (long)output;
        var numerator = (((Twice * (long)offset) + 1) * input) - output;
        if (numerator <= 0)
        {
            return default;
        }

        var last = input - 1;
        if (numerator >= last * denominator)
        {
            return new(last, last, 0);
        }

        var first = (int)Math.DivRem(numerator, denominator, out var remainder);
        return new(first, first + 1, (float)((double)remainder / denominator));
    }
}
