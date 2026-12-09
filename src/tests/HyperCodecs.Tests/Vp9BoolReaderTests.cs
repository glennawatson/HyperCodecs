// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP9 boolean decoder against the matching encoder and against damaged partitions.</summary>
public sealed class Vp9BoolReaderTests
{
    /// <summary>The probability used for the skewed symbols.</summary>
    private const int SkewedProbability = 30;

    /// <summary>The width of the literal.</summary>
    private const int LiteralWidth = 7;

    /// <summary>The literal value.</summary>
    private const int LiteralValue = 0x55;

    /// <summary>The number of bits read to run off the end of a one-byte partition.</summary>
    private const int OverreadBits = 64;

    /// <summary>Checks that an empty partition and a partition whose first bit is one are refused.</summary>
    /// <param name="first">The first byte, or a negative value for an empty partition.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0xFF)]
    public async Task Create_MissingZeroMarker_ThrowsInvalidData(int first)
    {
        byte[] partition = first < 0 ? [] : [(byte)first];
        await Assert.That(() => Open(partition)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that symbols written by the encoder are read back, then that trailing zero padding is accepted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EncodedSymbols_RoundTrip()
    {
        var writer = new Vp9TestBoolWriter();
        writer.Write(true, SkewedProbability);
        writer.Write(false, SkewedProbability);
        writer.WriteLiteral(LiteralValue, LiteralWidth);
        await Assert.That(ReadBack(writer.Finish())).IsTrue();
    }

    /// <summary>Checks that a partition with a nonzero byte after the symbols is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Finish_NonzeroPadding_ThrowsInvalidData()
    {
        var writer = new Vp9TestBoolWriter();
        writer.WriteBit(false);
        byte[] partition = [.. writer.Finish(), 1];
        await Assert.That(() => ReadOneBitThenFinish(partition)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that reading past the end of the partition is reported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckBounds_ReadPastEnd_ThrowsInvalidData() => await Assert.That(static () => ReadPastEnd()).Throws<InvalidDataException>();

    /// <summary>Opens a partition and reads nothing.</summary>
    /// <param name="partition">The partition.</param>
    /// <returns>Always true.</returns>
    private static bool Open(byte[] partition)
    {
        _ = new Vp9BoolReader(partition);
        return true;
    }

    /// <summary>Reads the two skewed symbols and the literal that the round trip test wrote.</summary>
    /// <param name="partition">The partition.</param>
    /// <returns>Whether every value matched and the partition ended cleanly.</returns>
    private static bool ReadBack(byte[] partition)
    {
        var reader = new Vp9BoolReader(partition);
        var matches = reader.Read(SkewedProbability) && !reader.Read(SkewedProbability) && reader.Literal(LiteralWidth) == LiteralValue;
        reader.CheckBounds();
        reader.Finish("test partition");
        return matches;
    }

    /// <summary>Reads one equiprobable bit and then checks that the rest of the partition is zero.</summary>
    /// <param name="partition">The partition.</param>
    /// <returns>The bit.</returns>
    private static bool ReadOneBitThenFinish(byte[] partition)
    {
        var reader = new Vp9BoolReader(partition);
        var bit = reader.ReadBit();
        reader.Finish("test partition");
        return bit;
    }

    /// <summary>Reads far more bits than a one-byte partition holds and checks the bounds.</summary>
    /// <returns>Never returns normally.</returns>
    private static bool ReadPastEnd()
    {
        var reader = new Vp9BoolReader(new byte[1]);
        for (var index = 0; index < OverreadBits; index++)
        {
            _ = reader.ReadBit();
        }

        reader.CheckBounds();
        return true;
    }
}
