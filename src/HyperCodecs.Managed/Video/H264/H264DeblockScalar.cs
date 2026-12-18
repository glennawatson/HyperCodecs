// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.H264;

/// <summary>Filters the edges of a macroblock one sample line at a time, for edges the vector filters do not take.</summary>
internal static class H264DeblockScalar
{
    /// <summary>The segments along an edge.</summary>
    private const int Segments = 4;

    /// <summary>The boundary strength of an edge between macroblocks when one side is intra coded.</summary>
    private const int StrongStrength = 4;

    /// <summary>The distance in samples from the edge to the second sample on a side of it.</summary>
    private const int Half = 2;

    /// <summary>The largest sample value.</summary>
    private const int MaxSample = 255;

    /// <summary>The shift that turns the weighted differences into the filter step.</summary>
    private const int DeltaShift = 3;

    /// <summary>The rounding of the filter step.</summary>
    private const int DeltaRound = 4;

    /// <summary>The shift that multiplies a difference by four in the filter step.</summary>
    private const int DifferenceShift = 2;

    /// <summary>The shift that divides alpha by four.</summary>
    private const int AlphaQuarterShift = 2;

    /// <summary>The slack added to the quarter of alpha when choosing the strong filter.</summary>
    private const int StrongSlack = 2;

    /// <summary>The weight of the third sample in the longest strong smoothing of the sample furthest from the edge.</summary>
    private const int ThirdWeight = 3;

    /// <summary>The distance in samples across an edge between the first and fourth sample.</summary>
    private const int Reach = 3;

    /// <summary>Filters the segments of an edge one by one.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="first">The index of q0 in the first sample of the first segment.</param>
    /// <param name="line">How the samples are laid out around the edge, with the length of a segment.</param>
    /// <param name="strengths">The strengths of the four segments.</param>
    /// <param name="limits">The thresholds.</param>
    /// <param name="chroma">Whether the plane is chroma.</param>
    /// <exception cref="InvalidDataException">The edge reaches outside the plane.</exception>
    internal static void FilterSegments(byte[] plane, int first, H264EdgeLine line, ReadOnlySpan<int> strengths, H264EdgeLimits limits, bool chroma)
    {
        for (var segment = 0; segment < Segments; segment++)
        {
            FilterSegment(plane, first + (segment * line.Length * line.Along), line, strengths[segment], limits, chroma);
        }
    }

    /// <summary>Filters the samples along one segment of an edge.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="start">The index of the first sample on the far side of the edge (q0).</param>
    /// <param name="line">How the samples are laid out around the edge.</param>
    /// <param name="strength">The boundary strength, 0 to 4.</param>
    /// <param name="limits">The thresholds.</param>
    /// <param name="chroma">Whether the samples are chroma, which only changes the two samples next to the edge.</param>
    /// <exception cref="InvalidDataException">The edge reaches outside the plane.</exception>
    internal static void FilterSegment(byte[] plane, int start, H264EdgeLine line, int strength, H264EdgeLimits limits, bool chroma)
    {
        if (strength == 0 || limits.Alpha == 0 || limits.Beta == 0)
        {
            return;
        }

        CheckInside(plane.Length, start, line);
        for (var i = 0; i < line.Length; i++)
        {
            var q0 = start + (i * line.Along);
            if (strength < StrongStrength)
            {
                FilterNormal(plane, q0, line.Across, strength, limits, chroma);
            }
            else
            {
                FilterStrong(plane, q0, line.Across, limits, chroma);
            }
        }
    }

    /// <summary>
    /// Checks that every sample a segment's filters touch is inside the plane. The filters read and write without bounds checks, so this one check stands
    /// in for them: the farthest samples are four away from the edge on its near side and three on its far side.
    /// </summary>
    /// <param name="length">The samples in the plane.</param>
    /// <param name="start">The index of the first sample on the far side of the edge (q0).</param>
    /// <param name="line">How the samples are laid out around the edge.</param>
    /// <exception cref="InvalidDataException">The edge reaches outside the plane.</exception>
    private static void CheckInside(int length, int start, H264EdgeLine line)
    {
        var last = start + ((line.Length - 1) * line.Along);
        if (start < (Reach + 1) * line.Across || last < 0 || Math.Max(start, last) + (Reach * line.Across) >= length)
        {
            throw new InvalidDataException("An H.264 edge lies outside its picture.");
        }
    }

    /// <summary>Filters one set of samples across an edge with a boundary strength below 4 (clause 8.7.2.3).</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="edgeSampleIndex">The index of q0.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="strength">The boundary strength, 1 to 3.</param>
    /// <param name="limits">The thresholds.</param>
    /// <param name="chroma">Whether the samples are chroma.</param>
    private static void FilterNormal(byte[] plane, int edgeSampleIndex, int across, int strength, H264EdgeLimits limits, bool chroma)
    {
        // FilterSegment has checked that every sample this reads is inside the plane.
        ref var origin = ref MemoryMarshal.GetArrayDataReference(plane);
        int p0 = Unsafe.Add(ref origin, edgeSampleIndex - across);
        int p1 = Unsafe.Add(ref origin, edgeSampleIndex - (Half * across));
        int q0Value = Unsafe.Add(ref origin, edgeSampleIndex);
        int q1 = Unsafe.Add(ref origin, edgeSampleIndex + across);
        if (Math.Abs(p0 - q0Value) >= limits.Alpha || Math.Abs(p1 - p0) >= limits.Beta || Math.Abs(q1 - q0Value) >= limits.Beta)
        {
            return;
        }

        var baseClippingThreshold = H264DeblockTables.ClippingThresholdZero[((strength - 1) * H264DeblockTables.IndexCount) + limits.IndexA];
        var clippingThreshold = baseClippingThreshold + 1;
        var p2 = 0;
        var q2 = 0;
        var smoothP = false;
        var smoothQ = false;
        if (!chroma)
        {
            p2 = Unsafe.Add(ref origin, edgeSampleIndex - (Reach * across));
            q2 = Unsafe.Add(ref origin, edgeSampleIndex + (Half * across));
            smoothP = Math.Abs(p2 - p0) < limits.Beta;
            smoothQ = Math.Abs(q2 - q0Value) < limits.Beta;
            clippingThreshold = baseClippingThreshold + (smoothP ? 1 : 0) + (smoothQ ? 1 : 0);
        }

        var delta = Math.Clamp((((q0Value - p0) << DifferenceShift) + (p1 - q1) + DeltaRound) >> DeltaShift, -clippingThreshold, clippingThreshold);
        Unsafe.Add(ref origin, edgeSampleIndex - across) = (byte)Math.Clamp(p0 + delta, 0, MaxSample);
        Unsafe.Add(ref origin, edgeSampleIndex) = (byte)Math.Clamp(q0Value - delta, 0, MaxSample);
        if (smoothP)
        {
            Unsafe.Add(ref origin, edgeSampleIndex - (Half * across)) = (byte)(p1 + Math.Clamp((p2 + ((p0 + q0Value + 1) >> 1) - (p1 << 1)) >> 1, -baseClippingThreshold, baseClippingThreshold));
        }

        if (smoothQ)
        {
            Unsafe.Add(ref origin, edgeSampleIndex + across) = (byte)(q1 + Math.Clamp((q2 + ((p0 + q0Value + 1) >> 1) - (q1 << 1)) >> 1, -baseClippingThreshold, baseClippingThreshold));
        }
    }

    /// <summary>Filters one set of samples across an edge with a boundary strength of 4 (clause 8.7.2.4).</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="edgeSampleIndex">The index of q0.</param>
    /// <param name="across">The distance between samples across the edge.</param>
    /// <param name="limits">The thresholds.</param>
    /// <param name="chroma">Whether the samples are chroma.</param>
    private static void FilterStrong(byte[] plane, int edgeSampleIndex, int across, H264EdgeLimits limits, bool chroma)
    {
        int p0 = plane[edgeSampleIndex - across];
        int p1 = plane[edgeSampleIndex - (Half * across)];
        int q0Value = plane[edgeSampleIndex];
        int q1 = plane[edgeSampleIndex + across];
        if (Math.Abs(p0 - q0Value) >= limits.Alpha || Math.Abs(p1 - p0) >= limits.Beta || Math.Abs(q1 - q0Value) >= limits.Beta)
        {
            return;
        }

        if (chroma)
        {
            plane[edgeSampleIndex - across] = (byte)(((Half * p1) + p0 + q1 + Half) >> Half);
            plane[edgeSampleIndex] = (byte)(((Half * q1) + q0Value + p1 + Half) >> Half);
            return;
        }

        var close = Math.Abs(p0 - q0Value) < ((limits.Alpha >> AlphaQuarterShift) + StrongSlack);
        int p2 = plane[edgeSampleIndex - (Reach * across)];
        int q2 = plane[edgeSampleIndex + (Half * across)];
        var nearSide = new H264EdgeSide(p0, p1, p2, plane[edgeSampleIndex - (Half * Half * across)]);
        var farSide = new H264EdgeSide(q0Value, q1, q2, plane[edgeSampleIndex + (Reach * across)]);
        StrongSide(plane, edgeSampleIndex - across, -across, nearSide, farSide, close && Math.Abs(p2 - p0) < limits.Beta);
        StrongSide(plane, edgeSampleIndex, across, farSide, nearSide, close && Math.Abs(q2 - q0Value) < limits.Beta);
    }

    /// <summary>Writes the strongly filtered samples of one side of an edge.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="index">The index of the side's sample next to the edge.</param>
    /// <param name="step">The step away from the edge: negative on the near side, positive on the far side.</param>
    /// <param name="side">The side's four samples, nearest the edge first.</param>
    /// <param name="other">The other side's samples.</param>
    /// <param name="wide">Whether the long smoothing applies.</param>
    private static void StrongSide(byte[] plane, int index, int step, H264EdgeSide side, H264EdgeSide other, bool wide)
    {
        if (!wide)
        {
            plane[index] = (byte)(((Half * side.S1) + side.S0 + other.S1 + Half) >> Half);
            return;
        }

        plane[index] = (byte)((side.S2 + (Half * side.S1) + (Half * side.S0) + (Half * other.S0) + other.S1 + DeltaRound) >> DeltaShift);
        plane[index + step] = (byte)((side.S2 + side.S1 + side.S0 + other.S0 + Half) >> Half);
        plane[index + (Half * step)] = (byte)(((Half * side.S3) + (ThirdWeight * side.S2) + side.S1 + side.S0 + other.S0 + DeltaRound) >> DeltaShift);
    }
}
