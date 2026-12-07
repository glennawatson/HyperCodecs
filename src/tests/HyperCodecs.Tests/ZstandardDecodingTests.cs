// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the managed decoder against an independently compressed Zstandard frame.</summary>
public sealed class ZstandardDecodingTests
{
    /// <summary>Reads an independently encoded entropy-compressed frame on both supported runtimes.</summary>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <returns>The expected sample assertions.</returns>
    [Test]
    public async Task EntropyCompressedFrame_DecodesTheOriginalSamples(CancellationToken cancellationToken)
    {
        const int SampleCount = 32;
        const int SampleSize = 4;
        var decoded = new byte[SampleCount * SampleSize];
        var frame = Convert.FromHexString("28B52FFD24805D000020259943FF0100F9D41101228A7C96");
        ZstandardFrames.Decode(frame, decoded, cancellationToken);
        byte[] expected = [0x25, 0x99, 0x43, 0xFF];
        for (var offset = 0; offset < decoded.Length; offset += SampleSize)
        {
            await Assert.That(decoded.AsSpan(offset, SampleSize).SequenceEqual(expected)).IsTrue();
        }
    }

    /// <summary>Reads a directly stored two-symbol Huffman tree and checks that treeless literals cannot read fresh scratch.</summary>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <returns>The decoded literal and unavailable-tree assertions.</returns>
    [Test]
    public async Task Decode_DirectHuffmanTree_RestoresLiteralsAndRejectsMissingTree(CancellationToken cancellationToken)
    {
        const int LiteralCount = 16;
        const int LiteralHeaderOffset = 9;
        const byte TreelessMode = 0x03;
        var frame = Convert.FromHexString("28B52FFD20104D00000241018010AAAA0100");
        var literals = new byte[LiteralCount];
        ZstandardFrames.Decode(frame, literals, cancellationToken);
        await Assert.That(Convert.ToHexString(literals)).IsEqualTo("01000100010001000100010001000100");

        frame[LiteralHeaderOffset] = TreelessMode;
        await Assert.That(() => ZstandardFrames.Decode(frame, literals, cancellationToken)).Throws<InvalidDataException>();
    }
}
