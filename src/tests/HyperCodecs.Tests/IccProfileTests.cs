// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks ICC tag bounds and matrix transforms against independent profiles.</summary>
public class IccProfileTests
{
    /// <summary>The CC0 v4 sRGB profile containing a parametric curve.</summary>
    private const string SrgbV4 = "image-icc-srgb-v4.icc";

    /// <summary>The CC0 v2 sRGB profile containing a sampled curve.</summary>
    private const string SrgbV2 = "image-icc-srgb-v2-magic.icc";

    /// <summary>The CC0 grayscale profile with the sRGB response.</summary>
    private const string GrayV4 = "image-icc-sgrey-v4.icc";

    /// <summary>The red-green-blue device color space signature.</summary>
    private const uint RedGreenBlueSignature = 0x52474220;

    /// <summary>The red tone response tag signature.</summary>
    private const uint RedCurveSignature = 0x72545243;

    /// <summary>The green tone response tag signature.</summary>
    private const uint GreenCurveSignature = 0x67545243;

    /// <summary>The maximum difference from the published D50-adapted sRGB coordinates.</summary>
    private const double SrgbTolerance = 0.0002;

    /// <summary>The size of one red-green-blue pixel in bytes.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The first ICC tag signature offset.</summary>
    private const int FirstTagSignature = 132;

    /// <summary>The second ICC tag signature offset.</summary>
    private const int SecondTagSignature = 144;

    /// <summary>The byte offset of the first tag element location.</summary>
    private const int FirstTagLocation = 136;

    /// <summary>The byte offset of the second tag element location.</summary>
    private const int SecondTagLocation = 148;

    /// <summary>The byte offset of the second tag element length.</summary>
    private const int SecondTagLength = 152;

    /// <summary>The smallest permitted tag element length.</summary>
    private const int MinimumTagLength = 8;

    /// <summary>The red sRGB primary in D50 XYZ.</summary>
    private static readonly IccXyz SrgbRed = new(0.43607, 0.22249, 0.01392);

    /// <summary>The green sRGB primary in D50 XYZ.</summary>
    private static readonly IccXyz SrgbGreen = new(0.38506, 0.71689, 0.09710);

    /// <summary>The blue sRGB primary in D50 XYZ.</summary>
    private static readonly IccXyz SrgbBlue = new(0.14308, 0.06062, 0.71391);

    /// <summary>The D50 color at the IEC sRGB transfer function's response to 128/255.</summary>
    private static readonly IccXyz SrgbMiddleGray = new(0.20813, 0.21586, 0.17806);

    /// <summary>The ICC connection space reference white.</summary>
    private static readonly IccXyz D50White = new(0.96420, 1, 0.82491);

    /// <summary>Checks the parsed header and the shared channel curve elements.</summary>
    /// <param name="fixture">The independently authored profile.</param>
    /// <param name="majorVersion">The expected major version.</param>
    /// <param name="curveType">The expected type signature.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(SrgbV2, 2, 0x63757276U)]
    [Arguments(SrgbV4, 4, 0x70617261U)]
    public async Task Read_SrgbProfile_ExposesHeaderAndSharedCurves(string fixture, int majorVersion, uint curveType, CancellationToken cancellationToken)
    {
        var bytes = await ReadFixtureAsync(fixture, cancellationToken);
        var profile = IccProfile.Read(bytes, cancellationToken);
        var header = profile.Header;
        var red = profile.GetTag(RedCurveSignature, cancellationToken);
        var green = profile.GetTag(GreenCurveSignature, cancellationToken);
        var actualType = BinaryPrimitives.ReadUInt32BigEndian(red);
        var sameBytes = red.SequenceEqual(green);
        var signatures = new uint[profile.TagCount];
        for (var index = 0; index < signatures.Length; index++)
        {
            signatures[index] = profile.GetTagSignature(index);
        }

        var missing = profile.GetTag(0, cancellationToken).IsEmpty;
        await Assert.That(header.Length).IsEqualTo(bytes.Length);
        await Assert.That((int)header.MajorVersion).IsEqualTo(majorVersion);
        await Assert.That(header.ColorSpace).IsEqualTo(RedGreenBlueSignature);
        await Assert.That(actualType).IsEqualTo(curveType);
        await Assert.That(sameBytes).IsTrue();
        await Assert.That(signatures).Contains(RedCurveSignature);
        await Assert.That(missing).IsTrue();
    }

    /// <summary>Checks the red-green-blue matrix and both forms of tone response curve.</summary>
    /// <param name="fixture">The independently authored profile.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(SrgbV2)]
    [Arguments(SrgbV4)]
    public async Task Transform_SrgbPrimariesAndMidGray_MatchesD50Xyz(string fixture, CancellationToken cancellationToken)
    {
        const byte MiddleGray = 128;
        const int SampleCount = 5;
        const int BlueIndex = 2;
        const int GrayIndex = 3;
        IccXyz black = default;
        var bytes = await ReadFixtureAsync(fixture, cancellationToken);
        var transform = IccMatrixTransform.Read(IccProfile.Read(bytes, cancellationToken), cancellationToken);
        var channels = transform.ChannelCount;
        var colors = new IccXyz[SampleCount];
        transform.Transform(
            [byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, MiddleGray, MiddleGray, MiddleGray, 0, 0, 0],
            colors,
            cancellationToken);

        await Assert.That(channels).IsEqualTo(RedGreenBlueChannels);
        await CheckColorAsync(colors[0], SrgbRed);
        await CheckColorAsync(colors[1], SrgbGreen);
        await CheckColorAsync(colors[BlueIndex], SrgbBlue);
        await CheckColorAsync(colors[GrayIndex], SrgbMiddleGray);
        await Assert.That(colors[^1]).IsEqualTo(black);
    }

    /// <summary>Checks that grayscale data maps to the D50 neutral axis.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task Transform_GrayscaleProfile_ProducesNeutralXyz(CancellationToken cancellationToken)
    {
        const byte MiddleGray = 128;
        const int SampleCount = 3;
        IccXyz black = default;
        var bytes = await ReadFixtureAsync(GrayV4, cancellationToken);
        var transform = IccMatrixTransform.Read(IccProfile.Read(bytes, cancellationToken), cancellationToken);
        var channels = transform.ChannelCount;
        var colors = new IccXyz[SampleCount];
        transform.Transform([0, MiddleGray, byte.MaxValue], colors, cancellationToken);

        await Assert.That(channels).IsEqualTo(1);
        await Assert.That(colors[0]).IsEqualTo(black);
        await CheckColorAsync(colors[1], SrgbMiddleGray);
        await CheckColorAsync(colors[^1], D50White);
    }

    /// <summary>Checks the directory length, tag ranges, uniqueness, and overlap guards.</summary>
    /// <param name="offset">The offset of the big-endian field to corrupt.</param>
    /// <param name="value">The replacement field value.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments(0, uint.MaxValue)]
    [Arguments(36, 0U)]
    [Arguments(128, uint.MaxValue)]
    [Arguments(136, 132U)]
    [Arguments(136, 1U)]
    [Arguments(136, uint.MaxValue - 3)]
    [Arguments(140, 1U)]
    [Arguments(140, uint.MaxValue)]
    public async Task Read_CorruptField_Throws(int offset, uint value, CancellationToken cancellationToken)
    {
        var bytes = await ReadFixtureAsync(SrgbV4, cancellationToken);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), value);
        await Assert.That(() => IccProfile.Read(bytes, cancellationToken).TagCount).Throws<InvalidDataException>();
    }

    /// <summary>Checks that two directory entries cannot use the same tag signature.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task Read_DuplicateSignature_Throws(CancellationToken cancellationToken)
    {
        var bytes = await ReadFixtureAsync(SrgbV4, cancellationToken);
        bytes.AsSpan(FirstTagSignature, sizeof(uint)).CopyTo(bytes.AsSpan(SecondTagSignature));
        await Assert.That(() => IccProfile.Read(bytes, cancellationToken).TagCount).Throws<InvalidDataException>();
    }

    /// <summary>Checks that adjacent tags cannot share only part of an element.</summary>
    /// <param name="fixture">The independently authored profile.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments(SrgbV2)]
    [Arguments(SrgbV4)]
    public async Task Read_PartiallyOverlappingElements_Throws(string fixture, CancellationToken cancellationToken)
    {
        var bytes = await ReadFixtureAsync(fixture, cancellationToken);
        var firstOffset = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(FirstTagLocation));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(SecondTagLocation), firstOffset + sizeof(uint));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(SecondTagLength), MinimumTagLength);
        await Assert.That(() => IccProfile.Read(bytes, cancellationToken).TagCount).Throws<InvalidDataException>();
    }

    /// <summary>Checks that legacy packing is rejected when the description uses its ScriptCode text.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task Read_OverlapWithActiveScriptCode_Throws(CancellationToken cancellationToken)
    {
        const int ScriptCodeCountOffset = 0x10B;
        var bytes = await ReadFixtureAsync(SrgbV2, cancellationToken);
        bytes[ScriptCodeCountOffset] = 1;
        await Assert.That(() => IccProfile.Read(bytes, cancellationToken).TagCount).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an incomplete red-green-blue sample does not write outside the destination.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task Transform_PartialPixelOrSmallOutput_Throws(CancellationToken cancellationToken)
    {
        var bytes = await ReadFixtureAsync(SrgbV4, cancellationToken);
        await Assert.That(() => ConvertProfile(bytes, [0, 0], new IccXyz[1], cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => ConvertProfile(bytes, [0, 0, 0], [], cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a canceled profile read reports cancellation before accessing an invalid header.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task Read_Canceled_Throws()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(() => IccProfile.Read([], canceled.Token).TagCount).Throws<OperationCanceledException>();
    }

    /// <summary>Checks that the accelerated and scalar red-green-blue matrix paths agree for signed colorants.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task Multiply_SignedColorants_MatchesScalarFallback()
    {
        const double Half = 0.5;
        const double Quarter = 0.25;
        IccRedGreenBlueMatrix matrix = new(new(1, 0, -Half), new(-Quarter, 1, 0), new(Half, Quarter, 1));
        var expected = matrix.MultiplyScalar(Quarter, Half, 1);
        var actual = matrix.Multiply(Quarter, Half, 1);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Mutates independent ICC profiles using a fixed seed and limits all read and write buffers.</summary>
    /// <param name="fixture">The source profile to mutate.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(SrgbV2)]
    [Arguments(SrgbV4)]
    [Arguments(GrayV4)]
    public async Task ReadAndTransform_BoundedMutations_EitherRejectOrReturnFiniteColors(string fixture, CancellationToken cancellationToken)
    {
        const int Mutations = 256;
        const int BitCount = 8;
        const int Seed = 2_026;
        var original = await ReadFixtureAsync(fixture, cancellationToken);
        var candidate = new byte[original.Length];
        var random = new SeededRandom(Seed);
        var accepted = 0;
        var rejected = 0;
        var invalidColors = 0;
        for (var iteration = 0; iteration < Mutations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            original.CopyTo(candidate, 0);
            candidate[random.Next(candidate.Length)] ^= (byte)(1 << random.Next(BitCount));
            var result = CheckCandidate(candidate, cancellationToken);
            switch (result)
            {
                case true:
                {
                    accepted++;
                    break;
                }

                case false:
                {
                    invalidColors++;
                    break;
                }

                default:
                {
                    rejected++;
                    break;
                }
            }
        }

        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
        await Assert.That(invalidColors).IsEqualTo(0);
    }

    /// <summary>Checks a mutated profile without treating unrelated exceptions as valid rejections.</summary>
    /// <param name="candidate">The bounded profile buffer.</param>
    /// <param name="cancellationToken">Cancels parsing or conversion.</param>
    /// <returns>Whether the produced color is finite, or null if parsing rejects the profile.</returns>
    private static bool? CheckCandidate(byte[] candidate, CancellationToken cancellationToken)
    {
        try
        {
            const byte Midpoint = 128;
            ReadOnlySpan<byte> samples = [Midpoint, byte.MaxValue, 0];
            Span<IccXyz> output = stackalloc IccXyz[1];
            var profile = IccProfile.Read(candidate, cancellationToken);
            var transform = IccMatrixTransform.Read(profile, cancellationToken);
            transform.Transform(samples[..transform.ChannelCount], output, cancellationToken);
            var (x, y, z) = output[0];
            return double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reads a CC0 profile from saucecontrol's Compact-ICC-Profiles at commit bdd84663061bc4ae95ca70decff54f581e27f702.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The profile file contents.</returns>
    private static Task<byte[]> ReadFixtureAsync(string name, CancellationToken cancellationToken) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), cancellationToken);

    /// <summary>Converts pixels from a profile without keeping a borrowed transform across an asynchronous assertion.</summary>
    /// <param name="profile">The encoded ICC profile.</param>
    /// <param name="source">The input pixels.</param>
    /// <param name="output">The destination pixels.</param>
    /// <param name="cancellationToken">Cancels parsing or conversion.</param>
    private static void ConvertProfile(byte[] profile, byte[] source, IccXyz[] output, CancellationToken cancellationToken) =>
        IccMatrixTransform.Read(IccProfile.Read(profile, cancellationToken), cancellationToken).Transform(source, output, cancellationToken);

    /// <summary>Compares the D50 values within the source profiles' fixed-point precision.</summary>
    /// <param name="actual">The transformed color.</param>
    /// <param name="expected">The reference XYZ coordinates.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task CheckColorAsync(IccXyz actual, IccXyz expected)
    {
        await Assert.That(actual.X).IsEqualTo(expected.X).Within(SrgbTolerance);
        await Assert.That(actual.Y).IsEqualTo(expected.Y).Within(SrgbTolerance);
        await Assert.That(actual.Z).IsEqualTo(expected.Z).Within(SrgbTolerance);
    }
}
