// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Filters one line of samples across a block edge (clauses 8.7.2.2 to 8.7.2.4 of ITU-T H.264).</summary>
internal static class H264FullDeblockFilter
{
    /// <summary>The weight of a sample that counts twice, and the distance in samples to the second sample from the edge.</summary>
    private const int Twice = 2;

    /// <summary>The weight of a sample that counts three times, and the distance in samples to the third sample from the edge.</summary>
    private const int Thrice = 3;

    /// <summary>The distance in samples to the fourth sample from the edge, and the rounding of the strong filter.</summary>
    private const int Fourfold = 4;

    /// <summary>The highest index of the threshold tables.</summary>
    private const int MaxIndex = 51;

    /// <summary>The bit depth at which the thresholds have their table values.</summary>
    private const int BaseDepth = 8;

    /// <summary>The number of bits the difference of samples across the edge is shifted by in the filter of weak edges.</summary>
    private const int WeakShift = 3;

    /// <summary>The rounding of the filter of weak edges.</summary>
    private const int WeakRounding = 4;

    /// <summary>Works out the thresholds for an edge.</summary>
    /// <param name="averageQuantiser">The average of the quantiser parameters of the blocks on both sides.</param>
    /// <param name="offsetAlpha">The offset of the slice for alpha.</param>
    /// <param name="offsetBeta">The offset of the slice for beta.</param>
    /// <param name="strength">The boundary strength, 1 to 4.</param>
    /// <param name="bitDepth">The bit depth of the samples.</param>
    /// <param name="chromaStyle">Whether the edge is filtered the way chroma edges are.</param>
    /// <returns>The limits, with a zero alpha when the edge is not filtered.</returns>
    internal static H264FullDeblockLimits LimitsFor(int averageQuantiser, int offsetAlpha, int offsetBeta, int strength, int bitDepth, bool chromaStyle)
    {
        var indexA = Math.Clamp(averageQuantiser + offsetAlpha, 0, MaxIndex);
        var indexB = Math.Clamp(averageQuantiser + offsetBeta, 0, MaxIndex);
        var shift = bitDepth - BaseDepth;
        var clipRow = strength < H264FullStrength.Strongest ? ((strength - 1) * H264DeblockTables.IndexCount) + indexA : -1;
        var baseClip = clipRow >= 0 ? H264DeblockTables.ClippingThresholdZero[clipRow] << shift : 0;
        return new(H264DeblockTables.Alpha[indexA] << shift, H264DeblockTables.Beta[indexB] << shift, clipRow, baseClip, chromaStyle, (1 << bitDepth) - 1);
    }

    /// <summary>Filters the samples across an edge at one position.</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="q0">The index of the first sample after the edge.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="limits">The thresholds.</param>
    internal static void Line(ushort[] samples, int q0, int across, H264FullDeblockLimits limits)
    {
        var p0 = samples[q0 - across];
        var p1 = samples[q0 - (Twice * across)];
        var qv0 = samples[q0];
        var q1 = samples[q0 + across];
        if (Math.Abs(p0 - qv0) >= limits.Alpha || Math.Abs(p1 - p0) >= limits.Beta || Math.Abs(q1 - qv0) >= limits.Beta)
        {
            return;
        }

        if (limits.ClipRow < 0)
        {
            Strong(samples, q0, across, limits);
            return;
        }

        Weak(samples, q0, across, limits);
    }

    /// <summary>Filters an edge of strength 4.</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="q0">The index of the first sample after the edge.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="limits">The thresholds.</param>
    private static void Strong(ushort[] samples, int q0, int across, H264FullDeblockLimits limits)
    {
        var p0 = samples[q0 - across];
        var p1 = samples[q0 - (Twice * across)];
        var qv0 = samples[q0];
        var q1 = samples[q0 + across];
        var small = Math.Abs(p0 - qv0) < ((limits.Alpha >> 2) + Twice);
        if (!limits.ChromaStyle && small && Math.Abs(samples[q0 - (Thrice * across)] - p0) < limits.Beta)
        {
            var p2 = samples[q0 - (Thrice * across)];
            var p3 = samples[q0 - (Fourfold * across)];
            samples[q0 - across] = (ushort)((p2 + (Twice * p1) + (Twice * p0) + (Twice * qv0) + q1 + Fourfold) >> 3);
            samples[q0 - (Twice * across)] = (ushort)((p2 + p1 + p0 + qv0 + Twice) >> 2);
            samples[q0 - (Thrice * across)] = (ushort)(((Twice * p3) + (Thrice * p2) + p1 + p0 + qv0 + Fourfold) >> 3);
        }
        else
        {
            samples[q0 - across] = (ushort)(((Twice * p1) + p0 + q1 + Twice) >> 2);
        }

        if (!limits.ChromaStyle && small && Math.Abs(samples[q0 + (Twice * across)] - qv0) < limits.Beta)
        {
            var q2 = samples[q0 + (Twice * across)];
            var q3 = samples[q0 + (Thrice * across)];
            samples[q0] = (ushort)((p1 + (Twice * p0) + (Twice * qv0) + (Twice * q1) + q2 + Fourfold) >> 3);
            samples[q0 + across] = (ushort)((p0 + qv0 + q1 + q2 + Twice) >> 2);
            samples[q0 + (Twice * across)] = (ushort)(((Twice * q3) + (Thrice * q2) + q1 + qv0 + p0 + Fourfold) >> 3);
        }
        else
        {
            samples[q0] = (ushort)(((Twice * q1) + qv0 + p1 + Twice) >> 2);
        }
    }

    /// <summary>Filters an edge of strength 1 to 3.</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="q0">The index of the first sample after the edge.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="limits">The thresholds.</param>
    private static void Weak(ushort[] samples, int q0, int across, H264FullDeblockLimits limits)
    {
        var p0 = samples[q0 - across];
        var p1 = samples[q0 - (Twice * across)];
        var qv0 = samples[q0];
        var q1 = samples[q0 + across];
        var clippingThreshold = limits.BaseClip;
        var p2 = limits.ChromaStyle ? 0 : samples[q0 - (Thrice * across)];
        var q2 = limits.ChromaStyle ? 0 : samples[q0 + (Twice * across)];
        var beforeSpread = Math.Abs(p2 - p0);
        var afterSpread = Math.Abs(q2 - qv0);
        if (limits.ChromaStyle)
        {
            clippingThreshold++;
        }
        else
        {
            clippingThreshold += (beforeSpread < limits.Beta ? 1 : 0) + (afterSpread < limits.Beta ? 1 : 0);
        }

        var delta = Math.Clamp((((qv0 - p0) << 2) + (p1 - q1) + WeakRounding) >> WeakShift, -clippingThreshold, clippingThreshold);
        samples[q0 - across] = (ushort)Math.Clamp(p0 + delta, 0, limits.Maximum);
        samples[q0] = (ushort)Math.Clamp(qv0 - delta, 0, limits.Maximum);
        if (limits.ChromaStyle)
        {
            return;
        }

        var baseClip = limits.BaseClip;
        var average = (p0 + qv0 + 1) >> 1;
        if (beforeSpread < limits.Beta)
        {
            samples[q0 - (Twice * across)] = (ushort)(p1 + Math.Clamp((p2 + average - (p1 << 1)) >> 1, -baseClip, baseClip));
        }

        if (afterSpread < limits.Beta)
        {
            samples[q0 + across] = (ushort)(q1 + Math.Clamp((q2 + average - (q1 << 1)) >> 1, -baseClip, baseClip));
        }
    }
}
