// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Evaluates and inverts the clipped piecewise linear curve in T.801 K.2.2.</summary>
internal readonly ref struct Jpeg2000NonlinearLookup
{
    /// <summary>The unsigned table entries in wire order.</summary>
    private readonly ReadOnlySpan<byte> _entries;

    /// <summary>The number of linear intervals.</summary>
    private readonly int _intervals;

    /// <summary>The lower endpoint in units of 1 / (2³² − 1).</summary>
    private readonly uint _start;

    /// <summary>The difference between the upper and lower endpoints.</summary>
    private readonly uint _domain;

    /// <summary>The storage width of one unsigned table entry.</summary>
    private readonly int _entryBytes;

    /// <summary>The last biased coded sample.</summary>
    private readonly long _codedMaximum;

    /// <summary>The scale from stored entries to decoded code values.</summary>
    private readonly double _outputScale;

    /// <summary>The magnitude of the smallest signed decoded sample, or zero for unsigned samples.</summary>
    private readonly long _outputBias;

    /// <summary>The maximum biased decoded sample.</summary>
    private readonly long _outputMaximum;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000NonlinearLookup"/> struct.</summary>
    /// <param name="entries">The validated unsigned table entries.</param>
    /// <param name="intervals">The number of intervals.</param>
    /// <param name="start">The first domain coordinate.</param>
    /// <param name="end">The last domain coordinate.</param>
    /// <param name="entryBits">The precision of each table entry.</param>
    /// <param name="coded">The precision in SIZ.</param>
    /// <param name="rendered">The precision after the reverse point transform.</param>
    internal Jpeg2000NonlinearLookup(ReadOnlySpan<byte> entries, int intervals, uint start, uint end, int entryBits, Jpeg2000SamplePrecision coded, Jpeg2000SamplePrecision rendered)
    {
        _entries = entries;
        _intervals = intervals;
        _start = start;
        _domain = end - start;
        _entryBytes = EntryBytes(entryBits);
        _codedMaximum = Jpeg2000NonlinearityMarker.MaximumCode(coded.Bits);
        _outputMaximum = Jpeg2000NonlinearityMarker.MaximumCode(rendered.Bits);
        _outputScale = (double)_outputMaximum / Jpeg2000NonlinearityMarker.MaximumCode(entryBits);
        _outputBias = Jpeg2000NonlinearityMarker.Bias(rendered);
    }

    /// <summary>Gets the storage width of an unsigned lookup table entry.</summary>
    /// <param name="bits">The validated table precision.</param>
    /// <returns>The bytes per entry.</returns>
    internal static int EntryBytes(int bits) => bits switch
    {
        <= Jpeg2000SamplePrecision.ByteBits => sizeof(byte),
        <= Jpeg2000SamplePrecision.WordBits => sizeof(ushort),
        _ => sizeof(uint),
    };

    /// <summary>Reads an unsigned entry at its stored precision.</summary>
    /// <param name="bytes">The first byte of the entry and any trailing data.</param>
    /// <param name="width">The bytes per entry.</param>
    /// <returns>The unscaled entry value.</returns>
    internal static uint ReadEntry(ReadOnlySpan<byte> bytes, int width) => width switch
    {
        sizeof(byte) => bytes[0],
        sizeof(ushort) => BinaryPrimitives.ReadUInt16BigEndian(bytes),
        _ => BinaryPrimitives.ReadUInt32BigEndian(bytes),
    };

    /// <summary>Reconstructs a native sample from a biased code using equations K-6 through K-9.</summary>
    /// <param name="code">The coded sample shifted into the unsigned range.</param>
    /// <returns>The decoded sample at its declared precision.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal long Decode(long code)
    {
        var position = Position(code);
        var interval = Math.Min((int)position, _intervals - 1);
        var left = Entry(interval);
        var right = Entry(interval + 1);
        var level = left + ((position - interval) * ((double)right - left));
        return Jpeg2000NonlinearityMarker.RoundSample((level * _outputScale) - _outputBias, _outputBias, _outputMaximum);
    }

    /// <summary>Inverts a byte-sized table in one pass over its coded range and one over its decoded range.</summary>
    /// <typeparam name="TSample">The integer storage for level-shifted codes.</typeparam>
    /// <param name="map">One slot for each decoded sample, in increasing native sample order.</param>
    /// <param name="token">Cancels evaluating the coded samples.</param>
    internal void InvertBytes<TSample>(Span<TSample> map, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var missing = -TSample.One;
        map.Fill(missing);
        for (var code = 0; code <= (int)_codedMaximum; code++)
        {
            Jpeg2000RowWriter.CheckCancellation(code, token);
            var output = (int)(Decode(code) + _outputBias);
            if (map[output] != missing)
            {
                continue;
            }

            map[output] = TSample.CreateChecked(code);
        }

        FillMissingCodes(map, missing);
        var midpoint = TSample.CreateChecked((_codedMaximum + 1) >> 1);
        for (var index = 0; index < map.Length; index++)
        {
            map[index] -= midpoint;
        }
    }

    /// <summary>Splits a non-monotone curve into ordered code ranges so each can be searched independently.</summary>
    /// <param name="runs">The caller-owned run storage.</param>
    /// <param name="token">Cancels processing the table knots.</param>
    internal void GetRuns(ref Jpeg2000LayerBuffer<Jpeg2000NonlinearLookupRun> runs, CancellationToken token)
    {
        var previous = Entry(0);
        var first = 0L;
        var direction = 0;
        for (var interval = 0; interval < _intervals; interval++)
        {
            Jpeg2000RowWriter.CheckCancellation(interval, token);
            var next = Entry(interval + 1);
            var slope = next.CompareTo(previous);
            previous = next;
            if (slope == 0)
            {
                continue;
            }

            if (direction != 0 && slope != direction)
            {
                var end = FirstCodeAtKnot(first, interval);
                if (first < end)
                {
                    _ = runs.Append(new(first, end - 1, direction < 0));
                }

                first = end;
            }

            direction = slope;
        }

        _ = runs.Append(new(first, _codedMaximum, direction < 0));
    }

    /// <summary>Finds the first code with the least error against the rounded decoded sample.</summary>
    /// <param name="sample">The native sample to approximate.</param>
    /// <param name="runs">The ordered, nonempty ranges of monotone codes.</param>
    /// <returns>The biased coded sample, choosing the lower code when errors tie.</returns>
    internal long Encode(long sample, ReadOnlySpan<Jpeg2000NonlinearLookupRun> runs)
    {
        var bestCode = 0L;
        var bestError = long.MaxValue;
        foreach (ref readonly var run in runs)
        {
            var code = FindNearest(sample, run);
            var error = Math.Abs(Decode(code) - sample);
            if (error == 0)
            {
                return code;
            }

            if (error >= bestError)
            {
                continue;
            }

            bestCode = code;
            bestError = error;
        }

        return bestCode;
    }

    /// <summary>Fills unrepresented outputs from their nearest decoded neighbours.</summary>
    /// <typeparam name="TSample">The integer storage for the unsigned codes.</typeparam>
    /// <param name="map">The inverse curve, with the first code for each represented output.</param>
    /// <param name="missing">The sentinel for an output not reconstructed by any code.</param>
    private static void FillMissingCodes<TSample>(Span<TSample> map, TSample missing)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var first = map.IndexOfAnyExcept(missing);
        map[..first].Fill(map[first]);
        var left = first;
        for (var right = first + 1; right < map.Length; right++)
        {
            if (map[right] == missing)
            {
                continue;
            }

            // The midpoint belongs to the lower coded value when the two decoded errors are equal.
            var sum = left + right;
            var rightStart = (sum >> 1) + (((sum & 1) != 0 || map[left] < map[right]) ? 1 : 0);
            map[(left + 1)..rightStart].Fill(map[left]);
            map[rightStart..right].Fill(map[right]);
            left = right;
        }

        map[(left + 1)..].Fill(map[left]);
    }

    /// <summary>Gets the clipped position among the evenly spaced table entries.</summary>
    /// <param name="code">The unsigned coded sample.</param>
    /// <returns>The integer interval and fractional distance into it.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private double Position(long code) => Math.Clamp((((double)code * uint.MaxValue / _codedMaximum) - _start) * _intervals / _domain, 0D, _intervals);

    /// <summary>Gets an unscaled table entry.</summary>
    /// <param name="index">The index of the entry.</param>
    /// <returns>The stored unsigned value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint Entry(int index) => ReadEntry(_entries[(index * _entryBytes)..], _entryBytes);

    /// <summary>Finds the first discrete code at or above a turning point in the curve.</summary>
    /// <param name="first">The lower bound from the previous turning point.</param>
    /// <param name="knot">The index of the new turning point.</param>
    /// <returns>The code where the new monotone range starts.</returns>
    private long FirstCodeAtKnot(long first, int knot)
    {
        var last = _codedMaximum;
        while (first < last)
        {
            var middle = first + ((last - first) >> 1);
            if (Position(middle) < knot)
            {
                first = middle + 1;
            }
            else
            {
                last = middle;
            }
        }

        return first;
    }

    /// <summary>Chooses the nearest output on a monotone range, including rounded plateaus.</summary>
    /// <param name="sample">The requested output.</param>
    /// <param name="run">The monotone range to search.</param>
    /// <returns>The lowest code with the best output.</returns>
    private long FindNearest(long sample, in Jpeg2000NonlinearLookupRun run)
    {
        var crossing = LowerBound(sample, run);
        if (crossing == run.First)
        {
            return crossing;
        }

        var earlier = Decode(crossing - 1);

        // The earlier code may be the end of a plateau. Choose its first occurrence.
        return crossing <= run.Last && Math.Abs(Decode(crossing) - sample) < Math.Abs(earlier - sample) ? crossing : LowerBound(earlier, run);
    }

    /// <summary>Finds the first decoded sample that reaches the target in the run's direction.</summary>
    /// <param name="sample">The requested decoded value.</param>
    /// <param name="run">The monotone range to search.</param>
    /// <returns>The first crossing, or one past the range.</returns>
    private long LowerBound(long sample, in Jpeg2000NonlinearLookupRun run)
    {
        var first = run.First;
        var end = run.Last + 1;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            var output = Decode(middle);
            if (run.Descending ? output > sample : output < sample)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return first;
    }
}
