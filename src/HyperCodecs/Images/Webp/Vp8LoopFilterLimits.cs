// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>RFC 6386 §15.4 thresholds for one VP8 keyframe prediction class.</summary>
/// <param name="MacroEdge">The edge difference limit at a macroblock boundary; zero disables the filter.</param>
/// <param name="SubblockEdge">The edge difference limit within a macroblock.</param>
/// <param name="Interior">The maximum difference within either side of a normal filter window.</param>
/// <param name="Variance">The high-edge-variance threshold for a normal filter window.</param>
internal readonly record struct Vp8LoopFilterLimits(int MacroEdge, int SubblockEdge, int Interior, int Variance)
{
    /// <summary>The largest macroblock filter level defined by VP8.</summary>
    private const int MaximumLevel = 63;

    /// <summary>Sharpness levels above this value reduce the interior limit twice.</summary>
    private const int HighSharpness = 4;

    /// <summary>The maximum sharpness-adjusted threshold before subtracting sharpness.</summary>
    private const int SharpnessBias = 9;

    /// <summary>The number of bits to shift the interior limit at high sharpness.</summary>
    private const int HighSharpnessShift = 2;

    /// <summary>The smallest filter level giving a variance threshold of one.</summary>
    private const int MediumVarianceLevel = 15;

    /// <summary>The smallest filter level giving a keyframe variance threshold of two.</summary>
    private const int HighVarianceLevel = 40;

    /// <summary>The largest high-edge-variance threshold for a keyframe.</summary>
    private const int MaximumKeyframeVariance = 2;

    /// <summary>The macroblock edge limit increases the subblock limit by this amount.</summary>
    private const int MacroEdgeBias = 4;

    /// <summary>Calculates the limits after applying the intra reference and prediction mode deltas.</summary>
    /// <param name="settings">The keyframe settings.</param>
    /// <param name="subblockMode">Whether the luma subblocks are predicted independently.</param>
    /// <returns>The filter limits, or zero limits when the adjusted strength disables filtering.</returns>
    internal static Vp8LoopFilterLimits Create(Vp8LoopFilterSettings settings, bool subblockMode)
    {
        var level = Math.Clamp(settings.Level + settings.IntraDelta + (subblockMode ? settings.SubblockDelta : 0), 0, MaximumLevel);
        if (settings.Level == 0 || level == 0)
        {
            return default;
        }

        var interior = InteriorLimit(level, settings.Sharpness);
        var edge = (level << 1) + interior;
        var variance = level switch
        {
            >= HighVarianceLevel => MaximumKeyframeVariance,
            >= MediumVarianceLevel => 1,
            _ => 0,
        };
        return new(edge + MacroEdgeBias, edge, interior, variance);
    }

    /// <summary>Applies the sharpness reduction and cap without allowing a zero interior limit.</summary>
    /// <param name="level">The adjusted filter level.</param>
    /// <param name="sharpness">The frame sharpness.</param>
    /// <returns>The interior difference limit.</returns>
    private static int InteriorLimit(int level, int sharpness)
    {
        if (sharpness == 0)
        {
            return level;
        }

        var shift = sharpness > HighSharpness ? HighSharpnessShift : 1;
        return Math.Max(1, Math.Min(level >> shift, SharpnessBias - sharpness));
    }
}
