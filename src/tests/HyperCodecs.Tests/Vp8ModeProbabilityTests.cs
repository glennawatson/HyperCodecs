// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks that the intra mode probabilities of an inter frame are replaced only when the leading flag says so.</summary>
public sealed class Vp8ModeProbabilityTests
{
    /// <summary>The number of probabilities in the test table.</summary>
    private const int TableLength = 4;

    /// <summary>The bits of each probability.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>The room for the written bits.</summary>
    private const int Capacity = 32;

    /// <summary>The value the table starts with.</summary>
    private const byte Original = 9;

    /// <summary>The first value written when the table is replaced.</summary>
    private const int FirstValue = 40;

    /// <summary>Checks that the table is replaced when the flag is set and kept when it is not.</summary>
    /// <param name="replace">Whether the leading flag is set.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadModes_ReplacesTheTableOnlyWhenFlagged(bool replace)
    {
        var table = Read(replace);
        await Assert.That(table[0]).IsEqualTo(replace ? (byte)FirstValue : Original);
        await Assert.That(table[TableLength - 1]).IsEqualTo(replace ? (byte)(FirstValue + TableLength - 1) : Original);
    }

    /// <summary>Writes a flag and the probabilities after it, then reads them into a table.</summary>
    /// <param name="replace">Whether the leading flag is set.</param>
    /// <returns>The table after reading.</returns>
    private static byte[] Read(bool replace)
    {
        var buffer = new byte[Capacity];
        var writer = new Vp8BoolWriter(buffer);
        writer.Flag(replace);
        if (replace)
        {
            for (var index = 0; index < TableLength; index++)
            {
                writer.Literal(FirstValue + index, ProbabilityBits);
            }
        }

        _ = writer.Finish();
        var reader = new Vp8Boolean(buffer);
        var table = new byte[TableLength];
        Array.Fill(table, Original);
        Vp8VideoEntropy.ReadModes(ref reader, table);
        return table;
    }
}
