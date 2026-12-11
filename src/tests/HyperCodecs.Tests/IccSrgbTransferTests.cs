// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks the single-precision sRGB encoder gives exactly the codes of the double encoder.</summary>
public sealed class IccSrgbTransferTests
{
    /// <summary>The float steps checked on each side of a rounding boundary.</summary>
    private const int StepsAroundBoundary = 4;

    /// <summary>The linear search bins of the encoder.</summary>
    private const int Bins = 4096;

    /// <summary>The generated cases.</summary>
    private const int Cases = 100_000;

    /// <summary>The offset from a code to the rounding boundary above it.</summary>
    private const double HalfCode = 0.5;

    /// <summary>A value well above the gamut.</summary>
    private const float FarAbove = 2;

    /// <summary>Checks every value within four float steps of each code's rounding boundary, where the two encoders could disagree.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FloatsAroundEveryBoundary_MatchTheDoubleEncoder()
    {
        var mismatches = 0;
        for (var code = 0; code < byte.MaxValue; code++)
        {
            var value = (float)IccSrgbTransfer.Decode((code + HalfCode) / byte.MaxValue);
            for (var step = 0; step < StepsAroundBoundary; step++)
            {
                value = MathF.BitDecrement(value);
            }

            for (var step = 0; step <= StepsAroundBoundary + StepsAroundBoundary; step++)
            {
                mismatches += Mismatch(value);
                value = MathF.BitIncrement(value);
            }
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Checks each search bin's edges and the values the encoder clips.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_BinEdgesAndClippedFloats_MatchTheDoubleEncoder()
    {
        var mismatches = 0;
        for (var bin = 0; bin <= Bins; bin++)
        {
            var edge = (float)bin / Bins;
            mismatches += Mismatch(MathF.BitDecrement(edge)) + Mismatch(edge) + Mismatch(MathF.BitIncrement(edge));
        }

        foreach (var value in (float[])[float.NaN, float.NegativeInfinity, float.PositiveInfinity, -1, -0F, 0, 1, MathF.BitIncrement(1), FarAbove])
        {
            mismatches += Mismatch(value);
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Checks random linear values, including values outside the gamut, encode the same way.</summary>
    [Test]
    public void Encode_RandomFloats_MatchTheDoubleEncoder() =>
        Gen.Float[-0.25F, 1.25F].Sample(static value => Mismatch(value) == 0, seed: "8Kd3Wq1Zp7Rx", iter: Cases, threads: 1);

    /// <summary>Checks the three-lane encoder packs the double encoder's codes, including for clipped and NaN lanes.</summary>
    [Test]
    public void EncodeBlueGreenRed_RandomColours_PackTheDoubleEncoderCodes() =>
        Gen.Select(Lane(), Lane(), Lane()).Sample(
            static (red, green, blue) =>
            {
                const int GreenShift = 8;
                const int RedShift = 16;
                var packed = IccSrgbTransfer.EncodeBlueGreenRed(Vector128.Create(red, green, blue, 0));
                var expected = IccSrgbTransfer.Encode((double)blue) | ((uint)IccSrgbTransfer.Encode((double)green) << GreenShift) | ((uint)IccSrgbTransfer.Encode((double)red) << RedShift);
                return packed == expected;
            },
            seed: "3Vb8Hn2Qw5Ty",
            iter: Cases,
            threads: 1);

    /// <summary>Generates a lane: mostly in or near the gamut, sometimes a special value.</summary>
    /// <returns>The lane generator.</returns>
    private static Gen<float> Lane()
    {
        const int OrdinaryWeight = 20;
        return Gen.Int[0, OrdinaryWeight].SelectMany(static pick => pick == 0
            ? Gen.OneOf(float.NaN, float.NegativeInfinity, float.PositiveInfinity, -0F, 0, 1)
            : Gen.Float[-0.25F, 1.25F]);
    }

    /// <summary>Encodes one value both ways.</summary>
    /// <param name="value">The linear value.</param>
    /// <returns>One when the encoders differ, otherwise zero.</returns>
    private static int Mismatch(float value) => IccSrgbTransfer.Encode(value) == IccSrgbTransfer.Encode((double)value) ? 0 : 1;
}
