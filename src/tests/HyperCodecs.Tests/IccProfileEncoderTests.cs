// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks ICC v2.2 serialization against the normative byte layout and the profile reader.</summary>
public sealed class IccProfileEncoderTests
{
    /// <summary>The independently computed size of the fixed red-green-blue test profile.</summary>
    private const int ExpectedLength = 476;

    /// <summary>The version field followed by the device class and colour spaces.</summary>
    private const int VersionOffset = 8;

    /// <summary>The six creation timestamp words.</summary>
    private const int DateOffset = 24;

    /// <summary>The D50 illuminant triplet in signed 15.16 format.</summary>
    private const int IlluminantOffset = 68;

    /// <summary>The first byte of the creator field, which is left zero along with the reserved bytes.</summary>
    private const int ReservedOffset = 80;

    /// <summary>The first byte of the directory count.</summary>
    private const int TagCountOffset = 128;

    /// <summary>The ICC v2 curve header including the sample count.</summary>
    private const int CurveEntriesOffset = 12;

    /// <summary>The four-character red curve directory signature.</summary>
    private const uint RedCurve = 0x72545243;

    /// <summary>The four-character green curve directory signature.</summary>
    private const uint GreenCurve = 0x67545243;

    /// <summary>The four-character blue curve directory signature.</summary>
    private const uint BlueCurve = 0x62545243;

    /// <summary>The three red-green-blue channels.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The largest generated curve, crossing a bulk conversion boundary.</summary>
    private const int MaximumCurveEntries = 5_000;

    /// <summary>The number of bounded CsCheck trials.</summary>
    private const int FuzzCases = 64;

    /// <summary>The fixed seed used to reproduce generated curves.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>The unsigned 8.8 representation of a gamma of two.</summary>
    private static readonly ushort[] GammaCurve = [0x0200];

    /// <summary>The three entries in the sampled transfer function.</summary>
    private static readonly ushort[] SampledCurve = [0, 0x8000, ushort.MaxValue];

    /// <summary>The fixed test profile has identity, gamma 2, and sampled channel curves.</summary>
    private static readonly IccRedGreenBlueDisplayProfile Example = new(
        "RGB",
        "CC0",
        new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
        new(0xF6D6 / 65_536.0, 1, 0xD32D / 65_536.0),
        new(new(0.5, 0.25, 0.125), ReadOnlyMemory<ushort>.Empty),
        new(new(0.375, 0.6875, 0.125), GammaCurve),
        new(new(0x16D6 / 65_536.0, 0.0625, 0x932D / 65_536.0), SampledCurve));

    /// <summary>The byte layout for the directory, including the count, calculated from ICC.1:1998-09 §6.2.</summary>
    private static readonly byte[] ExpectedDirectory =
    [
        0, 0, 0, 0x09,
        .."desc"u8, 0, 0, 0, 0xF0, 0, 0, 0, 0x5E,
        .."cprt"u8, 0, 0, 0x01, 0x50, 0, 0, 0, 0x0C,
        .."wtpt"u8, 0, 0, 0x01, 0x5C, 0, 0, 0, 0x14,
        .."rXYZ"u8, 0, 0, 0x01, 0x70, 0, 0, 0, 0x14,
        .."rTRC"u8, 0, 0, 0x01, 0x84, 0, 0, 0, 0x0C,
        .."gXYZ"u8, 0, 0, 0x01, 0x90, 0, 0, 0, 0x14,
        .."gTRC"u8, 0, 0, 0x01, 0xA4, 0, 0, 0, 0x0E,
        .."bXYZ"u8, 0, 0, 0x01, 0xB4, 0, 0, 0, 0x14,
        .."bTRC"u8, 0, 0, 0x01, 0xC8, 0, 0, 0, 0x12,
    ];

    /// <summary>Checks the exact bytes of the header, tag table, and alignment padding over reused storage.</summary>
    /// <param name="cancellationToken">Cancels serialization.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Encode_RedGreenBlueDisplay_WritesVersionTwoHeaderAndAlignedDirectory(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>(ExpectedLength);
        writer.GetSpan(ExpectedLength).Fill(byte.MaxValue);
        var size = IccProfileEncoder.GetEncodedSize(Example, cancellationToken);
        IccProfileEncoder.Encode(Example, writer, cancellationToken);
        var bytes = writer.WrittenSpan;

        var length = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        var header = bytes[VersionOffset..DateOffset].SequenceEqual<byte>([0x02, 0x20, 0, 0, .."mntrRGB XYZ "u8]);
        var date = bytes[DateOffset..IlluminantOffset].StartsWith<byte>([0x07, 0xEA, 0, 1, 0, 0x02, 0, 0x03, 0, 0x04, 0, 0x05, .."acsp"u8]);
        var illuminant = bytes[IlluminantOffset..ReservedOffset].SequenceEqual<byte>([0, 0, 0xF6, 0xD6, 0, 1, 0, 0, 0, 0, 0xD3, 0x2D]);
        var reserved = bytes[ReservedOffset..TagCountOffset].IndexOfAnyExcept((byte)0) < 0;
        var directory = bytes[TagCountOffset..].StartsWith(ExpectedDirectory);
        var padding = bytes[^sizeof(ushort)..].SequenceEqual<byte>([0, 0]);

        await Assert.That(size).IsEqualTo(ExpectedLength);
        await Assert.That(writer.WrittenCount).IsEqualTo(ExpectedLength);
        await Assert.That(length).IsEqualTo((uint)ExpectedLength);
        await Assert.That(header).IsTrue();
        await Assert.That(date).IsTrue();
        await Assert.That(illuminant).IsTrue();
        await Assert.That(reserved).IsTrue();
        await Assert.That(directory).IsTrue();
        await Assert.That(padding).IsTrue();
    }

    /// <summary>Checks all supported curve forms and that the matrix result matches the submitted colorants.</summary>
    /// <param name="cancellationToken">Cancels serialization or parsing.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Encode_IdentityGammaAndSamples_AreReadableAndTransformColors(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        IccProfileEncoder.Encode(Example, writer, cancellationToken);
        var profile = IccProfile.Read(writer.WrittenSpan, cancellationToken);
        var redCurve = profile.GetTag(RedCurve, cancellationToken).SequenceEqual<byte>([.."curv"u8, 0, 0, 0, 0, 0, 0, 0, 0]);
        var greenCurve = profile.GetTag(GreenCurve, cancellationToken).SequenceEqual<byte>([.."curv"u8, 0, 0, 0, 0, 0, 0, 0, 1, 0x02, 0]);
        var blueCurve = profile.GetTag(BlueCurve, cancellationToken).SequenceEqual<byte>([.."curv"u8, 0, 0, 0, 0, 0, 0, 0, 0x03, 0, 0, 0x80, 0, 0xFF, 0xFF]);
        var transform = IccMatrixTransform.Read(profile, cancellationToken);
        var output = new IccXyz[RedGreenBlueChannels];
        transform.Transform([0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF], output, cancellationToken);

        await Assert.That(redCurve).IsTrue();
        await Assert.That(greenCurve).IsTrue();
        await Assert.That(blueCurve).IsTrue();
        await Assert.That(output[0]).IsEqualTo(Example.Red.Colorant);
        await Assert.That(output[1]).IsEqualTo(Example.Green.Colorant);
        await Assert.That(output[^1]).IsEqualTo(Example.Blue.Colorant);
    }

    /// <summary>Checks that non-ASCII and embedded null characters are rejected without publishing bytes.</summary>
    /// <param name="description">The invalid invariant description.</param>
    /// <param name="cancellationToken">Cancels serialization.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("Grün")]
    [Arguments("R\0GB")]
    public async Task Encode_InvalidDescription_LeavesWriterUnchanged(string description, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var profile = Example with { Description = description };
        await Assert.That(() => IccProfileEncoder.Encode(profile, writer, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that XYZ values outside the v2 range cannot be encoded or published.</summary>
    /// <param name="value">The invalid XYZ component.</param>
    /// <param name="cancellationToken">Cancels serialization.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(-1.0)]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(32_768.0)]
    public async Task Encode_InvalidColorant_LeavesWriterUnchanged(double value, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var profile = Example with { Red = Example.Red with { Colorant = new(value, 0, 0) } };
        await Assert.That(() => IccProfileEncoder.Encode(profile, writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that pre-cancelled operations do not publish bytes.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Encode_Cancelled_LeavesWriterUnchanged(CancellationToken cancellationToken)
    {
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await stopped.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => IccProfileEncoder.Encode(Example, writer, stopped.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes curve lengths and values while checking every written sample and the declared size.</summary>
    /// <param name="cancellationToken">Cancels each generated case.</param>
    /// <returns>A task representing the generated assertions.</returns>
    [Test]
    public Task Encode_BoundedGeneratedCurves_PreservesEverySample(CancellationToken cancellationToken) =>
        Gen.Int[0, MaximumCurveEntries]
            .SelectMany(static count => Gen.Int[1, ushort.MaxValue].Array[count])
            .SampleAsync(samples => AssertSamplesAsync(samples, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks the profile size and original sample values using the main profile reader.</summary>
    /// <param name="samples">The generated positive unsigned curve entries.</param>
    /// <param name="cancellationToken">Cancels serialization and reading.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task AssertSamplesAsync(int[] samples, CancellationToken cancellationToken)
    {
        var entries = new ushort[samples.Length];
        for (var index = 0; index < samples.Length; index++)
        {
            entries[index] = (ushort)samples[index];
        }

        var input = Example with { Red = Example.Red with { Curve = entries } };
        var writer = new ArrayBufferWriter<byte>();
        var length = IccProfileEncoder.GetEncodedSize(input, cancellationToken);
        IccProfileEncoder.Encode(input, writer, cancellationToken);
        var profile = IccProfile.Read(writer.WrittenSpan, cancellationToken);
        var tag = profile.GetTag(RedCurve, cancellationToken);
        var count = BinaryPrimitives.ReadUInt32BigEndian(tag[(CurveEntriesOffset - sizeof(uint))..]);
        var exact = IdenticalSamples(tag[CurveEntriesOffset..], entries, cancellationToken);
        await Assert.That(writer.WrittenCount).IsEqualTo(length);
        await Assert.That(count).IsEqualTo((uint)entries.Length);
        await Assert.That(exact).IsTrue();
    }

    /// <summary>Compares every source sample with its encoded unsigned big-endian value.</summary>
    /// <param name="data">The tag payload after the count.</param>
    /// <param name="source">The original curve values.</param>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>True when the encoded curve is byte-accurate.</returns>
    private static bool IdenticalSamples(ReadOnlySpan<byte> data, ReadOnlySpan<ushort> source, CancellationToken cancellationToken)
    {
        if (data.Length != source.Length * sizeof(ushort))
        {
            return false;
        }

        for (var index = 0; index < source.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BinaryPrimitives.ReadUInt16BigEndian(data[(index * sizeof(ushort))..]) != source[index])
            {
                return false;
            }
        }

        return true;
    }
}
