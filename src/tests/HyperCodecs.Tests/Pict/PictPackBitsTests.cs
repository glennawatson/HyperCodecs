// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Pict;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the PackBits row expansion.</summary>
public sealed class PictPackBitsTests
{
    /// <summary>The control byte that does nothing.</summary>
    private const byte NoOperation = 0x80;

    /// <summary>The control byte that repeats a sample three times.</summary>
    private const byte RepeatThree = 0xFE;

    /// <summary>The control byte that repeats a sample twice.</summary>
    private const byte RepeatTwo = 0xFF;

    /// <summary>The control byte that copies three literal samples.</summary>
    private const byte LiteralThree = 0x02;

    /// <summary>The control byte that copies four literal samples.</summary>
    private const byte LiteralFour = 0x03;

    /// <summary>The control byte that copies one literal sample.</summary>
    private const byte LiteralOne = 0x00;

    /// <summary>Expands literal runs, repeated runs and no-operation controls into one row.</summary>
    /// <param name="encoded">The packed row.</param>
    /// <param name="unit">The bytes per sample.</param>
    /// <param name="expected">The expected row.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { LiteralThree, 1, 2, 3 }, 1, new byte[] { 1, 2, 3 })]
    [Arguments(new byte[] { RepeatThree, 7 }, 1, new byte[] { 7, 7, 7 })]
    [Arguments(new byte[] { NoOperation, LiteralOne, 9 }, 1, new byte[] { 9 })]
    [Arguments(new byte[] { RepeatTwo, 1, 2 }, 2, new byte[] { 1, 2, 1, 2 })]
    [Arguments(new byte[] { LiteralOne, 1, 2 }, 2, new byte[] { 1, 2 })]
    [Arguments(new byte[] { RepeatTwo, 5, LiteralOne, 6 }, 1, new byte[] { 5, 5, 6 })]
    public async Task Unpack_ValidRow_FillsTheRow(byte[] encoded, int unit, byte[] expected)
    {
        var row = new byte[expected.Length];
        PictPackBits.Unpack(encoded, row, unit);

        await Assert.That(row).IsEquivalentTo(expected);
    }

    /// <summary>Refuses a run that is longer than the row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Unpack_RunLongerThanTheRow_ThrowsInvalidData()
    {
        byte[] encoded = [LiteralFour, 1, 2, 3, 4];

        await Assert.That(() => PictPackBits.Unpack(encoded, new byte[LiteralThree + 1], 1)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses data that stops before the row is full.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Unpack_DataShorterThanTheRow_ThrowsInvalidData()
    {
        byte[] encoded = [LiteralOne, 1];

        await Assert.That(() => PictPackBits.Unpack(encoded, new byte[LiteralThree], 1)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a literal run whose bytes are missing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Unpack_LiteralRunCutShort_ThrowsInvalidData()
    {
        byte[] encoded = [LiteralFour, 1];

        await Assert.That(() => PictPackBits.Unpack(encoded, new byte[LiteralFour + 1], 1)).Throws<InvalidDataException>();
    }
}
