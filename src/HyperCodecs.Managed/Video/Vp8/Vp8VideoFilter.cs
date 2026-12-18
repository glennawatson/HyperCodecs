// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Applies per-block RFC 6386 §15 loop-filter limits to the reconstructed picture.</summary>
internal static class Vp8VideoFilter
{
    /// <summary>The packed marker enabling filtering within a macroblock.</summary>
    internal const byte FilterInside = 0x40;

    /// <summary>The mask that extracts the strength from the packed edge flags.</summary>
    private const int StrengthMask = FilterInside - 1;

    /// <summary>The edge length of a macroblock in the current grid.</summary>
    private const int Edge = Vp8Decode.MacroblockEdge;

    /// <summary>The sharpness at which thresholds shift by two bits.</summary>
    private const int HighSharpness = 4;

    /// <summary>The threshold ceiling before subtracting sharpness.</summary>
    private const int SharpnessBias = 9;

    /// <summary>The threshold scaling shift for high sharpness.</summary>
    private const int HighSharpnessShift = 2;

    /// <summary>The loop-filter level at the first keyframe variance threshold.</summary>
    private const int MediumVariance = 15;

    /// <summary>The next interframe variance threshold.</summary>
    private const int InterVariance = 20;

    /// <summary>The loop-filter level at the highest variance threshold.</summary>
    private const int HighVariance = 40;

    /// <summary>The extra strength allowance on macroblock boundaries.</summary>
    private const int MacroEdgeBias = 4;

    /// <summary>Filters the complete reconstruction in scan order without feeding filtered pixels into intra prediction.</summary>
    /// <param name="planes">The padded luma and chroma reconstruction planes.</param>
    /// <param name="filter">The current frame's loop-filter settings.</param>
    /// <param name="levels">The packed strengths and flags in macroblock order.</param>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <param name="cancellationToken">Cancels processing between macroblock rows.</param>
    internal static void Apply(scoped Vp8Planes planes, Vp8VideoFilterState filter, ReadOnlySpan<byte> levels, bool key, CancellationToken cancellationToken)
    {
        var index = 0;
        for (var y = 0; y < planes.LumaRows; y += Edge)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < planes.LumaStride; x += Edge)
            {
                var packed = levels[index];
                index++;
                var level = packed & StrengthMask;
                if (level == 0)
                {
                    continue;
                }

                var limits = Limits(level, filter.Sharpness, key);
                Vp8LoopFilter.ApplyMacroblock(planes, x, y, limits, filter.Simple, (packed & FilterInside) != 0);
            }
        }
    }

    /// <summary>Resolves the filter thresholds from level, sharpness and frame type.</summary>
    /// <param name="level">The resolved loop-filter strength.</param>
    /// <param name="sharpness">The adjustment used to narrow the loop-filter thresholds.</param>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <returns>The thresholds for filtering a macroblock and its internal edges.</returns>
    private static Vp8LoopFilterLimits Limits(int level, int sharpness, bool key)
    {
        var interior = level;
        if (sharpness != 0)
        {
            var reduction = sharpness > HighSharpness ? HighSharpnessShift : 1;
            interior = Math.Max(1, Math.Min(level >> reduction, SharpnessBias - sharpness));
        }

        var variance = (level >= MediumVariance ? 1 : 0) + (level >= HighVariance ? 1 : 0) + (!key && level >= InterVariance ? 1 : 0);
        var subblock = (level << 1) + interior;
        return new(subblock + MacroEdgeBias, subblock, interior, variance);
    }
}
