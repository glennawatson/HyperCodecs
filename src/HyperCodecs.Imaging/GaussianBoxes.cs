// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The three box averages Filter Effects 9.14 gives for a Gaussian of a standard deviation of 2 or more.</summary>
/// <param name="First">The first box.</param>
/// <param name="Second">The second box.</param>
/// <param name="Third">The third box.</param>
[DebuggerDisplay("GaussianBoxes First {First}, Second {Second}, Third {Third}")]
internal readonly record struct GaussianBoxes(BoxReach First, BoxReach Second, BoxReach Third)
{
    /// <summary>The smallest standard deviation the boxes stand in for.</summary>
    internal const float SmallestDeviation = 2;

    /// <summary>The factor 3 × √(2π) ÷ 4 that turns a standard deviation into a box size.</summary>
    private const double SizeFactor = 1.8799712059732503;

    /// <summary>Added before taking the floor so the size rounds to nearest.</summary>
    private const double Half = 0.5;

    /// <summary>
    /// Gets the boxes for a standard deviation: three centred boxes of size d when d is odd; otherwise two boxes of size d, the first
    /// centred between each pixel and the one before it and the second between it and the one after, then a centred box of size d + 1.
    /// </summary>
    /// <param name="deviation">The standard deviation, at least <see cref="SmallestDeviation"/>.</param>
    /// <returns>The boxes.</returns>
    internal static GaussianBoxes For(float deviation)
    {
        var size = (int)Math.Floor((deviation * SizeFactor) + Half);
        var half = size >> 1;
        if ((size & 1) == 1)
        {
            var centred = new BoxReach(half, half);
            return new(centred, centred, centred);
        }

        return new(new(half, half - 1), new(half - 1, half), new(half, half));
    }
}
