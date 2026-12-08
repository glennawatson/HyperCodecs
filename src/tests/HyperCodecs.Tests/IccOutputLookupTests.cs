// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks the reverse profile connection space encodings, stage order and device layout.</summary>
public sealed class IccOutputLookupTests
{
    /// <summary>The ICC cyan-magenta-yellow-black channel count.</summary>
    private const int CyanMagentaYellowBlack = IccDeviceSpace.InkChannels;

    /// <summary>Permits rounding in the curve samples and SIMD interpolation.</summary>
    private const float Tolerance = 0.000006F;

    /// <summary>Checks both reverse tag families across generated inputs and complete or partial output vector groups.</summary>
    /// <param name="modern">Whether the profile uses lutBToAType.</param>
    /// <param name="wide">Whether the grid stores 16-bit values.</param>
    /// <param name="channels">The device output channel count.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    [Test]
    [Arguments(false, false, CyanMagentaYellowBlack)]
    [Arguments(false, true, CyanMagentaYellowBlack + 1)]
    [Arguments(true, false, CyanMagentaYellowBlack)]
    [Arguments(true, true, CyanMagentaYellowBlack + 1)]
    public void FromXyz_GeneratedColours_MatchAnalyticStages(bool modern, bool wide, int channels, CancellationToken token)
    {
        const int Cases = 240;
        var bytes = IccOutputTestProfile.Create(modern, wide, lab: false, channels);
        Gen.Byte.Array[IccLookupColorLookupTable.ProfileConnectionSpaceChannels].Sample(codes => CheckGenerated(bytes, codes, channels, modern, wide, token), iter: Cases, threads: 1);
    }

    /// <summary>Evaluates full-range v4 Lab at the neutral endpoints with no colour lookup table.</summary>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformFromXyz_CurveOnlyLab_UsesNeutralAndWhiteCodes(CancellationToken token)
    {
        const int ProfileConnectionSpace = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        const float Neutral = 128F / byte.MaxValue;
        const float Marker = 7F;
        var bytes = IccOutputTestProfile.CreateBOnly(lab: true);
        var lookup = IccOutputLookup.Read(IccProfile.Read(bytes, token), token);
        var channels = lookup.ChannelCount;
        float[] destination = [0, 0, 0, 0, 0, 0, Marker];
        lookup.TransformFromXyz([default, new(IccLookupProfileConnectionSpace.WhiteX, 1, IccLookupProfileConnectionSpace.WhiteZ)], destination, token);
        float[] reference = [0, Neutral, Neutral, 1, Neutral, Neutral, Marker];
        for (var index = 0; index < reference.Length; index++)
        {
            await Assert.That(Near(destination[index], reference[index])).IsTrue();
        }

        await Assert.That(channels).IsEqualTo(ProfileConnectionSpace);
    }

    /// <summary>Uses the distinct full-range and legacy Lab encodings for reverse tables.</summary>
    /// <param name="wide">Whether the old lookup table uses 16-bit samples.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FromXyz_LegacyLab_EncodesNeutralInTagPrecision(bool wide, CancellationToken token)
    {
        const int Neutral = 128;
        const int Gain = 64;
        const int LegacyUnit = 256;
        const double Unit8 = 1.0 / byte.MaxValue;
        const double Unit16 = (double)LegacyUnit / ushort.MaxValue;
        var profile = IccProfile.Read(IccOutputTestProfile.Create(modern: false, wide, lab: true, CyanMagentaYellowBlack), token);
        var lookup = IccOutputLookup.Read(profile, token);
        var device = new float[CyanMagentaYellowBlack];
        lookup.FromXyz(default, device, token);
        var expected = (float)(Gain * Neutral * (wide ? Unit16 : Unit8) * Unit8);
        await Assert.That(Near(device[1], expected)).IsTrue();
    }

    /// <summary>Rejects a reverse grid whose first axis would run past the next stage.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_InvalidGridAxis_RejectsBeforeConversion(CancellationToken token)
    {
        const int GridField = 24;
        var profile = IccOutputTestProfile.Create(modern: true, wide: true, lab: false, CyanMagentaYellowBlack);
        var entry = profile.AsSpan(IccTagTable.EntriesOffset);
        var tag = profile.AsSpan(BinaryPrimitives.ReadInt32BigEndian(entry[sizeof(uint)..]));
        var grid = BinaryPrimitives.ReadInt32BigEndian(tag[GridField..]);
        tag[grid] = byte.MaxValue;
        await Assert.That(() => LookupChannelCount(profile, token)).Throws<InvalidDataException>();
    }

    /// <summary>Maps absolute media white back to the relative white expected by the BToA table.</summary>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromXyz_AbsoluteMediaWhite_UsesInverseScaling(CancellationToken token)
    {
        const int ProfileConnectionSpace = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        var profile = IccProfile.Read(IccOutputTestProfile.CreateBOnly(lab: false), token);
        var actual = new float[ProfileConnectionSpace];
        var relative = new float[ProfileConnectionSpace];
        IccOutputLookup.Read(profile, token).FromXyz(new(IccLookupProfileConnectionSpace.WhiteX, 1, IccLookupProfileConnectionSpace.WhiteZ), relative, token);
        IccOutputLookup.Read(profile, IccLookupIntent.AbsoluteColorimetric, token).FromXyz(IccRenderingTestProfile.MediaWhite, actual, token);
        await Assert.That(relative.AsSpan().SequenceEqual(actual)).IsTrue();
    }

    /// <summary>Returns the device width after the reverse profile has been validated.</summary>
    /// <param name="profile">The complete profile.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The device channel count.</returns>
    private static int LookupChannelCount(byte[] profile, CancellationToken token) => IccOutputLookup.Read(IccProfile.Read(profile, token), token).ChannelCount;

    /// <summary>Checks an exact byte colour, represented in the native profile connection space of the selected reverse lookup table.</summary>
    /// <param name="profile">The generated profile.</param>
    /// <param name="codes">The three random normalized source bytes.</param>
    /// <param name="channels">The destination width.</param>
    /// <param name="modern">Whether to check all five stages.</param>
    /// <param name="wide">Whether to interpret XYZ as the 16-bit encoding.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>Whether the device output agrees with the separate analytic mapping.</returns>
    private static bool CheckGenerated(byte[] profile, byte[] codes, int channels, bool modern, bool wide, CancellationToken token)
    {
        const int Third = IccLookupColorLookupTable.ProfileConnectionSpaceChannels - 1;
        const double Scale16 = ushort.MaxValue / 32_768.0;
        const double Scale8 = byte.MaxValue / 128.0;
        const double Unit = 1.0 / byte.MaxValue;
        var x = codes[0] * Unit;
        var y = codes[1] * Unit;
        var z = codes[Third] * Unit;
        var scale = modern || wide ? Scale16 : Scale8;
        var lookup = IccOutputLookup.Read(IccProfile.Read(profile, token), token);
        Span<float> device = stackalloc float[CyanMagentaYellowBlack + 1];
        lookup.FromXyz(new(x * scale, y * scale, z * scale), device[..channels], token);
        return CheckOutput(device[..channels], x, y, z, modern);
    }

    /// <summary>Computes the expected device output directly, without indexing the ICC tables.</summary>
    /// <param name="result">The decoded device channels.</param>
    /// <param name="x">The red-axis normalized profile connection space coordinate.</param>
    /// <param name="y">The green-axis normalized profile connection space coordinate.</param>
    /// <param name="z">The blue-axis normalized profile connection space coordinate.</param>
    /// <param name="modern">Whether to apply the B, matrix, M and A stages.</param>
    /// <returns>Whether the analytic device coordinates agree.</returns>
    private static bool CheckOutput(ReadOnlySpan<float> result, double x, double y, double z, bool modern)
    {
        const double XBias = 0.125;
        const double Base = 16;
        const double Gain = 64;
        const double KBase = 128;
        const double Unit = 1.0 / byte.MaxValue;
        const int Third = IccLookupColorLookupTable.ProfileConnectionSpaceChannels - 1;
        var beforeM = Math.Min(1, (x * x) + XBias);
        var after = modern ? beforeM * beforeM : x;
        var c = (Base + (Gain * after)) * Unit;
        return Near(result[0], (float)(modern ? c * c : c))
            && Near(result[1], (float)(y * Gain * Unit))
            && Near(result[Third], (float)(z * Gain * Unit))
            && Near(result[Third + 1], (float)((KBase + (Gain * after)) * Unit))
            && (result.Length == CyanMagentaYellowBlack || Near(result[^1], (float)(after * z * Base * Unit)));
    }

    /// <summary>Checks a result within the tolerance for float interpolation.</summary>
    /// <param name="value">The computed device value.</param>
    /// <param name="reference">The analytic reference value.</param>
    /// <returns>Whether the values agree.</returns>
    private static bool Near(float value, float reference) => Math.Abs(value - reference) < Tolerance;
}
