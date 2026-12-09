// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks the PackBits decoder on runs, literals, padding and damaged input.</summary>
public sealed class TiffPackBitsTests
{
    /// <summary>The number of bytes in the rows that the tests decode.</summary>
    private const int RowBytes = 4;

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
        TiffPackBits.Decode(Convert.FromHexString(encoded), output, rows, cancellationToken);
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
        await Assert.That(() => TiffPackBits.Decode(source, new byte[RowBytes], rows, cancellationToken)).Throws<InvalidDataException>();
    }
}
