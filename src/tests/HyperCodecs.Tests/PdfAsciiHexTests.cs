// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using CsCheck;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks the ASCIIHex filter against known text, damaged text and round trips.</summary>
public sealed class PdfAsciiHexTests
{
    /// <summary>The longest generated input, long enough for several lines and decode chunks.</summary>
    private const int LongestInput = 5000;

    /// <summary>Checks decoding with white space, lower case, an odd final digit and text after the end marker.</summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="hex">The expected bytes in hexadecimal.</param>
    /// <param name="conforming">Whether the text follows the filter's rules.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("4D616E>", "4D616E", true)]
    [Arguments("4d 61\n6e>", "4D616E", true)]
    [Arguments("a B\nc D>", "ABCD", true)]
    [Arguments("a?b!>", "AB", false)]
    [Arguments("f1af", "F1AF", true)]
    [Arguments("4D6>", "4D60", true)]
    [Arguments("4D>junk", "4D", true)]
    [Arguments("4Dx61>", "4D61", false)]
    [Arguments("", "", true)]
    public async Task Decode_Text_GivesTheBytes(string text, string hex, bool conforming, CancellationToken cancellationToken)
    {
        var source = Encoding.ASCII.GetBytes(text);
        var destination = new byte[PdfAsciiHex.GetMaximumDecodedLength(source.Length)];
        var result = PdfAsciiHex.Decode(source, destination, cancellationToken);
        await Assert.That(Convert.ToHexString(destination, 0, result.Written)).IsEqualTo(hex);
        await Assert.That(result.Conforming).IsEqualTo(conforming);
    }

    /// <summary>Checks that any bytes round trip within the stated bounds.</summary>
    [Test]
    public void Encode_GeneratedBytes_RoundTripWithinTheBounds() =>
        Gen.Int[0, LongestInput].SelectMany(static length => Gen.Byte.Array[length]).Sample(
            static source =>
            {
                var token = CancellationToken.None;
                var text = new byte[PdfAsciiHex.GetMaximumEncodedLength(source.Length)];
                var written = PdfAsciiHex.Encode(source, text, token);
                var decoded = new byte[PdfAsciiHex.GetMaximumDecodedLength(written)];
                var result = PdfAsciiHex.Decode(text.AsSpan(0, written), decoded, token);
                return result.Conforming && decoded.AsSpan(0, result.Written).SequenceEqual(source);
            },
            seed: "9Fd4Vc1Nq8Jh");
}
