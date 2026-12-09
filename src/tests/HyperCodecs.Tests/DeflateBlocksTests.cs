// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Compression.Deflate;

namespace HyperCodecs.Tests;

/// <summary>Checks the Deflate block decoder on reserved codes, bad stored blocks and incomplete dynamic alphabets.</summary>
public sealed class DeflateBlocksTests
{
    /// <summary>The window size gzip and zlib allow.</summary>
    private const int WindowBytes = 32_768;

    /// <summary>The longest match a length code can carry.</summary>
    private const int LongestMatch = 258;

    /// <summary>The first length symbol, which stands for a match of three bytes.</summary>
    private const int FirstLengthSymbol = 257;

    /// <summary>The first reserved length symbol.</summary>
    private const int ReservedLengthSymbol = 286;

    /// <summary>The first reserved distance code.</summary>
    private const int ReservedDistanceCode = 30;

    /// <summary>The bits that pad the stored block header to a byte boundary.</summary>
    private const int PaddingBits = 5;

    /// <summary>The bits of the stored length and its complement.</summary>
    private const int StoredFieldBits = 16;

    /// <summary>The block type that is not defined.</summary>
    private const int ReservedBlockType = 3;

    /// <summary>The dynamic block type.</summary>
    private const int DynamicBlockType = 2;

    /// <summary>The bits of a block type.</summary>
    private const int BlockTypeBits = 2;

    /// <summary>The bits of each alphabet count in a dynamic header.</summary>
    private const int AlphabetCountBits = 5;

    /// <summary>The bits of the code-length count in a dynamic header.</summary>
    private const int LengthCountBits = 4;

    /// <summary>The bits of each code-length code length.</summary>
    private const int LengthWidth = 3;

    /// <summary>The number of code-length code lengths a header needs to reach symbol 1.</summary>
    private const int LengthCodeEntries = 18;

    /// <summary>The fewest code-length code lengths a header holds.</summary>
    private const int MinimumLengthEntries = 4;

    /// <summary>The position of the code-length code length for symbol 0.</summary>
    private const int ZeroLengthEntry = 3;

    /// <summary>The position of the code-length code length for symbol 1.</summary>
    private const int OneLengthEntry = 17;

    /// <summary>The number of literal symbols before end of block.</summary>
    private const int LiteralCount = 256;

    /// <summary>The largest HLIT value, which declares more literal symbols than exist.</summary>
    private const int OversizedLiteralCount = 31;

    /// <summary>Decodes a match of the longest length.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_LongestMatch_RepeatsTheByte(CancellationToken cancellationToken)
    {
        var encoded = new FixedDeflateWriter().Literal('a').Match(LongestMatch, 1).ToArray();
        var output = new byte[1 + LongestMatch];

        Decode(encoded, output, cancellationToken);

        await Assert.That(Array.TrueForAll(output, static value => value == (byte)'a')).IsTrue();
    }

    /// <summary>Rejects the reserved block type.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ReservedBlockType_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = new LeastSignificantBitWriter().Bits(1, 1).Bits(ReservedBlockType, BlockTypeBits).ToArray();

        await Assert.That(() => Decode(encoded, [], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects stored blocks whose length does not match its complement or the output.</summary>
    /// <param name="length">The stored length.</param>
    /// <param name="complement">The stored complement of the length.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(1, 0)]
    [Arguments(5, 0xFFFA)]
    public async Task Decode_BadStoredLength_ThrowsInvalidData(int length, int complement, CancellationToken cancellationToken)
    {
        var encoded = new LeastSignificantBitWriter().Bits(1, 1).Bits(0, BlockTypeBits).Bits(0, PaddingBits).Bits(length, StoredFieldBits).Bits(complement, StoredFieldBits).ToArray();
        var output = new byte[2];

        await Assert.That(() => Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the reserved length symbols.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ReservedLengthSymbol_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = new FixedDeflateWriter().Literal('a').Symbol(ReservedLengthSymbol).ToArray();
        var output = new byte[LongestMatch];

        await Assert.That(() => Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the reserved distance codes.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ReservedDistanceCode_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = new FixedDeflateWriter().Literal('a').Symbol(FirstLengthSymbol).DistanceCode(ReservedDistanceCode).ToArray();
        var output = new byte[LongestMatch];

        await Assert.That(() => Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a final block that ends after the data was cut short, even when the output is full.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_EndOfBlockReadPastTheData_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] encoded = [0x03];

        await Assert.That(() => Decode(encoded, [], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a dynamic header that declares more literal symbols than exist.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_DynamicBlockWithTooManyLiteralSymbols_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = DynamicHeader(OversizedLiteralCount).ToArray();

        await Assert.That(() => Decode(encoded, [], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a bit pattern that no symbol of an incomplete one-code alphabet uses.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_UnusedCodeOfSingleSymbolAlphabet_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var writer = DynamicHeader(0);
        for (var literal = 0; literal < LiteralCount; literal++)
        {
            _ = writer.Code(0, 1);
        }

        var encoded = writer.Code(1, 1).Code(0, 1).Code(1, 1).ToArray();

        await Assert.That(() => Decode(encoded, [], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Writes a dynamic block header whose code-length alphabet has the two one-bit codes for lengths zero and one.</summary>
    /// <param name="literalCount">HLIT, the literal symbol count minus 257.</param>
    /// <returns>The writer positioned at the first code length.</returns>
    private static LeastSignificantBitWriter DynamicHeader(int literalCount)
    {
        var writer = new LeastSignificantBitWriter()
            .Bits(1, 1)
            .Bits(DynamicBlockType, BlockTypeBits)
            .Bits(literalCount, AlphabetCountBits)
            .Bits(0, AlphabetCountBits)
            .Bits(LengthCodeEntries - MinimumLengthEntries, LengthCountBits);
        for (var entry = 0; entry < LengthCodeEntries; entry++)
        {
            _ = writer.Bits(entry is ZeroLengthEntry or OneLengthEntry ? 1 : 0, LengthWidth);
        }

        return writer;
    }

    /// <summary>Decodes a raw Deflate stream with the gzip window.</summary>
    /// <param name="encoded">The stream.</param>
    /// <param name="output">The exact output.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] encoded, byte[] output, CancellationToken cancellationToken)
    {
        var reader = new LeastSignificantBitReader(encoded);
        DeflateBlocks.Decode(ref reader, output, WindowBytes, cancellationToken);
    }
}
