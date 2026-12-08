// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks GIF decoding against independently encoded pixels.</summary>
public sealed class GifImageTests
{
    /// <summary>A GIF89a file containing interlacing, transparency and a comment.</summary>
    private const string InterlacedFile = "image-gif89a.gif";

    /// <summary>A GIF87a file containing multiple sub-blocks and LZW width changes.</summary>
    private const string LargeFile = "image-gif-benchmark.gif";

    /// <summary>A GIF87a file with no extensions.</summary>
    private const string OriginalFile = "image-gif87a.gif";

    /// <summary>The seed for repeatable bitstream mutations.</summary>
    private const int MutationSeed = 0x474946;

    /// <summary>The maximum number of runs in the bitstream mutation test.</summary>
    private const int MutationCount = 256;

    /// <summary>The byte count of the signature and logical screen descriptor.</summary>
    private const int HeaderLength = 13;

    /// <summary>The number of bit positions in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Checks the entire logical screen against the independent RGBA checksum.</summary>
    /// <param name="name">The file name of the encoded GIF.</param>
    /// <param name="width">The independently reported screen width.</param>
    /// <param name="height">The independently reported screen height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(OriginalFile, 11, 7)]
    [Arguments(InterlacedFile, 19, 23)]
    [Arguments(LargeFile, 257, 193)]
    public async Task DecodesReferencePixels(string name, int width, int height)
    {
        var token = CancellationToken.None;
        var path = Fixture(name);
        var source = await File.ReadAllBytesAsync(path, token);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", token);
        var size = GifImage.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output.AsSpan().Fill(byte.MaxValue);

        var decoded = GifImage.Decode(source, output, token);

        await Assert.That(size).IsEqualTo(new(width, height));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output.AsSpan(0, size.RedGreenBlueAlphaByteCount)))).IsEqualTo(expected.Trim());
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects every strictly truncated prefix of a valid single-frame GIF.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsEveryTruncatedPrefix()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(InterlacedFile), token);
        var output = new byte[GifImage.GetSize(source, token).RedGreenBlueAlphaByteCount];
        for (var length = 0; length < source.Length; length++)
        {
            var prefix = source.AsMemory(0, length);
            await Assert.That(() => GifImage.Decode(prefix, output, token)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that seeded mutations either decode within the canvas or report invalid input.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HandlesBoundedBitMutations()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(InterlacedFile), token);
        var size = GifImage.GetSize(source, token);
        var mutated = new byte[source.Length];
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;
        var random = new SeededRandom(MutationSeed);
        var accepted = 0;
        var rejected = 0;
        for (var trial = 0; trial < MutationCount; trial++)
        {
            source.AsSpan().CopyTo(mutated);

            // Leave the logical screen unchanged so malformed inputs cannot enlarge the caller-owned buffer.
            var index = random.Next(HeaderLength, mutated.Length);
            mutated[index] ^= (byte)(1 << random.Next(BitsPerByte));
            try
            {
                var decoded = GifImage.Decode(mutated, output, token);
                await Assert.That(decoded).IsEqualTo(size);
                accepted++;
            }
            catch (InvalidDataException)
            {
                rejected++;
            }
        }

        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks the declared background outside an image and a local palette within it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DrawsLocalPaletteAtLogicalOffset()
    {
        byte[] source =
        [

            // GIF87a, 2x2 logical screen, global background index 1.
            0x47, 0x49, 0x46, 0x38, 0x37, 0x61, 0x02, 0, 0x02, 0, 0x80, 1, 0,
            0, 0, 0, 0xD0, 0x20, 0x1F,

            // A 1x1 image at (1,1) with a local palette, then LZW codes clear, 0, end.
            0x2C, 1, 0, 1, 0, 1, 0, 1, 0, 0x80, 0x10, 0xAB, 0xCF, 0, 0, 0,
            0x02, 0x02, 0x44, 0x01, 0, 0x3B,
        ];
        byte[] expected =
        [
            0xD0, 0x20, 0x1F, 0xFF, 0xD0, 0x20, 0x1F, 0xFF,
            0xD0, 0x20, 0x1F, 0xFF, 0x10, 0xAB, 0xCF, 0xFF,
        ];
        var token = CancellationToken.None;
        var output = new byte[expected.Length];

        _ = GifImage.Decode(source, output, token);

        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Resolves an LZW code containing the string about to be added to the dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodesForwardDictionaryReferenceWithoutPalette()
    {
        byte[] source =
        [

            // GIF87a, 3x1 screen with no colour tables, using the default black and white entries.
            0x47, 0x49, 0x46, 0x38, 0x37, 0x61, 0x03, 0, 1, 0, 0, 0, 0,
            0x2C, 0, 0, 0, 0, 0x03, 0, 1, 0, 0,

            // Clear, white, the pending two-whites dictionary entry, end.
            0x02, 1, 0x8C, 1, 0x0B, 0, 0x3B,
        ];
        var token = CancellationToken.None;
        var output = new byte[GifImage.GetSize(source, token).RedGreenBlueAlphaByteCount];

        _ = GifImage.Decode(source, output, token);

        await Assert.That(output.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Gets the path of an independently encoded GIF beside the test assembly.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The full fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
