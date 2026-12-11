// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks the RunLength filter against known runs, cut data and round trips.</summary>
public sealed class PdfRunLengthTests
{
    /// <summary>The longest generated input.</summary>
    private const int LongestInput = 1000;

    /// <summary>Checks literal runs, repeat runs, the end marker and data cut short.</summary>
    /// <param name="encoded">The runs in hexadecimal.</param>
    /// <param name="hex">The expected bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0241424380", "414243")]
    [Arguments("FE4180", "414141")]
    [Arguments("FE41800041", "414141")]
    [Arguments("0441", "41")]
    [Arguments("FE", "")]
    [Arguments("80", "")]
    public async Task Decode_Runs_GiveTheBytes(string encoded, string hex, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(encoded);
        var destination = new byte[PdfRunLength.GetDecodedLength(source, cancellationToken)];
        var written = PdfRunLength.Decode(source, destination, cancellationToken);
        await Assert.That(Convert.ToHexString(destination, 0, written)).IsEqualTo(hex);
        await Assert.That(written).IsEqualTo(destination.Length);
    }

    /// <summary>Checks that a repeat run cannot overwrite its own source data.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Decode_OverlappingDestination_ThrowsWithoutChangingTheSource(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString("FE4180");
        await Assert.That(() => PdfRunLength.Decode(source, source, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(Convert.ToHexString(source)).IsEqualTo("FE4180");
    }

    /// <summary>Checks that bytes with long and short runs round trip within the stated bound.</summary>
    [Test]
    public void Encode_GeneratedBytes_RoundTripWithinTheBound() =>
        Gen.Int[0, LongestInput].SelectMany(static length => Gen.Byte[0, 3].Array[length]).Sample(
            static source =>
            {
                var token = CancellationToken.None;
                var runs = new byte[PdfRunLength.GetMaximumEncodedLength(source.Length)];
                var written = PdfRunLength.Encode(source, runs, token);
                var encoded = runs.AsSpan(0, written);
                var decoded = new byte[PdfRunLength.GetDecodedLength(encoded, token)];
                return PdfRunLength.Decode(encoded, decoded, token) == source.Length && decoded.AsSpan().SequenceEqual(source);
            },
            seed: "4Hs8Bn3Ck7Wd");

    /// <summary>Checks that a destination shorter than the runs is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortDestination_Throws() =>
        await Assert.That(static () => PdfRunLength.Decode([0xFE, 0x41, 0x80], new byte[2], CancellationToken.None)).Throws<ArgumentException>();
}
