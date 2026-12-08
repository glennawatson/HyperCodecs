// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Compat;
using HyperCodecs.Compression;
using HyperCodecs.Compression.Deflate;

namespace HyperCodecs.Tests;

/// <summary>Checks the managed image inflater against zlib output and malformed input.</summary>
public sealed class ZlibTests
{
    /// <summary>The size of the compressed stream wrapper before the first Deflate block.</summary>
    private const int HeaderBytes = 2;

    /// <summary>The mask and shift for BTYPE, skipping BFINAL.</summary>
    private const int BlockTypeMask = 0b11;

    /// <summary>The block's first two bits indicate a stored block.</summary>
    private const int StoredBlock = 0;

    /// <summary>The block's first two bits indicate a fixed Huffman tree.</summary>
    private const int FixedBlock = 1;

    /// <summary>The block's first two bits indicate a dynamic Huffman tree.</summary>
    private const int DynamicBlock = 2;

    /// <summary>The deterministic seed for the randomized checks.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of candidates in each randomized check.</summary>
    private const int Trials = 256;

    /// <summary>A byte just outside the output window.</summary>
    private const byte Guard = 0xA9;

    /// <summary>Decodes stored, fixed and dynamic streams with a trailer checked against independent zlib.</summary>
    /// <param name="blockType">The block type produced by the comparison compressor.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    [Arguments(StoredBlock)]
    [Arguments(FixedBlock)]
    [Arguments(DynamicBlock)]
    public async Task DecodeStandardBlockTypes(int blockType, CancellationToken cancellationToken)
    {
        const int LongBytes = 80_000;
        var original = blockType == FixedBlock ? "pattern-pattern-pattern"u8.ToArray() : new byte[LongBytes];
        if (blockType != FixedBlock)
        {
            original.AsSpan().Fill(byte.MaxValue);
        }

        var level = blockType == StoredBlock ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
        var encoded = Compress(original, level);
        var output = new byte[original.Length + 1];
        output[^1] = Guard;
        Zlib.Decode(encoded, output.AsSpan(..^1), cancellationToken);

        await Assert.That((encoded[HeaderBytes] >> 1) & BlockTypeMask).IsEqualTo(blockType);
        await Assert.That(output.AsSpan(..^1).SequenceEqual(original)).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(Guard);

        output.AsSpan(..^1).Clear();
        BoundedZlib.Decode(encoded, output.AsSpan(..^1), cancellationToken);
        await Assert.That(output.AsSpan(..^1).SequenceEqual(original)).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(Guard);
    }

    /// <summary>Reads a canonical code longer than the root prefix table.</summary>
    /// <returns>A task that completes after checking the symbol and how many bits it consumed.</returns>
    [Test]
    public async Task DecodeLongHuffmanPrefix()
    {
        const int LookupBits = 9;
        const int LastSymbol = 15;
        ReadOnlySpan<byte> lengths = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x0F];
        Span<ushort> lookup = stackalloc ushort[1 << LookupBits];
        Span<ushort> symbols = stackalloc ushort[DeflateHuffman.RangeCount];
        Span<DeflateCodeRange> ranges = stackalloc DeflateCodeRange[DeflateHuffman.RangeCount];
        DeflateHuffman.Build(lengths, lookup, LookupBits, ranges, symbols, DeflateHuffman.Alphabet.Literals);
        var reader = new LeastSignificantBitReader([0xFF, 0x7F]);
        var decoded = DeflateHuffman.Read(ref reader, new(lookup, LookupBits, ranges, symbols));
        var bits = reader.BitPosition;
        await Assert.That(decoded).IsEqualTo(LastSymbol);
        await Assert.That(bits).IsEqualTo(DeflateHuffman.MaximumBits);
    }

    /// <summary>Allows the one-symbol and empty-distance exceptions to complete dynamic trees.</summary>
    /// <returns>A task that completes after checking invalid and permitted trees.</returns>
    [Test]
    public async Task ValidatesIncompleteAndOversubscribedTrees()
    {
        ValidateLengths([1], DeflateHuffman.Alphabet.Literals);
        ValidateLengths([1], DeflateHuffman.Alphabet.Distances);
        ValidateLengths([0], DeflateHuffman.Alphabet.Distances);

        await Assert.That(static () => ValidateLengths([1], DeflateHuffman.Alphabet.Lengths)).Throws<InvalidDataException>();
        await Assert.That(static () => ValidateLengths([0], DeflateHuffman.Alphabet.Literals)).Throws<InvalidDataException>();
        await Assert.That(static () => ValidateLengths([1, 1, 1], DeflateHuffman.Alphabet.Literals)).Throws<InvalidDataException>();
        await Assert.That(static () => ValidateLengths([1, 0x02], DeflateHuffman.Alphabet.Distances)).Throws<InvalidDataException>();
    }

    /// <summary>Checks empty output members, including the Adler-32 bias.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after decoding an empty member.</returns>
    [Test]
    public Task DecodeEmptyMember(CancellationToken cancellationToken)
    {
        Zlib.Decode([0x78, 0x01, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01], [], cancellationToken);
        return Task.CompletedTask;
    }

    /// <summary>Checks that the history survives a flushed block boundary.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after verifying both copies.</returns>
    [Test]
    public async Task DecodeMatchAcrossBlocks(CancellationToken cancellationToken)
    {
        const int BlockBytes = 4_096;
        const int BoundarySlack = 128;
        const int RandomSeed = 5_761;
        var block = new byte[BlockBytes];
        new SeededRandom(RandomSeed).NextBytes(block);
        await using var stream = new MemoryStream();
        await using (var writer = new ZLibStream(stream, CompressionLevel.Optimal, leaveOpen: true))
        {
            await writer.WriteAsync(block, cancellationToken);
            await writer.FlushAsync(cancellationToken);
            await writer.WriteAsync(block, cancellationToken);
        }

        var encoded = stream.ToArray();
        var output = new byte[BlockBytes + BlockBytes];
        Zlib.Decode(encoded, output, cancellationToken);

        await Assert.That(encoded.Length).IsLessThan(BlockBytes + BoundarySlack);
        await Assert.That(output.AsSpan(0, BlockBytes).SequenceEqual(block)).IsTrue();
        await Assert.That(output.AsSpan(BlockBytes).SequenceEqual(block)).IsTrue();
    }

    /// <summary>Rejects missing checksums, bad headers and other size mismatches.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exceptions.</returns>
    [Test]
    public async Task RejectsCorruptMembers(CancellationToken token)
    {
        const int OriginalBytes = 63;
        var encoded = Compress(new byte[OriginalBytes], CompressionLevel.Optimal);
        var damagedTrailer = encoded.ToArray();
        damagedTrailer[^1] ^= 1;
        var damagedHeader = encoded.ToArray();
        damagedHeader[1] ^= 1;
        var pixels = new byte[OriginalBytes];
        await Assert.That(() => Zlib.Decode(damagedTrailer, pixels, token)).Throws<InvalidDataException>();
        await Assert.That(() => Zlib.Decode(damagedHeader, pixels, token)).Throws<InvalidDataException>();
        await Assert.That(() => Zlib.Decode(encoded.AsSpan(..^1), pixels, token)).Throws<InvalidDataException>();
        await Assert.That(() => Zlib.Decode(encoded, pixels.AsSpan(..^1), token)).Throws<InvalidDataException>();
        await Assert.That(() => Zlib.Decode(encoded, new byte[OriginalBytes + 1], token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks reference compression of many byte patterns and repeat distances.</summary>
    /// <param name="token">Cancels decoding.</param>
    [Test]
    public void ReferenceCompression_RoundTripsRepeatingPatterns(CancellationToken token)
    {
        const int MaximumPattern = 279;
        const int MaximumRepeats = 28;
        Gen.Byte.Array[1, MaximumPattern].SelectMany(pattern => Gen.Int[1, MaximumRepeats].Select(repeat => new Pattern(pattern, repeat)))
            .Sample(pattern => TestPattern(pattern, token), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Fuzzes the wrapper, Huffman tables, match codes and checksum without permitting writes past the output.</summary>
    /// <param name="token">Cancels decoding.</param>
    [Test]
    public void MutatedMembers_RejectOrRestoreOriginalBytes(CancellationToken token)
    {
        const int OutputBytes = 16_099;
        const byte Colors = 0x1F;
        var original = new byte[OutputBytes];
        for (var index = 0; index < original.Length; index++)
        {
            original[index] = (byte)(index & Colors);
        }

        var encoded = Compress(original, CompressionLevel.Optimal);
        var output = new byte[original.Length + 1];
        output[^1] = Guard;
        Gen.Select(Gen.Int[0, encoded.Length - 1], Gen.Byte[1, byte.MaxValue], Gen.Bool, static (index, mask, truncate) => new Mutation(index, mask, truncate))
            .Sample(mutation => TryMutation(original, encoded, output, mutation, token), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Generates a repeating byte series and checks an independently encoded member.</summary>
    /// <param name="pattern">The bytes to repeat and the repetition count.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the output exactly matches the expanded bytes.</returns>
    private static bool TestPattern(Pattern pattern, CancellationToken token)
    {
        var (bytes, repetitions) = pattern;
        var actual = new byte[bytes.Length * repetitions];
        var expected = new byte[actual.Length];
        for (var offset = 0; offset < expected.Length; offset += bytes.Length)
        {
            bytes.CopyTo(expected, offset);
        }

        Zlib.Decode(Compress(expected, CompressionLevel.Optimal), actual, token);
        return actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Checks one mutation, retaining the original input for later cases.</summary>
    /// <param name="original">The original expanded bytes.</param>
    /// <param name="encoded">The input, temporarily mutated.</param>
    /// <param name="output">A reusable guarded output.</param>
    /// <param name="mutation">The offset, bit mask and optional truncation.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the guard was preserved and any accepted member restored the original.</returns>
    private static bool TryMutation(byte[] original, byte[] encoded, byte[] output, Mutation mutation, CancellationToken token)
    {
        var (offset, mask, truncate) = mutation;
        encoded[offset] ^= mask;
        try
        {
            var input = encoded.AsSpan(0, truncate ? offset + 1 : encoded.Length);
            Zlib.Decode(input, output.AsSpan(..^1), token);
            return output[^1] == Guard && output.AsSpan(..^1).SequenceEqual(original);
        }
        catch (InvalidDataException)
        {
            return output[^1] == Guard;
        }
        finally
        {
            encoded[offset] ^= mask;
        }
    }

    /// <summary>Encodes a reference member with the platform compressor.</summary>
    /// <param name="original">The original data.</param>
    /// <param name="level">The independent compressor's compression level.</param>
    /// <returns>The encoded member.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> original, CompressionLevel level)
    {
        using var stream = new MemoryStream();
        using (var writer = new ZLibStream(stream, level, leaveOpen: true))
        {
            writer.Write(original);
        }

        return stream.ToArray();
    }

    /// <summary>Builds an alphabet from a short list of canonical lengths.</summary>
    /// <param name="lengths">The bit width assigned to each symbol.</param>
    /// <param name="alphabet">The kind of Deflate alphabet being constructed.</param>
    private static void ValidateLengths(ReadOnlySpan<byte> lengths, DeflateHuffman.Alphabet alphabet)
    {
        const int PrefixBits = 6;
        Span<ushort> lookup = stackalloc ushort[1 << PrefixBits];
        Span<ushort> symbols = stackalloc ushort[DeflateHuffman.RangeCount];
        Span<DeflateCodeRange> ranges = stackalloc DeflateCodeRange[DeflateHuffman.RangeCount];
        DeflateHuffman.Build(lengths, lookup, PrefixBits, ranges, symbols, alphabet);
    }

    /// <summary>A short pattern repeated in the expanded input.</summary>
    /// <param name="Bytes">The bytes in one repetition.</param>
    /// <param name="Repetitions">The number of repetitions.</param>
    private readonly record struct Pattern(byte[] Bytes, int Repetitions);

    /// <summary>One mutation of an encoded member.</summary>
    /// <param name="Offset">The byte to change.</param>
    /// <param name="Mask">The bits to flip.</param>
    /// <param name="Truncate">Whether to end the input after the changed byte.</param>
    private readonly record struct Mutation(int Offset, byte Mask, bool Truncate);
}
