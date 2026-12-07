// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks vector groups, scalar tails, and signed column output.</summary>
public sealed class Jpeg2000BytePaletteColumnTests
{
    /// <summary>Gathers the final column of interleaved tables without losing sign or writing beyond the destination.</summary>
    /// <param name="stride">The number of bytes in each table row.</param>
    /// <param name="signed">Whether the column is signed.</param>
    /// <param name="token">Cancels table expansion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(2, true)]
    [Arguments(3, false)]
    [Arguments(4, true)]
    [Arguments(5, false)]
    public async Task Copy_ClippedFinalVector_RespectsStrideAndSign(int stride, bool signed, CancellationToken token)
    {
        const int Entries = 37;
        const int SignBit = 0x80;
        const int Start = 0x70;
        var source = new byte[Entries * stride];
        var output = new long[Entries + 1];
        var expected = new long[output.Length];
        output[^1] = long.MaxValue;
        expected[^1] = long.MaxValue;
        for (var index = 0; index < Entries; index++)
        {
            var value = (byte)(Start + index);
            source[(index * stride) + stride - 1] = value;
            expected[index] = signed ? unchecked((sbyte)value) : value;
        }

        Jpeg2000BytePaletteColumn.Copy(source.AsSpan(stride - 1), output.AsSpan(0, Entries), stride, signed ? SignBit : 0, token);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }
}
