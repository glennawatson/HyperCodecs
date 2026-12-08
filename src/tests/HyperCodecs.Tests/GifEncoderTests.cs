// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks GIF89a framing, code widths and exact indexed colour.</summary>
public sealed class GifEncoderTests
{
    /// <summary>Checks the exact bytes for one opaque pixel and its required padding entry.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OnePixel_WritesExactGif89a(CancellationToken cancellationToken)
    {
        const string Expected = "47494638396101000100F000000102030000002C00000000010001000002024401003B";
        var output = new ArrayBufferWriter<byte>();
        GifEncoder.Encode([1, 0x02, 0x03, 0xFF], new(1, 1), output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks the code widths on either side of a power of two, including the end code.</summary>
    /// <param name="width">The number of distinct literals to encode.</param>
    /// <param name="expectedTail">The GIF minimum code size, sub-block and terminators.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3, "02024454003B")]
    [Arguments(4, "0203443405003B")]
    public async Task EncodeIndexed_CodeWidthBoundary_PacksExactBits(int width, string expectedTail, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> indices = [0, 1, 0x02, 0x03];
        ReadOnlySpan<byte> redGreenBlue = [0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF];
        var output = new ArrayBufferWriter<byte>();
        GifEncoder.EncodeIndexed(indices[..width], redGreenBlue, -1, new(width, 1), output, cancellationToken);

        var tail = Convert.FromHexString(expectedTail);
        await Assert.That(output.WrittenSpan.EndsWith(tail)).IsTrue();
    }

    /// <summary>Checks that fully transparent pixels share one index and hidden RGB is discarded.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TransparentPixels_UsesOneIndex(CancellationToken cancellationToken)
    {
        const int Width = 4;
        const int ControlOffset = 13 + 6;
        byte[] pixels = [0x19, 0x20, 0x21, 0xFF, 0xDE, 0xAD, 0xBE, 0, 0x18, 0xBC, 0, 0, 0x19, 0x20, 0x21, 0xFF];
        byte[] expected = [0x19, 0x20, 0x21, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0x19, 0x20, 0x21, 0xFF];
        var size = new ImageSize(Width, 1);
        var output = new ArrayBufferWriter<byte>();
        GifEncoder.Encode(pixels, size, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(output.WrittenSpan[ControlOffset..].StartsWith<byte>([0x21, 0xF9, 0x04, 1, 0, 0, 1, 0])).IsTrue();
        await Assert.That(GifImage.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that a full palette and repeated dictionary resets round-trip.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeIndexed_DictionaryExhaustion_Roundtrips(CancellationToken cancellationToken)
    {
        const int Width = 383;
        const int Height = 197;
        var size = new ImageSize(Width, Height);
        var indices = new byte[Width * Height];
        new SeededRandom(0x474946).NextBytes(indices);
        var redGreenBlue = new byte[GifColours.EntryBytes * GifColours.MaximumColours];
        for (var index = 0; index < GifColours.MaximumColours; index++)
        {
            redGreenBlue[index * GifColours.EntryBytes] = (byte)index;
        }

        var output = new ArrayBufferWriter<byte>();
        GifEncoder.EncodeIndexed(indices, redGreenBlue, -1, size, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(GifImage.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(MatchesRedPalette(indices, decoded)).IsTrue();
    }

    /// <summary>Checks that fractional opacity and excess colours are rejected without partial output.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WouldRequireQuantization_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        const int Width = GifColours.MaximumColours + 1;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < Width; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            pixels[offset] = (byte)index;
            pixels[offset + 1] = (byte)(index / GifColours.MaximumColours);
            pixels[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => GifEncoder.Encode(pixels, size, output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => GifEncoder.Encode([0, 0, 0, 1], new(1, 1), output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks a pre-cancelled indexed write leaves the destination unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeIndexed_PreCancelled_LeavesDestinationUnchanged()
    {
        var output = new ArrayBufferWriter<byte>();
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => GifEncoder.EncodeIndexed([0], [0, 0, 0], -1, new(1, 1), output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares pixels with an independently defined opaque red-channel palette.</summary>
    /// <param name="indices">The red value of each expected pixel.</param>
    /// <param name="decoded">The result of decoding the generated GIF.</param>
    /// <returns>Whether every channel matches.</returns>
    private static bool MatchesRedPalette(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> decoded)
    {
        for (var index = 0; index < indices.Length; index++)
        {
            var expected = 0xFF000000U | indices[index];
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(decoded[(index * ImageSize.PixelBytes)..]) != expected)
            {
                return false;
            }
        }

        return true;
    }
}
