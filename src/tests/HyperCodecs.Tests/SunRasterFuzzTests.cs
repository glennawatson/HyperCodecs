// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using TUnit.Assertions.Enums;

namespace HyperCodecs.Tests;

/// <summary>Exercises bounded Sun rasterfile pixel and framing combinations.</summary>
public sealed class SunRasterFuzzTests
{
    /// <summary>The fixed Sun rasterfile signature.</summary>
    private const uint Magic = 0x59A66A95;

    /// <summary>The number of big-endian words in a header.</summary>
    private const int HeaderWords = 8;

    /// <summary>The number of bytes in a colour triplet.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The number of bytes in a padded colour pixel.</summary>
    private const int RedGreenBlueAlphaBytes = 4;

    /// <summary>The number of bits in one channel.</summary>
    private const int ByteBits = 8;

    /// <summary>The header type for RGB channel order.</summary>
    private const int RedGreenBlueEncoding = 3;

    /// <summary>The header type for BGR channel order.</summary>
    private const int BlueGreenRedEncoding = 1;

    /// <summary>The maximum width in the generated files.</summary>
    private const int MaximumWidth = 64;

    /// <summary>The largest height tested.</summary>
    private const int MaximumHeight = 5;

    /// <summary>The number of full and truncated inputs generated for each channel layout.</summary>
    private const int CasesPerLayout = 40;

    /// <summary>The seed for the repeatable pixel values.</summary>
    private const int Seed = 0x59A66A;

    /// <summary>Compares packed pixels to known channels and rejects each generated raster with a random truncation.</summary>
    /// <param name="pixelBytes">The number of bytes in each input pixel.</param>
    /// <param name="redFirst">Whether the colour triplet is RGB rather than BGR.</param>
    /// <param name="cancellationToken">Cancels fuzz cases and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(RedGreenBlueBytes, true)]
    [Arguments(RedGreenBlueBytes, false)]
    [Arguments(RedGreenBlueAlphaBytes, true)]
    [Arguments(RedGreenBlueAlphaBytes, false)]
    public async Task Decode_GeneratedTrueColor_PreservesChannelsAndChecksBounds(int pixelBytes, bool redFirst, CancellationToken cancellationToken)
    {
        var random = new SeededRandom(Seed);
        for (var index = 0; index < CasesPerLayout; index++)
        {
            var size = new ImageSize(random.Next(1, MaximumWidth + 1), random.Next(1, MaximumHeight + 1));
            var expected = new byte[size.RedGreenBlueAlphaByteCount];
            var actual = new byte[expected.Length];
            var source = MakeRaster(random, size, pixelBytes, redFirst, expected);
            var decoded = ImageDecoders.Decode(source, actual, cancellationToken);
            await Assert.That(decoded).IsEqualTo(size);
            await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);

            var length = random.Next(sizeof(uint), source.Length);
            var truncated = source.AsMemory(0, length);
            await Assert.That(() => ImageDecoders.Decode(truncated, actual, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Builds a file from independently generated RGBA channels.</summary>
    /// <param name="random">The reproducible channel and padding generator.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="pixelBytes">The stored pixel size.</param>
    /// <param name="redFirst">Whether colour samples start with red.</param>
    /// <param name="expected">The packed RGBA8 reference pixels to fill.</param>
    /// <returns>The generated Sun rasterfile.</returns>
    private static byte[] MakeRaster(SeededRandom random, ImageSize size, int pixelBytes, bool redFirst, Span<byte> expected)
    {
        const int HeaderBytes = HeaderWords * sizeof(uint);
        var packedRowBytes = size.Width * pixelBytes;
        var rowBytes = packedRowBytes + (packedRowBytes & 1);
        var dataBytes = rowBytes * size.Height;
        var source = new byte[HeaderBytes + dataBytes];
        var header = source.AsSpan(0, HeaderBytes);
        WriteHeader(header, size, pixelBytes, dataBytes, redFirst);

        var input = source.AsSpan(HeaderBytes);
        random.NextBytes(input);
        random.NextBytes(expected);
        for (var row = 0; row < size.Height; row++)
        {
            var encodedRow = input.Slice(row * rowBytes, packedRowBytes);
            var referenceRow = expected.Slice(row * size.Width * RedGreenBlueAlphaBytes, size.Width * RedGreenBlueAlphaBytes);
            WriteRow(encodedRow, referenceRow, pixelBytes, redFirst);
        }

        return source;
    }

    /// <summary>Writes the eight header words in big-endian order.</summary>
    /// <param name="header">The header bytes to fill.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="pixelBytes">The stored pixel size.</param>
    /// <param name="dataBytes">The length of the stored scanlines.</param>
    /// <param name="redFirst">Whether colour samples start with red.</param>
    private static void WriteHeader(Span<byte> header, ImageSize size, int pixelBytes, int dataBytes, bool redFirst)
    {
        ReadOnlySpan<uint> words = [Magic, (uint)size.Width, (uint)size.Height, (uint)(pixelBytes * ByteBits), (uint)dataBytes, (uint)(redFirst ? RedGreenBlueEncoding : BlueGreenRedEncoding), 0, 0];
        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(header[(index * sizeof(uint))..], words[index]);
        }
    }

    /// <summary>Writes just the source channels, leaving alignment and spare bytes random.</summary>
    /// <param name="encoded">The stored bytes for the row.</param>
    /// <param name="reference">The randomly generated RGBA channels, with alpha replaced by 255.</param>
    /// <param name="pixelBytes">The stored bytes per pixel.</param>
    /// <param name="redFirst">Whether the stored channels start with red.</param>
    private static void WriteRow(Span<byte> encoded, Span<byte> reference, int pixelBytes, bool redFirst)
    {
        var prefix = pixelBytes - RedGreenBlueBytes;
        const int lastColor = RedGreenBlueBytes - 1;
        const int alpha = RedGreenBlueAlphaBytes - 1;
        while (!reference.IsEmpty)
        {
            encoded[prefix] = reference[redFirst ? 0 : lastColor];
            encoded[prefix + 1] = reference[1];
            encoded[prefix + lastColor] = reference[redFirst ? lastColor : 0];
            reference[alpha] = byte.MaxValue;
            encoded = encoded[pixelBytes..];
            reference = reference[RedGreenBlueAlphaBytes..];
        }
    }
}
