// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks packed fax lookahead, consumption and line synchronization.</summary>
public sealed class FaxBitsTests
{
    /// <summary>The width of the largest fax lookahead, the T.6 end-of-block marker.</summary>
    private const int MaximumLookahead = 24;

    /// <summary>The largest generated input in bytes, allowing any refill tail size.</summary>
    private const int MaximumSourceBytes = 73;

    /// <summary>The number of samples for each cursor property.</summary>
    private const int Iterations = 256;

    /// <summary>Checks refill boundaries and EOF against a bit-by-bit reader in both fill orders.</summary>
    /// <param name="cancellationToken">Cancels sampling and cursor reads.</param>
    [Test]
    public void Peek_GeneratedBytes_MatchesBitByBitOracle(CancellationToken cancellationToken) =>
        Gen.SelectMany(Gen.Int[0, MaximumSourceBytes], static length => Gen.Byte.Array[length]).Sample(
            data => MatchesLookahead(data, false, cancellationToken) && MatchesLookahead(data, true, cancellationToken),
            iter: Iterations,
            threads: 1);

    /// <summary>Checks that long T.4 fill is committed only when it ends with a real marker bit.</summary>
    /// <param name="cancellationToken">Cancels sampling and cursor reads.</param>
    [Test]
    public void TryReadEndOfLine_GeneratedFill_CommitsOnlyCompleteMarker(CancellationToken cancellationToken)
    {
        const int MaximumFill = 257;
        Gen.Int[0, MaximumFill].Sample(
            fill => MatchesFilledMarker(fill, false, cancellationToken) && MatchesFilledMarker(fill, true, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks that virtual lookahead padding cannot be consumed as an encoded bit.</summary>
    /// <param name="cancellationToken">Cancels the cursor operation.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task Skip_AtEndOfSource_Throws(CancellationToken cancellationToken) =>
        await Assert.That(() =>
        {
            var bits = new FaxBits([], false, cancellationToken);
            bits.Skip(1);
        }).Throws<InvalidDataException>();

    /// <summary>Checks that padding holding a set bit is not skipped as zero fill.</summary>
    /// <param name="cancellationToken">Cancels the cursor operation.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task TryAlignWithZeroFill_SetBitInPadding_LeavesTheReaderInPlace(CancellationToken cancellationToken)
    {
        var aligned = TryAlign([0x01], cancellationToken);
        await Assert.That(aligned).IsFalse();
        await Assert.That(TryAlign([0x00], cancellationToken)).IsTrue();
        await Assert.That(TryAlignAtStart([0x01], cancellationToken)).IsTrue();
    }

    /// <summary>Tries to skip zero fill on a reader that is already on a byte boundary.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="cancellationToken">Cancels the cursor operation.</param>
    /// <returns>Whether the reader was aligned.</returns>
    private static bool TryAlignAtStart(byte[] source, CancellationToken cancellationToken)
    {
        var bits = new FaxBits(source, false, cancellationToken);
        return bits.TryAlignWithZeroFill();
    }

    /// <summary>Reads one bit and then tries to skip the rest of the byte as zero fill.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="cancellationToken">Cancels the cursor operation.</param>
    /// <returns>Whether the padding was zero.</returns>
    private static bool TryAlign(byte[] source, CancellationToken cancellationToken)
    {
        var bits = new FaxBits(source, false, cancellationToken);
        _ = bits.Peek(1);
        bits.Skip(1);
        return bits.TryAlignWithZeroFill();
    }

    /// <summary>Checks every starting bit offset at the supported lookahead widths.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <param name="reverse">Whether to read the low bit first within each byte.</param>
    /// <param name="token">Cancels cursor reads.</param>
    /// <returns>Whether lookahead and consumption match the source.</returns>
    private static bool MatchesLookahead(byte[] source, bool reverse, CancellationToken token)
    {
        var bits = new FaxBits(source, reverse, token);
        var length = source.Length * FaxBits.BitsPerByte;
        for (var start = 0; start < length; start++)
        {
            if (!MatchesPrefixes(source, start, reverse, ref bits)
                || bits.BytesConsumed != BytesAt(start)
                || bits.IsAligned != (start % FaxBits.BitsPerByte == 0)
                || !bits.TrySkip(1))
            {
                return false;
            }
        }

        return bits.Peek(MaximumLookahead) == 0 && !bits.TrySkip(1) && bits.BytesConsumed == source.Length;
    }

    /// <summary>Builds a reference prefix one bit at a time, with virtual zeros at EOF.</summary>
    /// <param name="source">The physical source bytes.</param>
    /// <param name="start">The bit offset of the next read.</param>
    /// <param name="reverse">Whether to read the low bit first within each byte.</param>
    /// <param name="bits">The cursor to check without consuming bits.</param>
    /// <returns>Whether each prefix matches.</returns>
    private static bool MatchesPrefixes(byte[] source, int start, bool reverse, scoped ref FaxBits bits)
    {
        var expected = 0;
        for (var width = 1; width <= MaximumLookahead; width++)
        {
            var position = start + width - 1;
            var offset = position / FaxBits.BitsPerByte;
            var sample = offset < source.Length ? (source[offset] >> BitShift(position, reverse)) & 1 : 0;
            expected = (expected << 1) | sample;
            if (bits.Peek(width) != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks filled synchronization followed by payload, then repeats with its marker removed.</summary>
    /// <param name="fill">The number of extra zeros before the T.4 line code.</param>
    /// <param name="reverse">Whether to store the low bit first within each byte.</param>
    /// <param name="token">Cancels the scan of the filled marker.</param>
    /// <returns>Whether marker handling preserves payload bits and rejects virtual zeros.</returns>
    private static bool MatchesFilledMarker(int fill, bool reverse, CancellationToken token)
    {
        var first = fill % FaxBits.BitsPerByte;
        var marker = first + fill + FaxBits.EndCodeWidth - 1;
        var payload = marker + 1;
        var data = new byte[BytesAt(payload + 1)];
        SetBit(data, marker, reverse);
        SetBit(data, payload, reverse);
        var complete = new FaxBits(data, reverse, token);
        var leadingZeros = complete.Peek(first + 1);
        complete.Skip(first);
        var success = leadingZeros == 0 && complete.TryReadEndOfLine() && complete.BytesConsumed == BytesAt(payload) && complete.Peek(1) == 1;

        data.AsSpan().Clear();
        var incomplete = new FaxBits(data, reverse, token);
        leadingZeros = incomplete.Peek(first + 1);
        incomplete.Skip(first);
        return success && leadingZeros == 0 && !incomplete.TryReadEndOfLine() && incomplete.BytesConsumed == BytesAt(first) && incomplete.Peek(1) == 0;
    }

    /// <summary>Sets one encoded bit using the requested physical order.</summary>
    /// <param name="data">The destination bytes.</param>
    /// <param name="position">The logical bit offset.</param>
    /// <param name="reverse">Whether to store the low bit first.</param>
    private static void SetBit(Span<byte> data, int position, bool reverse) =>
        data[position / FaxBits.BitsPerByte] |= (byte)(1 << BitShift(position, reverse));

    /// <summary>Maps the logical bit offset to its shift within the physical byte.</summary>
    /// <param name="position">The logical bit offset.</param>
    /// <param name="reverse">Whether to store the low bit first.</param>
    /// <returns>The bit index within the byte, counting from the low bit.</returns>
    private static int BitShift(int position, bool reverse)
    {
        var index = position % FaxBits.BitsPerByte;
        return reverse ? index : FaxBits.BitsPerByte - 1 - index;
    }

    /// <summary>Counts the consumed bytes, including a partially consumed byte.</summary>
    /// <param name="position">The number of consumed bits.</param>
    /// <returns>The number of bytes reached by the cursor.</returns>
    private static int BytesAt(int position) => (position + FaxBits.ByteMask) / FaxBits.BitsPerByte;
}
