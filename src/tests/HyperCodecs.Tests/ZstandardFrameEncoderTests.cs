// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks that the managed Zstandard encoder writes every block and header shape and that its frames decode again.</summary>
public sealed class ZstandardFrameEncoderTests
{
    /// <summary>The largest size a one-byte frame content size field holds.</summary>
    private const int LargestOneByteSize = 255;

    /// <summary>The largest size a two-byte frame content size field holds.</summary>
    private const int LargestTwoByteSize = 65_791;

    /// <summary>The size of the text used where only the size of the input matters.</summary>
    private const int ShortTextSize = 600;

    /// <summary>The number of different four-byte words in the dense match data.</summary>
    private const int DenseWordKinds = 4;

    /// <summary>The number of bytes in a word of the dense match data.</summary>
    private const int DenseWordBytes = 4;

    /// <summary>The number of words that fill one block of the dense match data.</summary>
    private const int DenseWordCount = 32_768;

    /// <summary>The seed of the generator that picks the dense match words.</summary>
    private const uint DenseSeed = 0x1234_5678;

    /// <summary>The multiplier of the generator that picks the dense match words.</summary>
    private const uint DenseMultiplier = 1_664_525;

    /// <summary>The increment of the generator that picks the dense match words.</summary>
    private const uint DenseIncrement = 1_013_904_223;

    /// <summary>The shift that keeps the high bits of the generator state.</summary>
    private const int DenseShift = 16;

    /// <summary>Checks that output may not be too short or overlap the frame input.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Encode_InvalidDestination_LeavesInputIntact(CancellationToken cancellationToken)
    {
        const byte Sample = 0xA6;
        var shared = new byte[ZstandardFrameEncoder.MaximumEncodedLength(1)];
        shared[0] = Sample;
        await Assert.That(() => ZstandardFrameEncoder.Encode(shared.AsSpan(0, 1), [], cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => ZstandardFrameEncoder.Encode(shared.AsSpan(0, 1), shared, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(shared[0]).IsEqualTo(Sample);
    }

    /// <summary>Encodes data of each pattern and size and decodes it again.</summary>
    /// <param name="kind">The pattern of the data.</param>
    /// <param name="length">The number of bytes to encode.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    [Arguments(ZstandardSampleKind.Text, 0)]
    [Arguments(ZstandardSampleKind.Text, 1)]
    [Arguments(ZstandardSampleKind.Text, 11)]
    [Arguments(ZstandardSampleKind.Text, 12)]
    [Arguments(ZstandardSampleKind.Text, 600)]
    [Arguments(ZstandardSampleKind.Text, LargestOneByteSize)]
    [Arguments(ZstandardSampleKind.Text, LargestOneByteSize + 1)]
    [Arguments(ZstandardSampleKind.Text, LargestTwoByteSize)]
    [Arguments(ZstandardSampleKind.Text, LargestTwoByteSize + 1)]
    [Arguments(ZstandardSampleKind.Records, 70_000)]
    [Arguments(ZstandardSampleKind.Pattern, 300_000)]
    [Arguments(ZstandardSampleKind.Mixed, 12_000)]
    [Arguments(ZstandardSampleKind.Noise, 500)]
    [Arguments(ZstandardSampleKind.Zero, 1)]
    [Arguments(ZstandardSampleKind.Zero, 2)]
    [Arguments(ZstandardSampleKind.Zero, 300_000)]
    public async Task Encode_Pattern_DecodesToTheOriginal(ZstandardSampleKind kind, int length, CancellationToken cancellationToken)
    {
        var original = ZstandardSampleData.Create(kind, length);

        var decoded = RoundTrip(original, cancellationToken);

        await Assert.That(decoded.AsSpan().SequenceEqual(original)).IsTrue();
    }

    /// <summary>Encodes a block that holds more sequences than the two-byte count can describe.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Encode_ThirtyTwoThousandSequences_DecodesToTheOriginal(CancellationToken cancellationToken)
    {
        var original = DenseMatches();

        var decoded = RoundTrip(original, cancellationToken);

        await Assert.That(decoded.AsSpan().SequenceEqual(original)).IsTrue();
    }

    /// <summary>Stores a block raw when matches cost more than the bytes they replace.</summary>
    /// <param name="matches">The number of four-byte copies placed far from their source.</param>
    /// <param name="length">The block length.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    [Arguments(1, 30)]
    [Arguments(2, 30)]
    [Arguments(3, 30)]
    [Arguments(1, 5_000)]
    [Arguments(2, 5_000)]
    [Arguments(3, 5_000)]
    [Arguments(2, 131_072)]
    public async Task Encode_UnprofitableMatches_DecodesToTheOriginal(int matches, int length, CancellationToken cancellationToken)
    {
        var original = ZstandardSampleData.Create(ZstandardSampleKind.Noise, length);
        const int WordBytes = 4;
        for (var match = 1; match <= matches; match++)
        {
            var step = length / (matches + 1);
            original.AsSpan(0, WordBytes).CopyTo(original.AsSpan(match * step, WordBytes));
        }

        var decoded = RoundTrip(original, cancellationToken);

        await Assert.That(decoded.AsSpan().SequenceEqual(original)).IsTrue();
    }

    /// <summary>Stops before writing when the caller has already cancelled.</summary>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Encode_CancelledToken_ThrowsOperationCanceled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var token = source.Token;
        var original = ZstandardSampleData.Create(ZstandardSampleKind.Text, ShortTextSize);
        var destination = new byte[ZstandardFrameEncoder.MaximumEncodedLength(original.Length)];

        await Assert.That(() => ZstandardFrameEncoder.Encode(original, destination, token)).Throws<OperationCanceledException>();
    }

    /// <summary>Encodes and decodes one input.</summary>
    /// <param name="original">The bytes to encode.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The decoded bytes.</returns>
    private static byte[] RoundTrip(byte[] original, CancellationToken cancellationToken)
    {
        var destination = new byte[ZstandardFrameEncoder.MaximumEncodedLength(original.Length)];
        var written = ZstandardFrameEncoder.Encode(original, destination, cancellationToken);
        var decoded = new byte[original.Length];
        ZstandardFrames.Decode(destination.AsSpan(0, written), decoded, cancellationToken);
        return decoded;
    }

    /// <summary>Builds one block made only of four-byte words whose copies are always exactly four bytes long.</summary>
    /// <returns>The block.</returns>
    private static byte[] DenseMatches()
    {
        var data = new byte[DenseWordCount * DenseWordBytes];
        var followers = new int[DenseWordKinds];
        Array.Fill(followers, -1);
        var state = DenseSeed;
        var word = 0;
        for (var index = 0; index < DenseWordCount; index++)
        {
            data.AsSpan(index * DenseWordBytes, DenseWordBytes).Fill((byte)(word + 1));
            state = (state * DenseMultiplier) + DenseIncrement;
            var next = (int)((state >> DenseShift) % DenseWordKinds);
            if (next == followers[word])
            {
                next = (next + 1) % DenseWordKinds;
            }

            followers[word] = next;
            word = next;
        }

        return data;
    }
}
