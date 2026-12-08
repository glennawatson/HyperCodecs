// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Opus;

namespace HyperCodecs.Tests;

/// <summary>Tests the whole number arithmetic of the Opus SILK layer at the ends of its ranges, which real sound seldom reaches.</summary>
public sealed class SilkMathTests
{
    /// <summary>Five halved and rounded up.</summary>
    private const int HalfOfFive = 3;

    /// <summary>The shift that takes five down to a quarter, rounded.</summary>
    private const int Quarter = 2;

    /// <summary>The divisor that gives one hundredth.</summary>
    private const int OneInHundred = 100;

    /// <summary>A number inside the range the limit tests use.</summary>
    private const int Inside = 5;

    /// <summary>The upper end of the range the limit tests use.</summary>
    private const int UpperEnd = 10;

    /// <summary>A number above the range the limit tests use.</summary>
    private const int Above = 15;

    /// <summary>A number below the range the limit tests use.</summary>
    private const int Below = -3;

    /// <summary>The fractional bits that make the quotient of one by one overflow a 32 bit number.</summary>
    private const int OverflowBits = 31;

    /// <summary>Two to the power of 30, the size of the quotient in the scaling tests.</summary>
    private const int TwoToThirty = 1 << 30;

    /// <summary>The exponent, in Q7, of two to the 24, which is past the knee of the approximation.</summary>
    private const int TwentyFourInQ7 = 24 * 128;

    /// <summary>The share of the true value the power approximation may be off by.</summary>
    private const double Tolerance = 0.02;

    /// <summary>The samples of the odd length energy test.</summary>
    private const int OddSamples = 7;

    /// <summary>The value of the loud samples of the energy tests.</summary>
    private const short LoudSample = short.MaxValue;

    /// <summary>The samples of the long energy test, enough to overflow the energy twice.</summary>
    private const int LongSamples = 9;

    /// <summary>The order of the filters of the linear prediction tests.</summary>
    private const int FilterOrder = 16;

    /// <summary>The value of the frequencies of the narrow spectrum test.</summary>
    private const short CrowdedFrequency = 100;

    /// <summary>The cosine of a quarter turn in the logarithm test, which is nothing.</summary>
    private const int ZeroCosine = 0;

    /// <summary>The sine of a quarter turn in the logarithm test.</summary>
    private const int FullSine = 32_768;

    /// <summary>Checks that a limit may be given with its ends in either order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Limit_EndsInEitherOrder_ClampsTheSame()
    {
        await Assert.That(SilkMath.Limit(Above, UpperEnd, 0)).IsEqualTo(UpperEnd);
        await Assert.That(SilkMath.Limit(Below, UpperEnd, 0)).IsEqualTo(0);
        await Assert.That(SilkMath.Limit(Inside, UpperEnd, 0)).IsEqualTo(Inside);
        await Assert.That(SilkMath.Limit(Above, 0, UpperEnd)).IsEqualTo(UpperEnd);
        await Assert.That(SilkMath.Limit(Below, 0, UpperEnd)).IsEqualTo(0);
    }

    /// <summary>Checks that a shift of one rounds halves up for both widths of number.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RoundShift_ByOne_RoundsHalvesUp()
    {
        await Assert.That(SilkMath.RoundShift(Inside, 1)).IsEqualTo(HalfOfFive);
        await Assert.That(SilkMath.RoundShift((long)Inside, 1)).IsEqualTo((long)HalfOfFive);
        await Assert.That(SilkMath.RoundShift(Inside, Quarter)).IsEqualTo(1);
        await Assert.That(SilkMath.RoundShift((long)Inside, Quarter)).IsEqualTo(1L);
    }

    /// <summary>Checks that a quotient too large for the result saturates and one too small is nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DivideScaled_AtTheEnds_SaturatesOrIsZero()
    {
        await Assert.That(SilkMath.DivideScaled(1, 1, OverflowBits)).IsGreaterThan(TwoToThirty);
        await Assert.That(SilkMath.DivideScaled(1, int.MaxValue, 0)).IsEqualTo(0);
        await Assert.That(SilkMath.DivideScaled(Inside, 1, 0)).IsEqualTo(Inside).Within(1);
    }

    /// <summary>Checks that a reciprocal too large for the result saturates and one too small is nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvertScaled_AtTheEnds_SaturatesOrIsZero()
    {
        await Assert.That(SilkMath.InvertScaled(1, OverflowBits + 1)).IsGreaterThan(TwoToThirty);
        await Assert.That(SilkMath.InvertScaled(int.MaxValue, 0)).IsEqualTo(0);
        await Assert.That(SilkMath.InvertScaled(1, OverflowBits - 1)).IsEqualTo(TwoToThirty).Within(TwoToThirty / OneInHundred);
    }

    /// <summary>Checks that the root of nothing is nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SquareRootApproximation_ZeroOrNegative_IsZero()
    {
        await Assert.That(SilkMath.SquareRootApproximation(0)).IsEqualTo(0);
        await Assert.That(SilkMath.SquareRootApproximation(-Inside)).IsEqualTo(0);
    }

    /// <summary>Checks that the power of two is nothing for a negative exponent and is close to the true power on both sides of the knee.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PowerOfTwoFixedPoint7_NegativeAndLargeExponents_AreHandled()
    {
        await Assert.That(SilkMath.PowerOfTwoFixedPoint7(-1)).IsEqualTo(0);
        await Assert.That(SilkMath.PowerOfTwoFixedPoint7(0)).IsEqualTo(1);
        var large = SilkMath.PowerOfTwoFixedPoint7(TwentyFourInQ7);
        await Assert.That((double)large).IsEqualTo(1 << 24).Within((1 << 24) * Tolerance);
    }

    /// <summary>Checks the energy of a signal of an odd number of samples, which has one left after the pairs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SumSquaresShift_OddLength_CountsTheLastSample()
    {
        var signal = new short[OddSamples];
        Array.Fill(signal, (short)Inside);
        var energy = SilkLinearPrediction.SumSquaresShift(signal, out var shift);

        await Assert.That(shift).IsEqualTo(0);
        await Assert.That(energy).IsEqualTo(OddSamples * Inside * Inside);
    }

    /// <summary>Checks that the energy of a loud signal is shifted down until it fits, more than once for a long one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SumSquaresShift_LoudSignal_ShiftsTheEnergyDown()
    {
        var signal = new short[LongSamples * FilterOrder];
        Array.Fill(signal, LoudSample);
        var energy = SilkLinearPrediction.SumSquaresShift(signal, out var shift);

        await Assert.That(shift).IsGreaterThan(0);
        await Assert.That(energy).IsGreaterThan(0);
    }

    /// <summary>Checks that spectrum values crowded together, which give filter coefficients too large for 16 bits, still give a stable filter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToFilter_CrowdedFrequencies_GivesAFilter()
    {
        var frequencies = new short[FilterOrder];
        for (var index = 0; index < frequencies.Length; index++)
        {
            frequencies[index] = (short)(CrowdedFrequency + index);
        }

        var filter = new short[FilterOrder];
        SilkNormalisedLineSpectralFrequency.ToFilter(filter, frequencies, FilterOrder);

        await Assert.That(Array.Exists(filter, static coefficient => coefficient != 0)).IsTrue();
    }

    /// <summary>Checks the tangent logarithm when the sine is nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BitExactLogarithm2Tangent_ZeroSine_IsNegative()
    {
        await Assert.That(CeltBandMath.BitExactLogarithm2Tangent(ZeroCosine, FullSine)).IsLessThan(0);
        await Assert.That(CeltBandMath.BitExactLogarithm2Tangent(FullSine, ZeroCosine)).IsGreaterThan(0);
    }
}
