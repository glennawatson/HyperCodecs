// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using CsCheck;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks the ASCII85 filter against known text, damaged text and round trips.</summary>
public sealed class PdfAscii85Tests
{
    /// <summary>The longest generated input.</summary>
    private const int LongestInput = 600;

    /// <summary>Checks known encodings, including the 'z' group and partial final groups.</summary>
    /// <param name="hex">The bytes in hexadecimal.</param>
    /// <param name="text">The expected text.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", "~>")]
    [Arguments("4D616E20", "9jqo^~>")]
    [Arguments("00000000", "z~>")]
    [Arguments("4D", "9`~>")]
    [Arguments("4D616E", "9jqo~>")]
    [Arguments("FFFFFFFF", "s8W-!~>")]
    public async Task Encode_KnownBytes_GiveTheStandardText(string hex, string text, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hex);
        var destination = new byte[PdfAscii85.GetMaximumEncodedLength(source.Length)];
        var written = PdfAscii85.Encode(source, destination, cancellationToken);
        await Assert.That(Encoding.ASCII.GetString(destination, 0, written)).IsEqualTo(text);
    }

    /// <summary>Checks decoding of conforming text with white space, a prefix and a cut end marker.</summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="hex">The expected bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("9jqo^~>", "4D616E20")]
    [Arguments(" <~9jq\no^~>", "4D616E20")]
    [Arguments("zz~>", "0000000000000000")]
    [Arguments("9`~>", "4D")]
    [Arguments("9jqo~", "4D616E")]
    public async Task Decode_ConformingText_GivesTheBytes(string text, string hex, CancellationToken cancellationToken)
    {
        var result = Decode(text, cancellationToken);
        await Assert.That(result.Hex).IsEqualTo(hex);
        await Assert.That(result.Conforming).IsTrue();
    }

    /// <summary>Checks that damaged text decodes as far as it can and is reported as not conforming.</summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="hex">The expected bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("9jqo^x~>", "4D616E20")]
    [Arguments("9jz~>", "00000000")]
    [Arguments("s8W-\"~>", "00000000")]
    [Arguments("9jqo^9~>", "4D616E20")]
    public async Task Decode_DamagedText_DecodesWhatItCanAndSaysSo(string text, string hex, CancellationToken cancellationToken)
    {
        var result = Decode(text, cancellationToken);
        await Assert.That(result.Hex).IsEqualTo(hex);
        await Assert.That(result.Conforming).IsFalse();
    }

    /// <summary>Checks that any bytes, with zero groups and partial ends, round trip within the stated bounds.</summary>
    [Test]
    public void Encode_GeneratedBytes_RoundTripWithinTheBounds() =>
        Gen.Int[0, LongestInput].SelectMany(static length => Gen.Byte[0, 2].Array[length]).Sample(
            static source =>
            {
                var token = CancellationToken.None;
                var text = new byte[PdfAscii85.GetMaximumEncodedLength(source.Length)];
                var written = PdfAscii85.Encode(source, text, token);
                var encoded = text.AsSpan(0, written);
                var decoded = new byte[PdfAscii85.GetMaximumDecodedLength(encoded)];
                var result = PdfAscii85.Decode(encoded, decoded, token);
                return result.Conforming && decoded.AsSpan(0, result.Written).SequenceEqual(source);
            },
            seed: "2Rw7Ks5Mx9Tb");

    /// <summary>Checks that a destination too short for the bound is refused before anything is written.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortDestination_Throws() =>
        await Assert.That(static () => PdfAscii85.Decode("9jqo^~>"u8, new byte[1], CancellationToken.None)).Throws<ArgumentException>();

    /// <summary>Decodes ASCII text.</summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The bytes in hexadecimal and whether the text conformed.</returns>
    private static PdfTextDecoded Decode(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.ASCII.GetBytes(text);
        var destination = new byte[PdfAscii85.GetMaximumDecodedLength(source)];
        var result = PdfAscii85.Decode(source, destination, cancellationToken);
        return new(Convert.ToHexString(destination, 0, result.Written), result.Conforming);
    }
}
