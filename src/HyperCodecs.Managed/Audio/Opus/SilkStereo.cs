// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>
/// The stereo state of the SILK layer (RFC 6716 section 4.2.8): the two channels are coded as mid and side, with the side predicted from
/// the mid by two filters whose weights change from frame to frame, and are turned back into left and right.
/// </summary>
internal sealed class SilkStereo
{
    /// <summary>The bits of every table's total.</summary>
    private const int TotalBits = 8;

    /// <summary>The share of the prediction step of each sub step, 0.1 in Q16.</summary>
    private const int SubStepSize = 6554;

    /// <summary>The number of weights joined into one symbol.</summary>
    private const int JointWidth = 5;

    /// <summary>The coarse levels of each predictor weight.</summary>
    private const int CoarseLevels = 3;

    /// <summary>The bits the mid signal is shifted up by in the prediction sum.</summary>
    private const int MidSumBits = 9;

    /// <summary>The bits the side signal is shifted up by in the prediction sum.</summary>
    private const int SideSumBits = 8;

    /// <summary>The bits the mid signal is shifted up by in the second term of the prediction sum.</summary>
    private const int MidTermBits = 11;

    /// <summary>The bits the prediction sum is shifted down by.</summary>
    private const int SumShift = 8;

    /// <summary>The fractional bits of the interpolation step.</summary>
    private const int StepBits = 16;

    /// <summary>The samples the previous frame's last two samples occupy in front of a frame.</summary>
    private const int History = 2;

    /// <summary>Gets the weights of the predictors of the frame before, in Q13.</summary>
    internal int[] PreviousPredictors { get; } = new int[SilkConstants.Pair];

    /// <summary>Gets the last two samples of the mid channel of the frame before.</summary>
    internal short[] MidHistory { get; } = new short[History];

    /// <summary>Gets the last two samples of the side channel of the frame before.</summary>
    internal short[] SideHistory { get; } = new short[History];

    /// <summary>Reads the weights of the two predictors of the side channel.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="predictors">Receives the weights, the first less the second, in Q13.</param>
    internal static void ReadPredictors(ref OpusRangeDecoder decoder, scoped Span<int> predictors)
    {
        var joint = decoder.ReadSymbol(SilkTables.StereoPredictorJointProbabilityTable, TotalBits);
        Span<int> coarse = stackalloc int[SilkConstants.Pair];
        Span<int> fine = stackalloc int[SilkConstants.Pair];
        Span<int> group = stackalloc int[SilkConstants.Pair];
        group[0] = joint / JointWidth;
        group[1] = joint - (JointWidth * group[0]);
        for (var pairIndex = 0; pairIndex < SilkConstants.Pair; pairIndex++)
        {
            coarse[pairIndex] = decoder.ReadSymbol(SilkTables.Uniform3ProbabilityTable, TotalBits);
            fine[pairIndex] = decoder.ReadSymbol(SilkTables.Uniform5ProbabilityTable, TotalBits);
        }

        var table = SilkTables.StereoPredictorQuantisation;
        for (var pairIndex = 0; pairIndex < SilkConstants.Pair; pairIndex++)
        {
            var index = coarse[pairIndex] + (CoarseLevels * group[pairIndex]);
            var low = table[index];
            var step = SilkMath.MultiplyWordBottom(table[index + 1] - low, SubStepSize);
            predictors[pairIndex] = SilkMath.MultiplyAddBottoms(low, step, (SilkConstants.Pair * fine[pairIndex]) + 1);
        }

        predictors[0] -= predictors[1];
    }

    /// <summary>Reads the flag that only the mid channel is coded in this frame.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <returns><see langword="true"/> when the side channel is silent.</returns>
    internal static bool ReadMidOnly(ref OpusRangeDecoder decoder) => decoder.ReadSymbol(SilkTables.StereoMidOnlyProbabilityTable, TotalBits) != 0;

    /// <summary>Clears the weights and the history.</summary>
    internal void Reset()
    {
        Array.Clear(PreviousPredictors);
        Array.Clear(SideHistory);
    }

    /// <summary>Turns mid and side into left and right.</summary>
    /// <param name="mid">The mid channel with two samples of history in front; becomes the left channel.</param>
    /// <param name="side">The side channel with two samples of history in front; becomes the right channel.</param>
    /// <param name="predictors">The weights of the predictors for this frame, in Q13.</param>
    /// <param name="rateKilohertz">The internal sampling rate in kHz.</param>
    /// <param name="length">The samples of the frame.</param>
    internal void ToLeftRight(Span<short> mid, Span<short> side, ReadOnlySpan<int> predictors, int rateKilohertz, int length)
    {
        MidHistory.CopyTo(mid);
        SideHistory.CopyTo(side);
        mid.Slice(length, History).CopyTo(MidHistory);
        side.Slice(length, History).CopyTo(SideHistory);
        var blend = SilkConstants.StereoInterpolationMilliseconds * rateKilohertz;
        var denominator = (1 << StepBits) / blend;
        var delta0 = SilkMath.RoundShift(SilkMath.MultiplyBottoms(predictors[0] - PreviousPredictors[0], denominator), StepBits);
        var delta1 = SilkMath.RoundShift(SilkMath.MultiplyBottoms(predictors[1] - PreviousPredictors[1], denominator), StepBits);
        var weight0 = PreviousPredictors[0];
        var weight1 = PreviousPredictors[1];
        for (var blendIndex = 0; blendIndex < blend; blendIndex++)
        {
            weight0 += delta0;
            weight1 += delta1;
            Predict(mid, side, blendIndex, weight0, weight1);
        }

        for (var index = blend; index < length; index++)
        {
            Predict(mid, side, index, predictors[0], predictors[1]);
        }

        predictors[..SilkConstants.Pair].CopyTo(PreviousPredictors);
        for (var index = 0; index < length; index++)
        {
            var sum = mid[index + 1] + side[index + 1];
            var difference = mid[index + 1] - side[index + 1];
            mid[index + 1] = (short)SilkMath.Saturate16(sum);
            side[index + 1] = (short)SilkMath.Saturate16(difference);
        }
    }

    /// <summary>Adds the prediction from the mid channel to one sample of the side channel.</summary>
    /// <param name="mid">The mid channel.</param>
    /// <param name="side">The side channel.</param>
    /// <param name="length">The sample.</param>
    /// <param name="weight0">The weight of the low-passed mid, in Q13.</param>
    /// <param name="weight1">The weight of the mid itself, in Q13.</param>
    private static void Predict(Span<short> mid, Span<short> side, int length, int weight0, int weight1)
    {
        var smoothed = (mid[length] + mid[length + SilkConstants.Pair] + (mid[length + 1] << 1)) << MidSumBits;
        var sum = SilkMath.MultiplyAddWordBottom(side[length + 1] << SideSumBits, smoothed, weight0);
        sum = SilkMath.MultiplyAddWordBottom(sum, mid[length + 1] << MidTermBits, weight1);
        side[length + 1] = (short)SilkMath.Saturate16(SilkMath.RoundShift(sum, SumShift));
    }
}
