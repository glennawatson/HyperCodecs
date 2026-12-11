// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using CsCheck;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks that each bounded PDF decoder preserves the longest output prefix.</summary>
public sealed class PdfFilterPrefixTests
{
    /// <summary>The largest encoded input or output cap in the generated tests.</summary>
    private const int Limit = 512;

    /// <summary>The cases in each reproducible fuzz run.</summary>
    private const int Cases = 2_000;

    /// <summary>A sentinel immediately after the output span.</summary>
    private const byte Guard = 0xA6;

    /// <summary>Checks full, partial and zero groups, and an exact fit followed by an end marker.</summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="capacity">The output cap.</param>
    /// <param name="hex">The expected prefix.</param>
    /// <param name="overflow">Whether another decoded byte exists.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments("9jqo^~>", 3, "4D616E", true)]
    [Arguments("9jqo~>", 2, "4D61", true)]
    [Arguments("z~>", 1, "00", true)]
    [Arguments("9jqo^ \n~>", 4, "4D616E20", false)]
    [Arguments("~>", 0, "", false)]
    public async Task Ascii85_StopsAtTheOutputLimit(string text, int capacity, string hex, bool overflow, CancellationToken token)
    {
        var output = new byte[capacity];
        var result = PdfAscii85.DecodePrefix(Encoding.ASCII.GetBytes(text), output, out var truncated, token);
        await Assert.That(Convert.ToHexString(output, 0, result.Written)).IsEqualTo(hex);
        await Assert.That(result.Conforming).IsTrue();
        await Assert.That(truncated).IsEqualTo(overflow);
    }

    /// <summary>Checks digit runs, digits split by whitespace and a final padded digit.</summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="capacity">The output cap.</param>
    /// <param name="hex">The expected prefix.</param>
    /// <param name="overflow">Whether another decoded byte exists.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments("4D616E>", 1, "4D", true)]
    [Arguments("A B C D>", 1, "AB", true)]
    [Arguments("ABc>", 1, "AB", true)]
    [Arguments("ABc>1234", 2, "ABC0", false)]
    [Arguments("  >", 0, "", false)]
    public async Task AsciiHex_StopsAtTheOutputLimit(string text, int capacity, string hex, bool overflow, CancellationToken token)
    {
        var output = new byte[capacity];
        var result = PdfAsciiHex.DecodePrefix(Encoding.ASCII.GetBytes(text), output, out var truncated, token);
        await Assert.That(Convert.ToHexString(output, 0, result.Written)).IsEqualTo(hex);
        await Assert.That(result.Conforming).IsTrue();
        await Assert.That(truncated).IsEqualTo(overflow);
    }

    /// <summary>Checks that either kind of run can be cut in the middle at the output limit.</summary>
    /// <param name="encoded">The input in hexadecimal.</param>
    /// <param name="capacity">The output cap.</param>
    /// <param name="hex">The expected prefix.</param>
    /// <param name="overflow">Whether another decoded byte exists.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments("0241424380", 2, "4142", true)]
    [Arguments("0041FE4280", 2, "4142", true)]
    [Arguments("0041FE4280", 4, "41424242", false)]
    [Arguments("FE", 0, "", false)]
    [Arguments("004180", 0, "", true)]
    public async Task RunLength_StopsAtTheOutputLimit(string encoded, int capacity, string hex, bool overflow, CancellationToken token)
    {
        var output = new byte[capacity];
        var written = PdfRunLength.DecodePrefix(Convert.FromHexString(encoded), output, out var truncated, token);
        await Assert.That(Convert.ToHexString(output, 0, written)).IsEqualTo(hex);
        await Assert.That(truncated).IsEqualTo(overflow);
    }

    /// <summary>Checks that pre-cancellation beats decoding or writing any bytes.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task DecodePrefix_PreCancelled_ThrowsBeforeWriting()
    {
        var token = new CancellationToken(canceled: true);
        var output = new byte[] { Guard };
        await Assert.That(() => PdfAscii85.DecodePrefix("z~>"u8, output, out _, token)).Throws<OperationCanceledException>();
        await Assert.That(() => PdfAsciiHex.DecodePrefix("10>"u8, output, out _, token)).Throws<OperationCanceledException>();
        await Assert.That(() => PdfRunLength.DecodePrefix([0, 1], output, out _, token)).Throws<OperationCanceledException>();
        await Assert.That(output[0]).IsEqualTo(Guard);
    }

    /// <summary>Checks that a bounded decode cannot overwrite unread input.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task DecodePrefix_OverlappingSpans_Throws(CancellationToken token)
    {
        byte[] input = [0, Guard, 0x80];
        await Assert.That(() => PdfAscii85.DecodePrefix(input, input.AsSpan(1), out _, token)).Throws<ArgumentException>();
        await Assert.That(() => PdfAsciiHex.DecodePrefix(input, input.AsSpan(1), out _, token)).Throws<ArgumentException>();
        await Assert.That(() => PdfRunLength.DecodePrefix(input, input.AsSpan(1), out _, token)).Throws<ArgumentException>();
        await Assert.That(input[1]).IsEqualTo(Guard);
    }

    /// <summary>Checks damaged inputs and arbitrary caps against the existing unbounded decode, with a guard after the output.</summary>
    [Test]
    public void DecodePrefix_DamagedBytes_MatchTheUnboundedPrefix() =>
        Gen.Select(Gen.Byte.Array[0, Limit], Gen.Int[0, Limit], static (bytes, limit) => new PrefixCase(bytes, limit))
            .Sample(static input => MatchesDamaged(input.Bytes, input.Capacity), seed: "0N0XIzNsQ0O2", iter: Cases, threads: 1);

    /// <summary>Checks generated valid streams against the original bytes for every filter and an arbitrary output cap.</summary>
    [Test]
    public void DecodePrefix_EncodedBytes_MatchTheOriginalPrefix()
    {
        const byte Last = 7;
        Gen.Select(Gen.Byte[0, Last].Array[0, Limit], Gen.Int[0, Limit], static (bytes, limit) => new PrefixCase(bytes, limit))
            .Sample(static input => MatchesEncoded(input.Bytes, input.Capacity), seed: "2Rw7Ks5Mx9Tb", iter: Cases, threads: 1);
    }

    /// <summary>Tests each filter on a generated input that may be damaged.</summary>
    /// <param name="source">The encoded input.</param>
    /// <param name="limit">The output cap.</param>
    /// <returns>Whether all the prefixes match.</returns>
    private static bool MatchesDamaged(byte[] source, int limit)
    {
        var token = CancellationToken.None;
        var decoded = new byte[PdfAscii85.GetMaximumDecodedLength(source)];
        var expected = PdfAscii85.Decode(source, decoded, token);
        var output = new byte[limit + 1];
        output[^1] = Guard;
        var actual = PdfAscii85.DecodePrefix(source, output.AsSpan(0, limit), out var truncated, token);
        if (!Matches(output, decoded.AsSpan(0, expected.Written), actual.Written, truncated) || (!truncated && actual != expected))
        {
            return false;
        }

        return MatchesHexAndRuns(source, output);
    }

    /// <summary>Tests a hex or run-length input that may be damaged.</summary>
    /// <param name="source">The encoded input.</param>
    /// <param name="output">The output and trailing guard.</param>
    /// <returns>Whether both prefixes match.</returns>
    private static bool MatchesHexAndRuns(byte[] source, byte[] output)
    {
        var token = CancellationToken.None;
        var decoded = new byte[PdfAsciiHex.GetMaximumDecodedLength(source.Length)];
        var expected = PdfAsciiHex.Decode(source, decoded, token);
        var target = output.AsSpan(..^1);
        target.Clear();
        var actual = PdfAsciiHex.DecodePrefix(source, target, out var truncated, token);
        if (!Matches(output, decoded.AsSpan(0, expected.Written), actual.Written, truncated) || (!truncated && actual != expected))
        {
            return false;
        }

        target.Clear();
        decoded = new byte[PdfRunLength.GetDecodedLength(source, token)];
        _ = PdfRunLength.Decode(source, decoded, token);
        var written = PdfRunLength.DecodePrefix(source, target, out truncated, token);
        return Matches(output, decoded, written, truncated);
    }

    /// <summary>Tests the output prefix of each filter after encoding the original data.</summary>
    /// <param name="source">The original bytes.</param>
    /// <param name="limit">The output cap.</param>
    /// <returns>Whether all prefixes match.</returns>
    private static bool MatchesEncoded(byte[] source, int limit)
    {
        var token = CancellationToken.None;
        var capacity = Math.Max(PdfAscii85.GetMaximumEncodedLength(source.Length), PdfAsciiHex.GetMaximumEncodedLength(source.Length));
        var encoded = new byte[Math.Max(capacity, PdfRunLength.GetMaximumEncodedLength(source.Length))];
        var output = new byte[limit + 1];
        output[^1] = Guard;
        var target = output.AsSpan(..^1);
        var length = PdfAscii85.Encode(source, encoded, token);
        var ascii85 = PdfAscii85.DecodePrefix(encoded.AsSpan(0, length), target, out var cut85, token);
        var good85 = ascii85.Conforming && Matches(output, source, ascii85.Written, cut85);
        target.Clear();
        length = PdfAsciiHex.Encode(source, encoded, token);
        var hex = PdfAsciiHex.DecodePrefix(encoded.AsSpan(0, length), target, out var cutHex, token);
        var goodHex = hex.Conforming && Matches(output, source, hex.Written, cutHex);
        target.Clear();
        length = PdfRunLength.Encode(source, encoded, token);
        var runs = PdfRunLength.DecodePrefix(encoded.AsSpan(0, length), target, out var cutRuns, token);
        return good85 && goodHex && Matches(output, source, runs, cutRuns);
    }

    /// <summary>Checks the prefix, truncation flag and untouched guard.</summary>
    /// <param name="output">The output and trailing guard.</param>
    /// <param name="expected">The full expected output.</param>
    /// <param name="written">The number of bytes the decoder wrote.</param>
    /// <param name="truncated">Whether the decoder reported truncation.</param>
    /// <returns>Whether the data and output limit agree.</returns>
    private static bool Matches(byte[] output, ReadOnlySpan<byte> expected, int written, bool truncated) =>
        written == Math.Min(output.Length - 1, expected.Length)
        && truncated == (expected.Length > written)
        && output.AsSpan(0, written).SequenceEqual(expected[..written])
        && output[^1] == Guard;

    /// <summary>The bytes and output capacity of one fuzz case.</summary>
    /// <param name="Bytes">The input bytes.</param>
    /// <param name="Capacity">The output limit.</param>
    private readonly record struct PrefixCase(byte[] Bytes, int Capacity);
}
