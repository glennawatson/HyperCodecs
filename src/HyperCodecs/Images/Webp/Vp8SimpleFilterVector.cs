// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Webp;

/// <summary>Filters the sixteen disjoint sample segments across a horizontal luma edge.</summary>
internal static class Vp8SimpleFilterVector
{
    /// <summary>Applies the RFC 6386 §15.2 simple adjustment to a contiguous luma edge.</summary>
    /// <param name="pixels">The reconstructed luma plane.</param>
    /// <param name="edge">A horizontal edge covering one luma macroblock.</param>
    /// <param name="limit">The edge difference threshold.</param>
    internal static void Apply(Span<byte> pixels, Vp8FilterEdge edge, int limit)
    {
        var start = edge.Start;
        var step = edge.Across;
        var before = start - step;
        var secondBefore = Vector128.LoadUnsafe(ref pixels[before - step]);
        var closestBefore = Vector128.LoadUnsafe(ref pixels[before]);
        var closestAfter = Vector128.LoadUnsafe(ref pixels[start]);
        var secondAfter = Vector128.LoadUnsafe(ref pixels[start + step]);

        FilterHalf(
            Vector128.WidenLower(secondBefore).AsInt16(),
            Vector128.WidenLower(closestBefore).AsInt16(),
            Vector128.WidenLower(closestAfter).AsInt16(),
            Vector128.WidenLower(secondAfter).AsInt16(),
            limit,
            out var beforeLow,
            out var afterLow);
        FilterHalf(
            Vector128.WidenUpper(secondBefore).AsInt16(),
            Vector128.WidenUpper(closestBefore).AsInt16(),
            Vector128.WidenUpper(closestAfter).AsInt16(),
            Vector128.WidenUpper(secondAfter).AsInt16(),
            limit,
            out var beforeHigh,
            out var afterHigh);

        Vector128.Narrow(beforeLow, beforeHigh).StoreUnsafe(ref pixels[before]);
        Vector128.Narrow(afterLow, afterHigh).StoreUnsafe(ref pixels[start]);
    }

    /// <summary>Uses sixteen-bit lanes to preserve unsigned differences and the signed intermediate clamp.</summary>
    /// <param name="secondBefore">The second samples before the edge.</param>
    /// <param name="nearestBefore">The closest samples before the edge.</param>
    /// <param name="nearestAfter">The closest samples after the edge.</param>
    /// <param name="secondAfter">The second samples after the edge.</param>
    /// <param name="limit">The edge difference threshold.</param>
    /// <param name="before">The adjusted closest samples before the edge.</param>
    /// <param name="after">The adjusted closest samples after the edge.</param>
    private static void FilterHalf(
        Vector128<short> secondBefore,
        Vector128<short> nearestBefore,
        Vector128<short> nearestAfter,
        Vector128<short> secondAfter,
        int limit,
        out Vector128<ushort> before,
        out Vector128<ushort> after)
    {
        var center = nearestAfter - nearestBefore;
        var outer = secondBefore - secondAfter;
        var score = (Vector128.Abs(center) << 1) + (Vector128.Abs(outer) >> 1);
        var enabled = Vector128.LessThanOrEqual(score, Vector128.Create((short)limit));
        var correction = ClampSigned(ClampSigned(outer) + (Vector128.Create((short)Vp8LoopFilterKernel.CenterWeight) * center));
        var back = ClampSigned(correction + Vector128.Create((short)Vp8LoopFilterKernel.BeforeBias)) >> Vp8LoopFilterKernel.NarrowShift;
        var forward = ClampSigned(correction + Vector128.Create((short)Vp8LoopFilterKernel.AfterBias)) >> Vp8LoopFilterKernel.NarrowShift;
        before = Vector128.ConditionalSelect(enabled, ClampUnsigned(nearestBefore + back), nearestBefore).AsUInt16();
        after = Vector128.ConditionalSelect(enabled, ClampUnsigned(nearestAfter - forward), nearestAfter).AsUInt16();
    }

    /// <summary>Clips each arithmetic correction to the signed sample range.</summary>
    /// <param name="value">The unbounded corrections.</param>
    /// <returns>The signed saturated corrections.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> ClampSigned(Vector128<short> value) =>
        Vector128.Min(Vector128.Max(value, Vector128.Create((short)sbyte.MinValue)), Vector128.Create((short)sbyte.MaxValue));

    /// <summary>Clips the resulting samples to the unsigned sample range.</summary>
    /// <param name="value">The unbounded samples.</param>
    /// <returns>The clipped samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> ClampUnsigned(Vector128<short> value) =>
        Vector128.Min(Vector128.Max(value, Vector128<short>.Zero), Vector128.Create((short)byte.MaxValue));
}
