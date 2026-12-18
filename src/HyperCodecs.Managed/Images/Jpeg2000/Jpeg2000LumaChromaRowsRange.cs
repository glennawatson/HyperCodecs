// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Maps one native channel to full-range byte units without rounding.</summary>
/// <param name="Maximum">The highest unsigned native code.</param>
/// <param name="Center">Zero for luma or the unsigned chroma midpoint.</param>
/// <param name="Scale">The conversion from native code units to display byte units.</param>
[DebuggerDisplay("{Maximum}, center {Center}, scale {Scale}")]
internal readonly record struct Jpeg2000LumaChromaRowsRange(long Maximum, long Center, float Scale)
{
    /// <summary>Derives the native midpoint and scale without first quantizing to eight bits.</summary>
    /// <param name="channel">The decoded channel after any palette mapping.</param>
    /// <param name="chroma">Whether to centre a chroma channel.</param>
    /// <returns>The normalizer for the selected channel.</returns>
    internal static Jpeg2000LumaChromaRowsRange Create(Jpeg2000RowChannel channel, bool chroma)
    {
        var maximum = channel.Maximum;
        return new(maximum, chroma ? (maximum + 1) >> 1 : 0, byte.MaxValue / (float)maximum);
    }

    /// <summary>Removes associated opacity and maps the original sample into display units.</summary>
    /// <param name="sample">The original unsigned sample.</param>
    /// <param name="unassociate">One or the inverse opacity.</param>
    /// <returns>The sample in byte units, signed for chroma.</returns>
    internal float Normalize(ulong sample, float unassociate) => (MathF.Min(Maximum, sample * unassociate) - Center) * Scale;
}
