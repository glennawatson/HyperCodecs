// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG coding processes against independent reference pixels and bounded mutations.</summary>
public class JpegDecodersTests
{
    /// <summary>The maximum output difference allowed for inverse discrete cosine transform rounding.</summary>
    private const int DiscreteCosineTransformTolerance = 1;

    /// <summary>The fixed seed used to choose entropy mutations.</summary>
    private const int MutationSeed = 0x1781;

    /// <summary>The number of entropy mutations per coding process.</summary>
    private const int MutationCount = 32;

    /// <summary>The number of possible bit positions in an entropy byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The SOF height offset measured backwards from the first component descriptor.</summary>
    private const int HeightFromComponents = 5;

    /// <summary>The size of a basic DNL segment including its marker and length field.</summary>
    private const int DefineNumberOfLinesBytes = 6;

    /// <summary>The DNL segment length including its length field, as defined by T.81.</summary>
    private const int DefineNumberOfLinesLength = 4;

    /// <summary>Compares exact lossless RGBA8 and full-depth samples with libjpeg-turbo output.</summary>
    /// <param name="name">The independently encoded JPEG.</param>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("image-lossless-16.jpg")]
    [Arguments("image-lossless-point-transform.jpg")]
    public async Task Decode_LosslessRedGreenBlue_MatchesReference(string name, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(name), cancellationToken);
        var expected = await File.ReadAllTextAsync(Fixture($"{name}.sha256"), cancellationToken);
        var rawExpected = await File.ReadAllTextAsync(Fixture($"{name}.raw.sha256"), cancellationToken);
        var header = JpegHeader.Read(source, sizeOnly: true, cancellationToken);
        var redGreenBlueAlpha = new byte[header.Size.RedGreenBlueAlphaByteCount];
        var raw = new ushort[header.Size.Width * header.Size.Height * header.Components];
        await Assert.That(ImageDecoders.Decode(source, redGreenBlueAlpha, cancellationToken)).IsEqualTo(header.Size);
        await Assert.That(JpegLossless.DecodeRaw(source, raw, cancellationToken)).IsEqualTo(header.Size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(redGreenBlueAlpha))).IsEqualTo(expected.Trim());
        await Assert.That(HashRaw(raw)).IsEqualTo(rawExpected.Trim());
    }

    /// <summary>Rejects a short lossless sample buffer before writing any sample.</summary>
    /// <param name="cancellationToken">Cancels reading the input and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeRaw_ShortDestination_ThrowsBeforeWriting(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture("image-lossless-16.jpg"), cancellationToken);
        var header = JpegHeader.Read(source, sizeOnly: true, cancellationToken);
        var samples = new ushort[(header.Size.Width * header.Size.Height * header.Components) - 1];
        samples[0] = ushort.MaxValue;

        await Assert.That(() => JpegLossless.DecodeRaw(source, samples, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(samples[0]).IsEqualTo(ushort.MaxValue);
    }

    /// <summary>Compares 12-bit extended sequential grayscale with independently reconstructed pixels.</summary>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_ExtendedSequentialTwelveBit_MatchesReference(CancellationToken cancellationToken)
    {
        var jpeg = await File.ReadAllBytesAsync(Fixture("image-extended-12.jpg"), cancellationToken);
        var png = await File.ReadAllBytesAsync(Fixture("image-extended-12-reference.png"), cancellationToken);
        var expectedHash = await File.ReadAllTextAsync(Fixture("image-extended-12.jpg.sha256"), cancellationToken);
        var size = ImageDecoders.GetSize(png, cancellationToken);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[expected.Length];
        await Assert.That(ImageDecoders.Decode(png, expected, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(expected))).IsEqualTo(expectedHash.Trim());
        await Assert.That(ImageDecoders.Decode(jpeg, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(MaximumDifference(actual, expected)).IsLessThanOrEqualTo(DiscreteCosineTransformTolerance);
    }

    /// <summary>Uses a DNL segment to supply or replace the image height at the first scan's end.</summary>
    /// <param name="frameHeight">The placeholder height in the frame header.</param>
    /// <param name="cancellationToken">Cancels fixture reading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Decode_DefineNumberOfLines_PreservesPixels(int frameHeight, CancellationToken cancellationToken)
    {
        var baseline = await File.ReadAllBytesAsync(Fixture("image-baseline.jpg"), cancellationToken);
        var header = JpegHeader.Read(baseline, sizeOnly: true, cancellationToken);
        var source = WithNumberOfLines(baseline, header, (ushort)frameHeight);
        var expected = new byte[header.Size.RedGreenBlueAlphaByteCount];
        var actual = new byte[expected.Length];
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(header.Size);
        _ = ImageDecoders.Decode(baseline, expected, cancellationToken);
        await Assert.That(ImageDecoders.Decode(source, actual, cancellationToken)).IsEqualTo(header.Size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that bounded mutations either decode or fail with an invalid-data error.</summary>
    /// <param name="name">The unmodified JPEG fixture.</param>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("image-baseline.jpg")]
    [Arguments("image-progressive.jpg")]
    [Arguments("image-lossless-16.jpg")]
    public async Task Decode_EntropyMutations_RejectsSafely(string name, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(name), cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var target = new byte[size.RedGreenBlueAlphaByteCount];
        var mutated = source.ToArray();
        var start = FirstEntropyOffset(source);
        var random = new SeededRandom(MutationSeed);
        for (var iteration = 0; iteration < MutationCount; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = random.Next(start, mutated.Length);
            var changed = (byte)(mutated[index] ^ (1 << random.Next(ByteBits)));
            if (mutated[index] == byte.MaxValue || changed == byte.MaxValue || mutated[index - 1] == byte.MaxValue)
            {
                continue;
            }

            mutated[index] = changed;
            var decoded = DecodeMutation(mutated, target, cancellationToken);
            mutated[index] = source[index];
            if (decoded is { } result)
            {
                await Assert.That(result).IsEqualTo(size);
            }
        }
    }

    /// <summary>Inserts a DNL segment after the baseline fixture's single scan.</summary>
    /// <param name="source">The fixture ending in its EOI marker.</param>
    /// <param name="header">The fixture's original frame geometry.</param>
    /// <param name="frameHeight">The replacement height in the early frame header.</param>
    /// <returns>The encoded JPEG with the original height moved to DNL.</returns>
    private static byte[] WithNumberOfLines(ReadOnlySpan<byte> source, in JpegHeader header, ushort frameHeight)
    {
        var result = new byte[source.Length + DefineNumberOfLinesBytes];
        var end = source.Length - sizeof(ushort);
        source[..end].CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(header.ComponentsOffset - HeightFromComponents), frameHeight);
        var marker = result.AsSpan(end, DefineNumberOfLinesBytes);
        marker[0] = byte.MaxValue;
        marker[1] = (byte)JpegMarker.DefineNumberOfLines;
        BinaryPrimitives.WriteUInt16BigEndian(marker[sizeof(ushort)..], DefineNumberOfLinesLength);
        BinaryPrimitives.WriteUInt16BigEndian(marker[(DefineNumberOfLinesBytes - sizeof(ushort))..], (ushort)header.Size.Height);
        source[end..].CopyTo(result.AsSpan(end + DefineNumberOfLinesBytes));
        return result;
    }

    /// <summary>Decodes one mutation, treating malformed files as a valid result of the fuzzer.</summary>
    /// <param name="source">The altered JPEG.</param>
    /// <param name="target">The unchanged output buffer from the seed dimensions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions, or null if the mutation was rejected.</returns>
    private static ImageSize? DecodeMutation(ReadOnlyMemory<byte> source, Span<byte> target, CancellationToken cancellationToken)
    {
        try
        {
            return ImageDecoders.Decode(source, target, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Finds the first entropy byte without changing any allocation-relevant header fields.</summary>
    /// <param name="source">A valid encoded fixture.</param>
    /// <returns>The offset following the first scan header.</returns>
    private static int FirstEntropyOffset(ReadOnlySpan<byte> source)
    {
        var remaining = source[sizeof(ushort)..];
        JpegMarker marker;
        do
        {
            marker = JpegHeader.ReadMarker(ref remaining);
            _ = JpegHeader.ReadSegment(ref remaining);
        }
        while (marker != JpegMarker.StartOfScan);

        return source.Length - remaining.Length;
    }

    /// <summary>Hashes the raw sample values in a platform-independent byte order.</summary>
    /// <param name="samples">The reconstructed interleaved component values.</param>
    /// <returns>The reference SHA-256 value.</returns>
    private static string HashRaw(ReadOnlySpan<ushort> samples)
    {
        var bytes = new byte[samples.Length * sizeof(ushort)];
        for (var index = 0; index < samples.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(index * sizeof(ushort)), samples[index]);
        }

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    /// <summary>Measures the largest absolute difference between the reference and decoder output.</summary>
    /// <param name="actual">The decoder output.</param>
    /// <param name="expected">The independent reference.</param>
    /// <returns>The maximum individual byte error.</returns>
    private static int MaximumDifference(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected)
    {
        var maximum = 0;
        for (var index = 0; index < actual.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(actual[index] - expected[index]));
        }

        return maximum;
    }

    /// <summary>Locates an input or expected digest beside the test assembly.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
