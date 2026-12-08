// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Verifies bounded ICC lookup parsing and interpolation across cyan-magenta-yellow-black device planes.</summary>
public sealed class IccLookupTransformTests
{
    /// <summary>The permitted error after table and vector interpolation.</summary>
    private const double Tolerance = 0.000005;

    /// <summary>Checks native byte and word lookup tables against known affine cyan-magenta-yellow-black to profile connection space values.</summary>
    /// <param name="wide">Whether the profile uses 16-bit tables.</param>
    /// <param name="token">Cancels parsing and transforms.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ToXyz_CyanMagentaYellowBlackLookup_InterpolatesInProfileChannelOrder(bool wide, CancellationToken token)
    {
        const float Cyan = 0.25F;
        const float Magenta = 0.75F;
        const float Yellow = 0.5F;
        const float Black = 0.125F;
        var source = IccLookupTestInput.Create(wide, lab: false);
        var profile = IccProfile.Read(source, token);
        var transform = IccLookupTransform.Read(profile, IccLookupIntent.Saturation, token);
        var xyz = transform.ToXyz([Cyan, Magenta, Yellow, Black], token);
        var expected = ReferenceXyz(Cyan, Magenta, Yellow, Black, wide);
        await Assert.That(Near(xyz, expected)).IsTrue();
    }

    /// <summary>Checks legacy Lab16 and Lab8 profile connection space codes and preserves a destination suffix.</summary>
    /// <param name="wide">Whether the profile uses 16-bit tables.</param>
    /// <param name="token">Cancels parsing and transforms.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransformToRedGreenBlue_LabLookup_ProducesNeutralPixels(bool wide, CancellationToken token)
    {
        const double NativeL = 100.0 * 32 / 255;
        const double CubicOffset = 16;
        const double CubicDivisor = 116;
        const int BlueIndex = 2;
        const byte Marker = 0xAB;
        var profile = IccProfile.Read(IccLookupTestInput.Create(wide, lab: true), token);
        var transform = IccLookupTransform.Read(profile, token);
        var xyz = transform.ToXyz([0, 1, 1, 0], token);
        const double Root = (NativeL + CubicOffset) / CubicDivisor;
        const double Luminance = Root * Root * Root;
        byte[] destination = [0, 0, 0, Marker];
        transform.TransformToRedGreenBlue([0, byte.MaxValue, byte.MaxValue, 0], destination, token);
        var neutral = destination[0] == destination[1] && destination[0] == destination[BlueIndex];
        await Assert.That(Math.Abs(xyz.Y - Luminance) < Tolerance).IsTrue();
        await Assert.That(neutral).IsTrue();
        await Assert.That(destination[^1]).IsEqualTo(Marker);
    }

    /// <summary>Rejects an unrepresentable grid without attempting to read beyond the tag.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_OverlargeColorLookupTable_Throws(CancellationToken token)
    {
        const int GridOffset = 10;
        var source = IccLookupTestInput.Create(wide: true, lab: false);
        source[IccLookupTestInput.TagOffset + GridOffset] = byte.MaxValue;
        await Assert.That(() => ReadChannels(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Samples the original 16-bit cyan-magenta-yellow-black lookup at generated colours, including the code boundaries.</summary>
    /// <param name="token">Cancels parsing and transforms.</param>
    [Test]
    public void ToXyz_GeneratedDeviceSamples_MatchAffineReference(CancellationToken token)
    {
        const int Cases = 125;
        var profile = IccLookupTestInput.Create(wide: true, lab: false);
        Gen.Byte.Array[IccLookupTestInput.Channels].Sample(samples => CheckPixel(profile, samples, token), iter: Cases, threads: 1);
    }

    /// <summary>Verifies that preparing a long row's coordinate table preserves the direct pixel results.</summary>
    /// <param name="wide">Whether the profile uses sixteen-bit entries.</param>
    /// <param name="token">Cancels parsing and conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransformToRedGreenBlue_LongRow_MatchesIndividualPixels(bool wide, CancellationToken token)
    {
        const int RedGreenBlue = 3;
        const int Pixels = 513;
        const int Seed = 911;
        var source = new byte[Pixels * IccLookupTestInput.Channels];
        new SeededRandom(Seed).NextBytes(source);
        var profile = IccProfile.Read(IccLookupTestInput.Create(wide, lab: true), token);
        var transform = IccLookupTransform.Read(profile, token);
        var actual = new byte[Pixels * RedGreenBlue];
        var expected = new byte[actual.Length];
        transform.TransformToRedGreenBlue(source, actual, token);
        for (var index = 0; index < Pixels; index++)
        {
            var pixel = source.AsSpan(index * IccLookupTestInput.Channels, IccLookupTestInput.Channels);
            transform.TransformToRedGreenBlue(pixel, expected.AsSpan(index * RedGreenBlue, RedGreenBlue), token);
        }

        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Returns the device channel count after parsing the supplied profile.</summary>
    /// <param name="source">The ICC file.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The profile's device channel count.</returns>
    private static int ReadChannels(ReadOnlySpan<byte> source, CancellationToken token) => IccLookupTransform.Read(IccProfile.Read(source, token), token).ChannelCount;

    /// <summary>Checks a generated pixel against the independent affine mapping.</summary>
    /// <param name="profile">The generated PCSXYZ profile.</param>
    /// <param name="source">The generated cyan-magenta-yellow-black codes.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>Whether the mapping agrees at all three outputs.</returns>
    private static bool CheckPixel(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> source, CancellationToken token)
    {
        const int YellowIndex = 2;
        const float Unit = 1F / byte.MaxValue;
        var cyan = source[0] * Unit;
        var magenta = source[1] * Unit;
        var yellow = source[YellowIndex] * Unit;
        var black = source[^1] * Unit;
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        return Near(transform.ToXyz([cyan, magenta, yellow, black], token), ReferenceXyz(cyan, magenta, yellow, black, true));
    }

    /// <summary>Computes the expected analytic PCSXYZ response of the generated grid.</summary>
    /// <param name="cyan">The cyan sample.</param>
    /// <param name="magenta">The magenta sample.</param>
    /// <param name="yellow">The yellow sample.</param>
    /// <param name="black">The black sample.</param>
    /// <param name="wide">Whether the PCSXYZ sample is stored at 16-bit precision.</param>
    /// <returns>The expected XYZ response.</returns>
    private static IccXyz ReferenceXyz(float cyan, float magenta, float yellow, float black, bool wide)
    {
        const double Base = 32;
        const double Cyan = 24;
        const double Magenta = 18;
        const double Yellow = 31;
        const double Black = 8;
        const double WideUnit = 257.0 / 32_768.0;
        const double ByteUnit = 1.0 / 128.0;
        var scale = wide ? WideUnit : ByteUnit;
        return new((Base + (Cyan * cyan) + (Black * black)) * scale, (Base + (Magenta * magenta)) * scale, (Base + (Yellow * yellow)) * scale);
    }

    /// <summary>Checks that each component is within the expected interpolation tolerance.</summary>
    /// <param name="actual">The decoded PCSXYZ response.</param>
    /// <param name="expected">The analytic response.</param>
    /// <returns>Whether all components agree.</returns>
    private static bool Near(IccXyz actual, IccXyz expected) =>
        Math.Abs(actual.X - expected.X) < Tolerance && Math.Abs(actual.Y - expected.Y) < Tolerance && Math.Abs(actual.Z - expected.Z) < Tolerance;
}
