// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The scale a coefficient level takes when its variable-length code is read: the H.263 inter dequantisation folded into the read, or the identity.</summary>
/// <param name="Multiplier">What a level is multiplied by.</param>
/// <param name="Addend">What is added to the size of a level after the multiplication.</param>
internal readonly record struct Mpeg4Scaling(int Multiplier, int Addend)
{
    /// <summary>Gets the scaling that leaves a level as it was coded.</summary>
    internal static Mpeg4Scaling Identity => new(1, 0);

    /// <summary>Creates the H.263 inter scaling for a quantiser.</summary>
    /// <param name="quantiser">The quantiser, from 1 to 31.</param>
    /// <returns>The scaling.</returns>
    internal static Mpeg4Scaling ForQuantiser(int quantiser) => new(quantiser << 1, (quantiser - 1) | 1);

    /// <summary>Scales a level and gives it its sign.</summary>
    /// <param name="level">The size of the level.</param>
    /// <param name="negative">Whether the level is negative.</param>
    /// <returns>The scaled signed level.</returns>
    internal int Apply(int level, bool negative)
    {
        var scaled = (level * Multiplier) + Addend;
        return negative ? -scaled : scaled;
    }

    /// <summary>Scales a signed level that an escape code carries, then limits it to 12 bits.</summary>
    /// <param name="level">The signed level.</param>
    /// <returns>The scaled level.</returns>
    internal int ApplyEscaped(int level)
    {
        var scaled = level > 0 ? (level * Multiplier) + Addend : (level * Multiplier) - Addend;
        return Math.Clamp(scaled, Mpeg4Constants.MinimumCoefficient, Mpeg4Constants.MaximumCoefficient);
    }
}
