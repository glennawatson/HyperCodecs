// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks media-white scaling and black-point mappings across the ICC transform models.</summary>
public sealed class IccRenderingTests
{
    /// <summary>The tolerance of the media-white comparison, including ICC fixed-point rounding.</summary>
    private const double WhiteTolerance = 0.00003;

    /// <summary>The fixed D50 reference white specified by ICC.1.</summary>
    private static readonly IccXyz D50 = new(0.9642, 1, 0.8249);

    /// <summary>Uses the A2B1 colorimetric table for absolute intent and disregards black-point compensation.</summary>
    /// <param name="staged">Whether the lookup uses the modern AToB format.</param>
    /// <param name="lab">Whether the device pipeline outputs Lab.</param>
    /// <param name="relativeTag">Whether the tested lookup includes an A2B1 table.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, true)]
    [Arguments(false, true, false)]
    [Arguments(true, false, false)]
    [Arguments(true, true, true)]
    public async Task ToXyz_AbsoluteLookup_PreservesActualMediaWhite(bool staged, bool lab, bool relativeTag, CancellationToken token)
    {
        const float Cyan = 0.4F;
        const float Magenta = 0.7F;
        const float Yellow = 0.6F;
        const float Black = 0.3F;
        var profile = IccProfile.Read(IccRenderingTestProfile.CreateLookup(staged, lab, relativeTag), token);
        ReadOnlySpan<float> inputs = [Cyan, Magenta, Yellow, Black];
        var relative = IccLookupTransform.Read(profile, token).ToXyz(inputs, token);
        var compensation = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(0, Black);
        var absolute = IccLookupTransform.Read(profile, IccLookupIntent.AbsoluteColorimetric, compensation, token).ToXyz(inputs, token);
        await Assert.That(Near(absolute, AbsoluteReference(relative))).IsTrue();
    }

    /// <summary>Applies the requested XYZ mapping in both the direct and prepared packed-row paths.</summary>
    /// <param name="staged">Whether the device transform uses AToB stages.</param>
    /// <param name="intent">Absolute or compensation-enabled relative colorimetry.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, IccLookupIntent.AbsoluteColorimetric)]
    [Arguments(false, IccLookupIntent.RelativeColorimetric)]
    [Arguments(true, IccLookupIntent.AbsoluteColorimetric)]
    [Arguments(true, IccLookupIntent.RelativeColorimetric)]
    public async Task TransformToRedGreenBlue_InterleavedRows_ApplyXyzAdjustment(bool staged, IccLookupIntent intent, CancellationToken token)
    {
        const int Pixels = 617;
        const int Seed = 111;
        const double DestinationBlack = 0.125;
        const int Inputs = IccLookupTestInput.Channels;
        const int Outputs = IccLookupTestInput.Outputs;
        var device = new byte[Pixels * Inputs];
        new SeededRandom(Seed).NextBytes(device);
        var actual = new byte[Pixels * Outputs];
        var expected = new byte[actual.Length];
        var profile = IccProfile.Read(IccRenderingTestProfile.CreateLookup(staged, lab: true, relative: true), token);
        var mapping = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(0, DestinationBlack);
        var adjusted = IccLookupTransform.Read(profile, intent, mapping, token);
        var relative = IccLookupTransform.Read(profile, token);
        adjusted.TransformToRedGreenBlue(device, actual, token);
        WriteReference(relative, device, expected, intent, DestinationBlack, token);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses media white for red-green-blue matrix colour and both grayscale connection spaces.</summary>
    /// <param name="gray">Whether to read a grayscale profile.</param>
    /// <param name="lab">Whether the grayscale samples represent L*.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Transform_AbsoluteMatrixAndGray_SimulateWhite(bool gray, bool lab, CancellationToken token)
    {
        var bytes = gray ? IccRenderingTestProfile.CreateGray(lab) : IccRenderingTestProfile.CreateMatrix(token);
        var profile = IccProfile.Read(bytes, token);
        var transform = IccMatrixTransform.Read(profile, IccLookupIntent.AbsoluteColorimetric, token);
        var actual = new IccXyz[1];
        transform.Transform(gray ? [byte.MaxValue] : [byte.MaxValue, byte.MaxValue, byte.MaxValue], actual, token);
        await Assert.That(Near(actual[0], IccRenderingTestProfile.MediaWhite)).IsTrue();
    }

    /// <summary>Maps source black and retains the D50 white point over generated dynamic ranges.</summary>
    [Test]
    public void BlackPointCompensation_NeutralAxis_MapsBothEndpoints()
    {
        const int Count = 250;
        Gen.Byte.Array[sizeof(ushort)].Sample(CheckEndpoints, iter: Count, threads: 1);
    }

    /// <summary>Keeps D50 white exactly fixed when source black is nearly as bright as white.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BlackPointCompensation_LargeScale_PreservesWhite()
    {
        var adjustment = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(double.BitDecrement(1), 0);
        await Assert.That(adjustment.Apply(D50)).IsEqualTo(D50);
    }

    /// <summary>Rejects nonfinite or nonphysical black luminances before creating a transform.</summary>
    /// <param name="value">An invalid normalized luminance for either profile.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.NegativeInfinity)]
    [Arguments(-1.0)]
    [Arguments(1.0)]
    public async Task BlackPointCompensation_InvalidLuminance_Throws(double value)
    {
        await Assert.That(() => IccProfileConnectionSpaceAdjustment.BlackPointCompensation(value, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => IccProfileConnectionSpaceAdjustment.BlackPointCompensation(0, value)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects absolute colorimetry for profiles without a usable source media white.</summary>
    /// <param name="token">Cancels profile parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_AbsoluteWithoutMediaWhite_Throws(CancellationToken token)
    {
        var bytes = IccAToBTestInput.Create(wide: true, matrix: false, lab: false);
        await Assert.That(() => ReadAbsoluteChannels(bytes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid fixed-point media-white components, independent of table validity.</summary>
    /// <param name="component">The zero-based X, Y, or Z coordinate to corrupt.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Read_AbsoluteWithNonPositiveMediaWhite_Throws(int component, CancellationToken token)
    {
        var bytes = IccRenderingTestProfile.CreateLookup(staged: true, lab: false, relative: true);
        var first = bytes.Length - IccProfileWriteElements.XyzBytes;
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(first + (component * sizeof(int))), -1);
        await Assert.That(() => ReadAbsoluteChannels(bytes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Uses the same black-point compensation with a red-green-blue matrix or a grayscale curve.</summary>
    /// <param name="gray">Whether the source is a monochrome profile.</param>
    /// <param name="token">Cancels parsing and conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Transform_MatrixAndGrayBlack_UsesDestinationLuminance(bool gray, CancellationToken token)
    {
        const double BlackLum = 0.125;
        var bytes = gray ? IccRenderingTestProfile.CreateGray(lab: true) : IccRenderingTestProfile.CreateMatrix(token);
        var profile = IccProfile.Read(bytes, token);
        var transform = IccMatrixTransform.Read(profile, IccLookupIntent.RelativeColorimetric, IccProfileConnectionSpaceAdjustment.BlackPointCompensation(0, BlackLum), token);
        var output = new IccXyz[1];
        transform.Transform(gray ? [0] : [0, 0, 0], output, token);
        await Assert.That(Near(output[0], new(D50.X * BlackLum, BlackLum, D50.Z * BlackLum))).IsTrue();
    }

    /// <summary>Uses exactly the same tone responses and XYZ mapping for the direct and prepared matrix rows.</summary>
    /// <param name="token">Cancels validation or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Transform_LongMatrixRow_MatchesSinglePixels(CancellationToken token)
    {
        const int Count = 513;
        const int Seed = 703;
        const int Channels = IccLookupTestInput.Outputs;
        const double BlackLum = 0.085;
        var data = new byte[Count * Channels];
        new SeededRandom(Seed).NextBytes(data);
        var wholeRow = new IccXyz[Count];
        var pixels = new IccXyz[Count];
        var profile = IccProfile.Read(IccRenderingTestProfile.CreateMatrix(token), token);
        var transform = IccMatrixTransform.Read(profile, IccLookupIntent.RelativeColorimetric, IccProfileConnectionSpaceAdjustment.BlackPointCompensation(BlackLum, 0), token);
        transform.Transform(data, wholeRow, token);
        for (var index = 0; index < Count; index++)
        {
            transform.Transform(data.AsSpan(index * Channels, Channels), pixels.AsSpan(index, 1), token);
        }

        await Assert.That(wholeRow.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Converts the profile connection space reference to ICC-absolute colorimetry.</summary>
    /// <param name="relative">A media-relative source colour.</param>
    /// <returns>One absolute XYZ colour.</returns>
    private static IccXyz AbsoluteReference(IccXyz relative)
    {
        var white = IccRenderingTestProfile.MediaWhite;
        return new(relative.X * (white.X / D50.X), relative.Y * white.Y, relative.Z * (white.Z / D50.Z));
    }

    /// <summary>Writes an independent per-pixel profile connection space-adjusted reference.</summary>
    /// <param name="relative">The profile's unadjusted device transform.</param>
    /// <param name="source">The interleaved device input.</param>
    /// <param name="target">The output sRGB reference.</param>
    /// <param name="intent">Controls whether white or black is mapped.</param>
    /// <param name="destinationBlack">The compensated destination Y coordinate.</param>
    /// <param name="token">Cancels the reference conversion.</param>
    private static void WriteReference(scoped IccLookupTransform relative, ReadOnlySpan<byte> source, Span<byte> target, IccLookupIntent intent, double destinationBlack, CancellationToken token)
    {
        const int Inputs = IccLookupTestInput.Channels;
        const int Outputs = IccLookupTestInput.Outputs;
        const float Unit = 1F / byte.MaxValue;
        Span<float> samples = stackalloc float[Inputs];
        while (!source.IsEmpty)
        {
            for (var channel = 0; channel < Inputs; channel++)
            {
                samples[channel] = source[channel] * Unit;
            }

            var xyz = relative.ToXyz(samples, token);
            IccSrgb.WriteRedGreenBlue(intent == IccLookupIntent.AbsoluteColorimetric ? AbsoluteReference(xyz) : BlackReference(xyz, destinationBlack), target);
            source = source[Inputs..];
            target = target[Outputs..];
        }
    }

    /// <summary>Shifts zero black towards a neutral destination black while retaining white.</summary>
    /// <param name="input">The relative profile connection space source colour.</param>
    /// <param name="black">The neutral destination black's Y component.</param>
    /// <returns>The compensated colour.</returns>
    private static IccXyz BlackReference(IccXyz input, double black)
    {
        var weight = 1 - black;
        return new((input.X * weight) + (D50.X * black), (input.Y * weight) + black, (input.Z * weight) + (D50.Z * black));
    }

    /// <summary>Checks that the neutral reference endpoints survive the created mapping.</summary>
    /// <param name="codes">One independent sample for each normalized luminance.</param>
    /// <returns>Whether the mapping yields the expected black and white.</returns>
    private static bool CheckEndpoints(byte[] codes)
    {
        const double Unit = 1.0 / (byte.MaxValue + 1);
        var source = codes[0] * Unit;
        var destination = codes[1] * Unit;
        var map = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(source, destination);
        return Near(map.Apply(D50), D50)
            && Near(map.Apply(new(D50.X * source, source, D50.Z * source)), new(D50.X * destination, destination, D50.Z * destination));
    }

    /// <summary>Attempts to resolve the absolute lookup and returns its input channel count.</summary>
    /// <param name="bytes">The complete ICC file.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>The input channel count, if valid.</returns>
    private static int ReadAbsoluteChannels(byte[] bytes, CancellationToken token) =>
        IccLookupTransform.Read(IccProfile.Read(bytes, token), IccLookupIntent.AbsoluteColorimetric, token).ChannelCount;

    /// <summary>Checks all coordinates against the tolerance for encoded media white.</summary>
    /// <param name="actual">The decoded XYZ colour.</param>
    /// <param name="expected">The reference XYZ colour.</param>
    /// <returns>Whether every component is within tolerance.</returns>
    private static bool Near(IccXyz actual, IccXyz expected) =>
        Math.Abs(actual.X - expected.X) < WhiteTolerance && Math.Abs(actual.Y - expected.Y) < WhiteTolerance && Math.Abs(actual.Z - expected.Z) < WhiteTolerance;
}
