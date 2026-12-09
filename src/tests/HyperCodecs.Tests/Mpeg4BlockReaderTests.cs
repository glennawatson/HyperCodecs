// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4BlockReader"/> against bits written with the same code tables.</summary>
public sealed class Mpeg4BlockReaderTests
{
    /// <summary>The run of the third escape in the tests.</summary>
    private const int EscapedRun = 3;

    /// <summary>The level of the third escape in the tests.</summary>
    private const int EscapedLevel = -5;

    /// <summary>The level of the reversible escape in the tests.</summary>
    private const int ReversibleLevel = 7;

    /// <summary>The run of the reversible escape in the tests.</summary>
    private const int ReversibleRun = 2;

    /// <summary>The run that takes a block past its last position.</summary>
    private const int LongestRun = 63;

    /// <summary>The bits of an undefined code.</summary>
    private const int UndefinedCodeBits = 24;

    /// <summary>The bits of a run in an escape.</summary>
    private const int EscapeRunBits = 6;

    /// <summary>The bits of a level in a third escape.</summary>
    private const int EscapeLevelBits = 12;

    /// <summary>The bits of a level in a reversible escape.</summary>
    private const int ReversibleLevelBits = 11;

    /// <summary>The bits that close a reversible escape.</summary>
    private const int ReversibleEndBits = 5;

    /// <summary>The value that closes a reversible escape.</summary>
    private const int ReversibleEnd = 0x10;

    /// <summary>The value of a wrongly closed reversible escape.</summary>
    private const int WrongEnd = 0x11;

    /// <summary>The size of the differences tested.</summary>
    private const int SmallDifference = 3;

    /// <summary>A difference that needs a marker bit after it.</summary>
    private const int LargeDifference = -300;

    /// <summary>The number of coefficients in a block.</summary>
    private const int BlockLength = 64;

    /// <summary>Checks that constant coefficient differences round trip, with a marker bit after the large ones.</summary>
    /// <param name="difference">The difference.</param>
    /// <param name="luminance">Whether the block is a luminance block.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, true)]
    [Arguments(SmallDifference, true)]
    [Arguments(-SmallDifference, false)]
    [Arguments(LargeDifference, true)]
    [Arguments(LargeDifference, false)]
    public async Task ReadConstantDifference_WrittenDifference_RoundTrips(int difference, bool luminance)
    {
        var bits = new Mpeg4TestBits();
        Mpeg4TestMacroblocks.Constant(bits, difference, luminance);

        await Assert.That(ReadConstant(Mpeg4TestStreams.Finish(bits), luminance)).IsEqualTo(difference);
    }

    /// <summary>Checks that an undefined size code is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadConstantDifference_UndefinedSizeCode_ThrowsInvalidData() =>
        await Assert.That(static () => ReadConstant(new byte[UndefinedCodeBits / EscapeRunBits], true)).Throws<InvalidDataException>();

    /// <summary>Checks that listed events and the three escapes of the ordinary code give the events they stand for.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadEvents_PlainAndEscapedEvents_GiveTheirLevels()
    {
        var table = Mpeg4Codes.Intra;
        var plain = FirstSymbol(table, false);
        var last = FirstSymbol(table, true);
        var bits = new Mpeg4TestBits();
        Mpeg4TestMacroblocks.Events(
            bits,
            Mpeg4TestMacroblocks.IntraTable,
            [
                Mpeg4TestEvent.Plain(plain),
                Mpeg4TestEvent.First(plain, true),
                Mpeg4TestEvent.Second(plain),
                Mpeg4TestEvent.Third(false, EscapedRun, EscapedLevel),
                Mpeg4TestEvent.Plain(last),
            ]);
        var block = new int[BlockLength];
        var scan = Mpeg4ScanOrders.Select(false, false, false).ToArray();

        var end = ReadEvents(Mpeg4TestStreams.Finish(bits), table, false, block, -1);

        var position = table.Run(plain);
        await Assert.That(block[scan[position]]).IsEqualTo(table.Level(plain));
        position += table.Run(plain) + 1;
        await Assert.That(block[scan[position]]).IsEqualTo(-(table.Level(plain) + table.MaximumLevel(false, table.Run(plain))));
        position += table.Run(plain) + table.MaximumRun(false, table.Level(plain)) + 1 + 1;
        await Assert.That(block[scan[position]]).IsEqualTo(table.Level(plain));
        position += EscapedRun + 1;
        await Assert.That(block[scan[position]]).IsEqualTo(EscapedLevel);
        position += table.Run(last) + 1;
        await Assert.That(end).IsEqualTo(position);
    }

    /// <summary>Checks that the escape of the reversible codes reads its run and level.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadEvents_ReversibleEscape_GivesItsLevel()
    {
        var bits = new Mpeg4TestBits();
        Mpeg4TestMacroblocks.Events(bits, Mpeg4TestMacroblocks.ReversibleIntraTable, [Mpeg4TestEvent.Reversible(true, ReversibleRun, ReversibleLevel, true)]);
        var block = new int[BlockLength];
        var scan = Mpeg4ScanOrders.Select(false, false, false).ToArray();

        var end = ReadEvents(Mpeg4TestStreams.Finish(bits), Mpeg4Codes.ReversibleIntra, true, block, -1);

        await Assert.That(end).IsEqualTo(ReversibleRun);
        await Assert.That(block[scan[ReversibleRun]]).IsEqualTo(-ReversibleLevel);
    }

    /// <summary>Checks that an undefined coefficient code is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadEvents_UndefinedCode_ThrowsInvalidData() =>
        await Assert.That(static () => ReadEvents(new byte[UndefinedCodeBits / EscapeRunBits], Mpeg4Codes.Intra, false, new int[BlockLength], -1)).Throws<InvalidDataException>();

    /// <summary>Checks that a first or second escape followed by another escape is refused.</summary>
    /// <param name="second">Whether the escape is the second kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadEvents_EscapeFollowedByEscape_ThrowsInvalidData(bool second)
    {
        var table = Mpeg4Codes.Intra;
        var bits = new Mpeg4TestBits();
        var lengths = Mpeg4RunLevelData.IntraLengths;
        var codes = Mpeg4RunLevelData.IntraCodewords;
        bits.Code(lengths, codes, table.Escape);
        bits.Flag(second);
        bits.Flag(false);
        bits.Code(lengths, codes, table.Escape);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => ReadEvents(data, table, false, new int[BlockLength], -1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that coefficients past the last position are refused, whether they are marked last or not.</summary>
    /// <param name="start">The scan position before the event.</param>
    /// <param name="last">Whether the event is marked last.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, true)]
    [Arguments(-1, false)]
    public async Task ReadEvents_CoefficientBeyondTheLastPosition_ThrowsInvalidData(int start, bool last)
    {
        var bits = new Mpeg4TestBits();
        Mpeg4TestMacroblocks.Events(bits, Mpeg4TestMacroblocks.IntraTable, [Mpeg4TestEvent.Third(last, LongestRun, 1)]);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => ReadEvents(data, Mpeg4Codes.Intra, false, new int[BlockLength], start)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a third escape with a missing marker bit is refused.</summary>
    /// <param name="firstMarker">The first marker bit.</param>
    /// <param name="secondMarker">The second marker bit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task ReadEvents_ThirdEscapeWithoutMarkers_ThrowsInvalidData(bool firstMarker, bool secondMarker)
    {
        var table = Mpeg4Codes.Intra;
        var bits = new Mpeg4TestBits();
        bits.Code(Mpeg4RunLevelData.IntraLengths, Mpeg4RunLevelData.IntraCodewords, table.Escape);
        bits.Flag(true);
        bits.Flag(true);
        bits.Flag(true);
        bits.Write(0, EscapeRunBits);
        bits.Flag(firstMarker);
        bits.Write(1, EscapeLevelBits);
        bits.Flag(secondMarker);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => ReadEvents(data, table, false, new int[BlockLength], -1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a reversible escape with a missing marker or end bits is refused.</summary>
    /// <param name="firstMarker">The first marker bit.</param>
    /// <param name="secondMarker">The second marker bit.</param>
    /// <param name="end">The bits that close the escape.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, ReversibleEnd)]
    [Arguments(true, false, ReversibleEnd)]
    [Arguments(true, true, WrongEnd)]
    public async Task ReadEvents_MalformedReversibleEscape_ThrowsInvalidData(bool firstMarker, bool secondMarker, int end)
    {
        var table = Mpeg4Codes.ReversibleIntra;
        var bits = new Mpeg4TestBits();
        bits.Code(Mpeg4RunLevelData.ReversibleIntraLengths, Mpeg4RunLevelData.ReversibleIntraCodewords, table.Escape);
        bits.Flag(firstMarker);
        bits.Flag(true);
        bits.Write(0, EscapeRunBits);
        bits.Flag(secondMarker);
        bits.Write(1, ReversibleLevelBits);
        bits.Write(end, ReversibleEndBits);
        bits.Flag(false);
        var data = Mpeg4TestStreams.Finish(bits);

        await Assert.That(() => ReadEvents(data, table, true, new int[BlockLength], -1)).Throws<InvalidDataException>();
    }

    /// <summary>Finds the first symbol of a table that is, or is not, the last event of a block.</summary>
    /// <param name="table">The table.</param>
    /// <param name="last">Whether to look for a last event.</param>
    /// <returns>The symbol.</returns>
    private static int FirstSymbol(Mpeg4RunLevelTable table, bool last)
    {
        var symbol = 0;
        while (table.IsLast(symbol) != last)
        {
            symbol++;
        }

        return symbol;
    }

    /// <summary>Reads a constant coefficient difference.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="luminance">Whether the block is a luminance block.</param>
    /// <returns>The difference.</returns>
    private static int ReadConstant(byte[] data, bool luminance)
    {
        var bits = new MostSignificantBitReader(data);
        return Mpeg4BlockReader.ReadConstantDifference(ref bits, luminance);
    }

    /// <summary>Reads the events of a block with the identity scaling and the zigzag scan.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="table">The code.</param>
    /// <param name="reversible">Whether the code is a reversible one.</param>
    /// <param name="block">The block to fill.</param>
    /// <param name="position">The scan position before the first event.</param>
    /// <returns>The scan position of the last coefficient.</returns>
    private static int ReadEvents(byte[] data, Mpeg4RunLevelTable table, bool reversible, int[] block, int position)
    {
        var bits = new MostSignificantBitReader(data);
        return Mpeg4BlockReader.ReadEvents(ref bits, table, reversible, Mpeg4Scaling.Identity, Mpeg4ScanOrders.Select(false, false, false), block, position);
    }
}
