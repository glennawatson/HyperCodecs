// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks the PackBits codec on runs, literals, padding, damaged input and round trips.</summary>
public sealed class PackBitsTests
{
    /// <summary>The number of bytes in the rows that the tests decode.</summary>
    private const int RowBytes = 4;

    /// <summary>The longest generated row.</summary>
    private const int LongestRow = 300;

    /// <summary>The most generated rows.</summary>
    private const int MostRows = 6;

    /// <summary>Checks that repeated runs, literal runs and no-op codes fill the rows.</summary>
    /// <param name="encoded">The encoded segment in hexadecimal.</param>
    /// <param name="rows">The number of rows.</param>
    /// <param name="expected">The decoded segment in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FD09", 1, "09090909")]
    [Arguments("0301020304", 1, "01020304")]
    [Arguments("80FD0980", 1, "09090909")]
    [Arguments("FD09808080", 1, "09090909")]
    [Arguments("FF05FF06", 2, "05050606")]
    [Arguments("01AABBFF07", 2, "AABB0707")]
    public async Task Decode_ValidRuns_FillTheRows(string encoded, int rows, string expected, CancellationToken cancellationToken)
    {
        var output = new byte[RowBytes];
        PackBits.Decode(Convert.FromHexString(encoded), output, rows, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Checks that truncated runs, runs across a row and extra data are refused.</summary>
    /// <param name="encoded">The encoded segment in hexadecimal.</param>
    /// <param name="rows">The number of rows.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", 1)]
    [Arguments("FE07", 1)]
    [Arguments("FC09", 1)]
    [Arguments("0301", 1)]
    [Arguments("FD0905", 1)]
    [Arguments("FA09", 2)]
    public async Task Decode_DamagedRuns_ThrowsInvalidData(string encoded, int rows, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(encoded);
        await Assert.That(() => PackBits.Decode(source, new byte[RowBytes], rows, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that asking for capacity for a huge row does not wrap to a smaller length.</summary>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task GetMaximumEncodedLength_HugeRow_Throws() =>
        await Assert.That(static () => PackBits.GetMaximumEncodedLength(int.MaxValue, int.MaxValue)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks the encoder refuses an overlapping buffer or a nonempty destination that is too short.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Encode_InvalidDestination_ThrowsWithoutChangingTheSource(CancellationToken cancellationToken)
    {
        byte[] source = [0xA6];
        await Assert.That(() => PackBits.Encode(source, 1, source, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => PackBits.Encode(source, 1, new byte[1], cancellationToken)).Throws<ArgumentException>();
        await Assert.That(Convert.ToHexString(source)).IsEqualTo("A6");
    }

    /// <summary>Checks that rows with runs and literals survive encoding, fit the stated bound, and match the counting pass.</summary>
    [Test]
    public void Encode_GeneratedRows_RoundTripWithinTheBound() =>
        Gen.Int[1, LongestRow]
            .SelectMany(static rowBytes => Gen.Int[1, MostRows]
                .SelectMany(rows => Gen.Byte[0, 3].Array[rowBytes * rows].Select(data => new PackBitsRows(data, rowBytes))))
            .Sample(
                static rows =>
                {
                    var token = CancellationToken.None;
                    var encoded = new byte[PackBits.GetMaximumEncodedLength(rows.Data.Length, rows.RowBytes)];
                    var written = PackBits.Encode(rows.Data, rows.RowBytes, encoded, token);
                    var decoded = new byte[rows.Data.Length];
                    PackBits.Decode(encoded.AsSpan(0, written), decoded, rows.Data.Length / rows.RowBytes, token);
                    return written == PackBits.Encode(rows.Data, rows.RowBytes, [], token) && decoded.AsSpan().SequenceEqual(rows.Data);
                },
                seed: "6Pt2Hw9Lk4Qz");
}
