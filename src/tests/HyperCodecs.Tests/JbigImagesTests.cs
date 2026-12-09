// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig;

namespace HyperCodecs.Tests;

/// <summary>Checks JBIG1 parsing and output against JBIG-KIT encodings.</summary>
public sealed class JbigImagesTests
{
    /// <summary>The independently encoded striped JBIG1 sample.</summary>
    private const string ThreeLineFixture = "image-jbig-three-line.jbg";

    /// <summary>The sample image width, which is not byte-aligned.</summary>
    private const int FixtureWidth = 257;

    /// <summary>The common sample image height.</summary>
    private const int FixtureHeight = 193;

    /// <summary>The number of bytes in an image height field.</summary>
    private const int HeightBytes = sizeof(uint);

    /// <summary>The offset of the declared image height.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the coding options.</summary>
    private const int OptionsOffset = 19;

    /// <summary>The option permitting a replacement height marker.</summary>
    private const byte VariableLength = 0x20;

    /// <summary>The number of bounded repeatable input variants.</summary>
    private const int FuzzCases = 64;

    /// <summary>The seed for repeatable mutations.</summary>
    private const int FuzzSeed = 82_093;

    /// <summary>The number of distinct mutation categories.</summary>
    private const int MutationKinds = 4;

    /// <summary>The guard bytes after the output span.</summary>
    private const int GuardLength = 8;

    /// <summary>The value used to detect writes past the end of the image.</summary>
    private const byte Guard = 0xa5;

    /// <summary>The number of bits in an encoded byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Gets a terminal NEWLEN specifying a height of 193 rows.</summary>
    private static ReadOnlySpan<byte> FinalLength => [0xff, 0x05, 0x00, 0x00, 0x00, 0xc1, 0xff, 0x02];

    /// <summary>Verifies dimensions and every red-green-blue-alpha channel against the source raster.</summary>
    /// <param name="name">The independently encoded JBIG1 image.</param>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ThreeLineFixture)]
    [Arguments("image-jbig-two-line-reset.jbg")]
    public async Task Decode_IndependentImage_MatchesReference(string name, CancellationToken cancellationToken)
    {
        var path = Fixture(name);
        var encoded = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = JbigImages.GetSize(encoded, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = JbigImages.Decode(encoded, output, cancellationToken);
        await Assert.That(size).IsEqualTo(new(FixtureWidth, FixtureHeight));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Verifies that the new height can replace an unknown length after the last coded stripe.</summary>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TerminalNewLength_UsesEffectiveDimensions(CancellationToken cancellationToken)
    {
        var path = Fixture(ThreeLineFixture);
        var original = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        byte[] encoded = [.. original, .. FinalLength];
        encoded.AsSpan(HeightOffset, HeightBytes).Fill(byte.MaxValue);
        encoded[OptionsOffset] |= VariableLength;

        var size = JbigImages.GetSize(encoded, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = JbigImages.Decode(encoded, output, cancellationToken);
        await Assert.That(decoded).IsEqualTo(new(FixtureWidth, FixtureHeight));
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Verifies that arithmetic zero padding cannot substitute for a missing stripe terminator.</summary>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedLastStripe_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = await File.ReadAllBytesAsync(Fixture(ThreeLineFixture), cancellationToken);
        var size = JbigImages.GetSize(encoded, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => JbigImages.Decode(encoded.AsSpan(0, encoded.Length - 1), output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks bounded seeded byte and length mutations for stable failure and output boundaries.</summary>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MutatedStripes_RejectsInvalidDataWithoutWritingPastImage(CancellationToken cancellationToken)
    {
        var original = await File.ReadAllBytesAsync(Fixture(ThreeLineFixture), cancellationToken);
        var size = JbigImages.GetSize(original, cancellationToken);
        var length = size.RedGreenBlueAlphaByteCount;
        var guarded = new byte[length + GuardLength];
        var input = new byte[original.Length];
        var random = new SeededRandom(FuzzSeed);
        var rejected = 0;
        guarded.AsSpan(length).Fill(Guard);
        for (var iteration = 0; iteration < FuzzCases; iteration++)
        {
            original.CopyTo(input, 0);
            var count = MutateStripe(input, random, iteration % MutationKinds);
            try
            {
                var decoded = JbigImages.Decode(input.AsSpan(0, count), guarded.AsSpan(0, length), cancellationToken);
                await Assert.That(decoded).IsEqualTo(size);
            }
            catch (InvalidDataException)
            {
                rejected++;
            }

            await Assert.That(guarded.AsSpan(length).ContainsAnyExcept(Guard)).IsFalse();
        }

        await Assert.That(rejected).IsGreaterThan(0).And.IsLessThan(FuzzCases);
    }

    /// <summary>Checks the arithmetic decoder against the normative section 7.1 trace.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ArithmeticTrace_MatchesTheStandard()
    {
        var coded = Convert.FromHexString("6989995c32eafaa0d5ff00527fff00ff00ff00c00000003fff002d208291");
        var contexts = Convert.FromHexString("0fe000000f0000f0ff0000000000000000000000000000000000000000000000");
        var decoded = DecodeArithmeticTrace(coded, contexts);
        await Assert.That(Convert.ToHexStringLower(decoded)).IsEqualTo("05e000008b0001c4170000347fff1a3f951b05d81d17e7700000000006560e6a");
    }

    /// <summary>Checks that the scalar path writes the same colors and handles the same partial block as SIMD.</summary>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_MixedBilevelSamples_VectorMatchesScalar(CancellationToken cancellationToken)
    {
        byte[] samples = [0, 1, 1, 0, 0, 1, 0, 1, 1];
        var scalar = new byte[samples.Length * sizeof(uint)];
        var vector = new byte[scalar.Length];
        JbigPixels.Write(samples, scalar, false, cancellationToken);
        JbigPixels.Write(samples, vector, true, cancellationToken);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Mutates payload bytes without allowing the image dimensions to grow.</summary>
    /// <param name="input">A fresh copy of the fixture.</param>
    /// <param name="random">The seeded mutation source.</param>
    /// <param name="kind">The mutation category.</param>
    /// <returns>The number of bytes to decode.</returns>
    private static int MutateStripe(Span<byte> input, SeededRandom random, int kind)
    {
        const int BitFlip = 1;
        const int Escape = 2;
        const int Truncate = 3;
        switch (kind)
        {
            case BitFlip:
            {
                input[random.Next(JbigHeader.ByteCount, input.Length)] ^= (byte)(1 << random.Next(ByteBits));
                break;
            }

            case Escape:
            {
                input[random.Next(JbigHeader.ByteCount, input.Length)] = JbigMarkers.Escape;
                break;
            }

            case Truncate:
            {
                return random.Next(JbigHeader.ByteCount, input.Length);
            }
        }

        return input.Length;
    }

    /// <summary>Decodes the standard's arithmetic trace with its one-bit context indices.</summary>
    /// <param name="coded">The escaped arithmetic payload.</param>
    /// <param name="contexts">The packed context indices.</param>
    /// <returns>The packed decoded pixels.</returns>
    private static byte[] DecodeArithmeticTrace(ReadOnlySpan<byte> coded, ReadOnlySpan<byte> contexts)
    {
        const int ContextCount = 2;
        Span<byte> probabilities = stackalloc byte[ContextCount];
        probabilities.Clear();
        var arithmetic = new JbigArithmeticDecoder(coded, probabilities);
        var pixels = new byte[contexts.Length];
        for (var index = 0; index < contexts.Length; index++)
        {
            for (var bit = ByteBits - 1; bit >= 0; bit--)
            {
                var pixel = arithmetic.Read((contexts[index] >> bit) & 1);
                pixels[index] |= (byte)(pixel << bit);
            }
        }

        return pixels;
    }

    /// <summary>Builds the output path of a test fixture.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
