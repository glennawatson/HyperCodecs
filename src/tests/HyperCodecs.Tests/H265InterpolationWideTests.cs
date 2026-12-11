// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;
using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks the wide vector interpolation helpers and the output bumping rule of the picture buffer.</summary>
public sealed class H265InterpolationWideTests
{
    /// <summary>The number of taps in the test filter.</summary>
    private const int TapCount = 4;

    /// <summary>The value of each tap.</summary>
    private const short TapValue = 3;

    /// <summary>The number of columns to filter.</summary>
    private const int Columns = 64;

    /// <summary>The right shift of the second stage.</summary>
    private const int Shift = 2;

    /// <summary>The buffer size the sequence allows.</summary>
    private const int BufferSize = 3;

    /// <summary>The reorder limit of the sequence.</summary>
    private const int Reorder = 2;

    /// <summary>Checks that the sums do nothing without wide taps.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Sum_WithoutTaps_DoesNothing()
    {
        var origin = new ushort[Columns * TapCount];
        var target = new short[Columns];
        await Assert.That(H265InterpolationWide.Sum(ref origin[0], 0, Columns, Columns, default, ref target[0])).IsEqualTo(0);
        var middle = new short[Columns * TapCount];
        await Assert.That(H265InterpolationWide.Intermediate(ref middle[0], 0, Columns, Columns, default, Shift, ref target[0])).IsEqualTo(0);
    }

    /// <summary>Checks which combinations of acceleration and vector width count as wide.</summary>
    /// <param name="accelerated">Whether the processor accelerates vectors.</param>
    /// <param name="lanes">The 16 bit values in the widest vector.</param>
    /// <param name="expected">Whether the wide routines apply.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 16, true)]
    [Arguments(true, 8, false)]
    [Arguments(false, 16, false)]
    [Arguments(false, 8, false)]
    public async Task IsWide_NeedsAccelerationAndMoreThan128Bits(bool accelerated, int lanes, bool expected) =>
        await Assert.That(H265InterpolationWide.IsWide(accelerated, lanes)).IsEqualTo(expected);

    /// <summary>Checks that wide taps are made only when asked for, and that the sums then agree with the expected sums.</summary>
    /// <param name="wide">Whether wide vectors are used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Taps_AreMadeOnlyWhenWide_AndSumAsExpected(bool wide)
    {
        var (emptyShort, emptyInt, sums) = RunWideSums(wide);
        await Assert.That(emptyShort).IsEqualTo(!wide);
        await Assert.That(emptyInt).IsEqualTo(!wide);
        if (!wide)
        {
            return;
        }

        await Assert.That(sums.Sum).IsEqualTo((short)(TapValue * TapCount));
        await Assert.That(sums.Intermediate).IsEqualTo((short)((TapValue * TapValue * TapCount) >> Shift));
    }

    /// <summary>Checks when the bumping process must output a picture.</summary>
    /// <param name="waiting">How many pictures wait for output.</param>
    /// <param name="others">How many pictures are in the buffer that do not wait.</param>
    /// <param name="expected">Whether a picture must be output.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, BufferSize, false)]
    [Arguments(1, 0, false)]
    [Arguments(Reorder + 1, 0, true)]
    [Arguments(1, BufferSize, true)]
    public async Task MustBump_FollowsReorderAndBufferLimits(int waiting, int others, bool expected)
    {
        var buffer = new H265DecodedPictureBuffer();
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet().Build());
        for (var index = 0; index < waiting; index++)
        {
            buffer.Pictures.Add(new(set) { NeededForOutput = true });
        }

        for (var index = 0; index < others; index++)
        {
            buffer.Pictures.Add(new(set));
        }

        await Assert.That(buffer.MustBump(new(BufferSize, Reorder, 0))).IsEqualTo(expected);
    }

    /// <summary>Checks that a picture that has waited too long makes the buffer bump.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MustBump_AfterTooLongAWait_IsTrue()
    {
        var buffer = new H265DecodedPictureBuffer();
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet().Build());
        buffer.Pictures.Add(new(set) { NeededForOutput = true, LatencyCount = Reorder });
        await Assert.That(buffer.MustBump(new(BufferSize + BufferSize, Reorder, 1))).IsTrue();
        await Assert.That(buffer.MustBump(new(BufferSize + BufferSize, Reorder, Reorder))).IsFalse();
    }

    /// <summary>Makes the wide taps and runs both wide sums over constant data.</summary>
    /// <param name="wide">Whether wide vectors are used.</param>
    /// <returns>Whether each kind of taps is empty, and the first value each sum made when the taps are not empty.</returns>
    private static (bool EmptyShort, bool EmptyInt, (short Sum, short Intermediate) Sums) RunWideSums(bool wide)
    {
        var taps = new Vector128<short>[TapCount];
        Array.Fill(taps, Vector128.Create(TapValue));
        var shortTaps = H265InterpolationWide.WidenTaps(taps, new Vector<short>[TapCount], wide);
        var intTaps = H265InterpolationWide.WidenTaps(taps, new Vector<int>[TapCount], wide);
        if (shortTaps.IsEmpty || intTaps.IsEmpty)
        {
            return (shortTaps.IsEmpty, intTaps.IsEmpty, default);
        }

        var origin = new ushort[Columns * TapCount];
        Array.Fill(origin, (ushort)1);
        var target = new short[Columns];
        _ = H265InterpolationWide.Sum(ref origin[0], 0, Columns, Columns, shortTaps, ref target[0]);
        var sum = target[0];
        var middle = new short[Columns * TapCount];
        Array.Fill(middle, TapValue);
        _ = H265InterpolationWide.Intermediate(ref middle[0], 0, Columns, Columns, intTaps, Shift, ref target[0]);
        return (false, false, (sum, target[0]));
    }
}
