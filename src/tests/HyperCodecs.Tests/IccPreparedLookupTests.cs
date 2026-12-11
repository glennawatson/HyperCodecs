// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks the prepared ICC lookup against the exact per-pixel transform.</summary>
public sealed class IccPreparedLookupTests
{
    /// <summary>The cyan-magenta-yellow-black channel count of the test profiles.</summary>
    private const int Channels = IccLookupTestInput.Channels;

    /// <summary>The bits in one sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes in one blue-green-red-alpha pixel.</summary>
    private const int BlueGreenRedAlpha = ImageSize.PixelBytes;

    /// <summary>The bytes in one red-green-blue pixel.</summary>
    private const int RedGreenBlue = IccLookupTestInput.Outputs;

    /// <summary>The most a prepared channel may differ from the exact transform, in sRGB codes.</summary>
    private const int Tolerance = 1;

    /// <summary>The pixels in a generated row.</summary>
    private const int RowPixels = 64;

    /// <summary>The black luminance of the black-point mapping case.</summary>
    private const double BlackLuminance = 0.125;

    /// <summary>The generated cases.</summary>
    private const int Cases = 300;

    /// <summary>Lists the test profiles: legacy byte and word tables, and v4 multi-stage lookups, in XYZ and Lab.</summary>
    /// <returns>Each profile with a readable name.</returns>
    public static IEnumerable<Func<PreparedProfile>> Profiles() =>
    [
        static () => new("legacy byte XYZ", IccLookupTestInput.Create(wide: false, lab: false), Absolute: false),
        static () => new("legacy word Lab", IccLookupTestInput.Create(wide: true, lab: true), Absolute: false),
        static () => new("v4 Lab", IccRenderingTestProfile.CreateLookup(staged: true, lab: true, relative: true), Absolute: true),
        static () => new("v4 XYZ", IccRenderingTestProfile.CreateLookup(staged: true, lab: false, relative: false), Absolute: true),
    ];

    /// <summary>Checks the line, plane and tetrahedral interpolation paths against direct profile conversion.</summary>
    /// <param name="device">The profile's device colour space.</param>
    /// <param name="channels">The number of channels in the device space.</param>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>A task representing the comparisons.</returns>
    [Test]
    [Arguments("GRAY", 1)]
    [Arguments("2CLR", 2)]
    [Arguments("RGB ", 3)]
    public async Task Transform_FewerThanFourChannels_MatchesDirectConversion(string device, int channels, CancellationToken token)
    {
        const int Seed = 1527;
        var source = new byte[RowPixels * channels];
        new SeededRandom(Seed).NextBytes(source);
        source.AsSpan(0, channels).Fill(byte.MaxValue);
        source.AsSpan(0, channels).CopyTo(source.AsSpan(channels));
        var profile = IccLookupTestInput.Create(wide: false, lab: false, Encoding.ASCII.GetBytes(device), channels);
        await Assert.That(MaximumDifference(profile, IccLookupIntent.RelativeColorimetric, default, source, token)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks random pixels convert within one code of the exact transform for every intent and the black-point mapping.</summary>
    /// <param name="profile">The profile under test.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(Profiles))]
    public async Task TransformToBlueGreenRedAlpha_RandomPixels_MatchTheExactTransform(PreparedProfile profile, CancellationToken token)
    {
        const int Seed = 1311;
        var source = new byte[RowPixels * Channels * Channels];
        new SeededRandom(Seed).NextBytes(source);
        await Assert.That(MaximumDifference(profile.Bytes, IccLookupIntent.RelativeColorimetric, default, source, token)).IsLessThanOrEqualTo(Tolerance).Because(profile.Name);
        if (profile.Absolute)
        {
            await Assert.That(MaximumDifference(profile.Bytes, IccLookupIntent.AbsoluteColorimetric, default, source, token)).IsLessThanOrEqualTo(Tolerance).Because(profile.Name);
        }

        var compensation = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(BlackLuminance, 0);
        await Assert.That(MaximumDifference(profile.Bytes, IccLookupIntent.RelativeColorimetric, compensation, source, token)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks any row of pixels, on any profile and intent, stays within one code of the exact transform.</summary>
    /// <param name="token">Cancels conversion.</param>
    [Test]
    public void TransformToBlueGreenRedAlpha_GeneratedRows_StayWithinOneCode(CancellationToken token)
    {
        var profiles = Profiles().Select(static create => create()).ToArray();
        Gen.Select(Gen.Int[0, profiles.Length - 1], Gen.Bool, Gen.Int[1, RowPixels].SelectMany(static pixels => Gen.Byte.Array[pixels * Channels]))
            .Sample(
                generated => MaximumDifference(
                    profiles[generated.Item1].Bytes,
                    generated.Item2 && profiles[generated.Item1].Absolute ? IccLookupIntent.AbsoluteColorimetric : IccLookupIntent.RelativeColorimetric,
                    default,
                    generated.Item3,
                    token) <= Tolerance,
                seed: "4Fq2Lm9xZt6w",
                iter: Cases,
                threads: 1);
    }

    /// <summary>Checks the corners of the device cube, where the tetrahedra meet the grid edges, match the exact transform.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_CubeCorners_MatchTheExactTransform(CancellationToken token)
    {
        const int Corners = 1 << Channels;
        var source = new byte[Corners * Channels];
        for (var corner = 0; corner < Corners; corner++)
        {
            for (var channel = 0; channel < Channels; channel++)
            {
                source[(corner * Channels) + channel] = ((corner >> channel) & 1) == 0 ? (byte)0 : byte.MaxValue;
            }
        }

        foreach (var create in Profiles())
        {
            var profile = create();
            await Assert.That(MaximumDifference(profile.Bytes, IccLookupIntent.RelativeColorimetric, default, source, token)).IsLessThanOrEqualTo(Tolerance).Because(profile.Name);
        }
    }

    /// <summary>Checks a row of one repeated pixel gives the same colour as converting that pixel on its own.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_RepeatedPixels_MatchOnePixel(CancellationToken token)
    {
        byte[] pixel = [12, 200, byte.MaxValue, 77];
        var row = new byte[RowPixels * Channels];
        for (var index = 0; index < RowPixels; index++)
        {
            pixel.CopyTo(row, index * Channels);
        }

        using var prepared = Prepare(IccRenderingTestProfile.CreateLookup(staged: true, lab: true, relative: true), IccLookupIntent.RelativeColorimetric, default, token);
        var single = new byte[BlueGreenRedAlpha];
        var output = new byte[RowPixels * BlueGreenRedAlpha];
        prepared.TransformToBlueGreenRedAlpha(pixel, [], single, token);
        prepared.TransformToBlueGreenRedAlpha(row, [], output, token);
        for (var index = 0; index < RowPixels; index++)
        {
            await Assert.That(output.AsSpan(index * BlueGreenRedAlpha, BlueGreenRedAlpha).SequenceEqual(single)).IsTrue();
        }
    }

    /// <summary>Checks the white all-255 pixel, whose packed key is all ones, is converted rather than taken from an empty cache.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_FirstPixelAllOnes_IsConverted(CancellationToken token)
    {
        byte[] pixel = [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue];
        await Assert.That(MaximumDifference(IccLookupTestInput.Create(wide: false, lab: false), IccLookupIntent.RelativeColorimetric, default, pixel, token)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks opacity is copied per pixel and red-green-blue output carries the same colours.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToRedGreenBlue_RandomPixels_MatchTheBlueGreenRedAlphaColours(CancellationToken token)
    {
        const int Seed = 77;
        var random = new SeededRandom(Seed);
        var source = new byte[RowPixels * Channels];
        var opacity = new byte[RowPixels];
        random.NextBytes(source);
        random.NextBytes(opacity);
        using var prepared = Prepare(IccRenderingTestProfile.CreateLookup(staged: true, lab: true, relative: true), IccLookupIntent.RelativeColorimetric, default, token);
        var colours = new byte[RowPixels * BlueGreenRedAlpha];
        var packed = new byte[RowPixels * RedGreenBlue];
        prepared.TransformToBlueGreenRedAlpha(source, opacity, colours, token);
        prepared.TransformToRedGreenBlue(source, packed, token);
        using (Assert.Multiple())
        {
            for (var index = 0; index < RowPixels; index++)
            {
                var colour = index * BlueGreenRedAlpha;
                byte[] expected = [colours[colour + RedGreenBlue - 1], colours[colour + 1], colours[colour]];
                await Assert.That(packed.AsSpan(index * RedGreenBlue, RedGreenBlue).SequenceEqual(expected)).IsTrue();
                await Assert.That(colours[colour + RedGreenBlue]).IsEqualTo(opacity[index]);
            }
        }
    }

    /// <summary>Checks partial pixels, short outputs, mismatched opacity, cancellation and use after disposal are refused.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Transform_BadArguments_Throw(CancellationToken token)
    {
        var prepared = Prepare(IccRenderingTestProfile.CreateLookup(staged: true, lab: true, relative: true), IccLookupIntent.RelativeColorimetric, default, token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using (Assert.Multiple())
        {
            await Assert.That(prepared.ChannelCount).IsEqualTo(Channels);
            await Assert.That(() => prepared.TransformToRedGreenBlue(new byte[Channels + 1], new byte[RedGreenBlue + RedGreenBlue], token)).Throws<ArgumentException>();
            await Assert.That(() => prepared.TransformToRedGreenBlue(new byte[Channels], new byte[1], token)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => prepared.TransformToBlueGreenRedAlpha(new byte[Channels], new byte[RedGreenBlue], new byte[BlueGreenRedAlpha], token)).Throws<ArgumentException>();
            await Assert.That(() => prepared.TransformToRedGreenBlue(new byte[Channels], new byte[RedGreenBlue], cancelled.Token)).Throws<OperationCanceledException>();
            prepared.Dispose();
            prepared.Dispose();
            await Assert.That(() => prepared.TransformToRedGreenBlue(new byte[Channels], new byte[RedGreenBlue], token)).Throws<ObjectDisposedException>();
        }
    }

    /// <summary>Checks an uninitialized transform cannot be prepared.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_DefaultTransform_Throws() =>
        await Assert.That(static () => default(IccLookupTransform).Prepare(CancellationToken.None)).Throws<InvalidOperationException>();

    /// <summary>Converts a row both ways and returns the largest channel difference.</summary>
    /// <param name="profileBytes">The profile.</param>
    /// <param name="intent">The rendering intent.</param>
    /// <param name="compensation">The optional black-point mapping.</param>
    /// <param name="source">The cyan-magenta-yellow-black pixels.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The largest difference in sRGB codes.</returns>
    /// <exception cref="InvalidOperationException">The profile does not prepare.</exception>
    private static int MaximumDifference(byte[] profileBytes, IccLookupIntent intent, in IccProfileConnectionSpaceAdjustment compensation, byte[] source, CancellationToken token)
    {
        var profile = IccProfile.Read(profileBytes, token);
        var transform = IccLookupTransform.Read(profile, intent, compensation, token);
        var channels = transform.ChannelCount;
        var pixels = source.Length / channels;
        var exact = new byte[pixels * BlueGreenRedAlpha];
        var fast = new byte[pixels * BlueGreenRedAlpha];

        // One pixel per call keeps the exact transform on its direct path rather than its shared-cell row path.
        for (var index = 0; index < pixels; index++)
        {
            transform.TransformToBlueGreenRedAlpha(new(source.AsSpan(index * channels, channels), 1, ByteBits), exact.AsSpan(index * BlueGreenRedAlpha, BlueGreenRedAlpha), token);
        }

        using var prepared = transform.Prepare(token) ?? throw new InvalidOperationException("The test profile should prepare.");
        prepared.TransformToBlueGreenRedAlpha(source, [], fast, token);
        var largest = 0;
        for (var index = 0; index < exact.Length; index++)
        {
            largest = Math.Max(largest, Math.Abs(exact[index] - fast[index]));
        }

        return largest;
    }

    /// <summary>Prepares a profile's lookup.</summary>
    /// <param name="profileBytes">The profile.</param>
    /// <param name="intent">The rendering intent.</param>
    /// <param name="compensation">The optional black-point mapping.</param>
    /// <param name="token">Cancels preparation.</param>
    /// <returns>The prepared lookup.</returns>
    /// <exception cref="InvalidOperationException">The profile does not prepare.</exception>
    private static IccPreparedLookup Prepare(byte[] profileBytes, IccLookupIntent intent, in IccProfileConnectionSpaceAdjustment compensation, CancellationToken token) =>
        IccLookupTransform.Read(IccProfile.Read(profileBytes, token), intent, compensation, token).Prepare(token)
        ?? throw new InvalidOperationException("The test profile should prepare.");
}
