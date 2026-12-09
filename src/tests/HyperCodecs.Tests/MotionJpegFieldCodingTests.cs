// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests the field metadata and default tables of a QuickTime Motion JPEG track.</summary>
public sealed class MotionJpegFieldCodingTests
{
    /// <summary>The marker byte of a quantisation table.</summary>
    private const byte QuantisationMarker = 0xDB;

    /// <summary>The bytes of the length word of a table segment.</summary>
    private const int LengthBytes = 2;

    /// <summary>The bytes of table definitions used by the tests.</summary>
    private const int TableBytes = 5;

    /// <summary>The value of every byte of table definitions.</summary>
    private const byte Definition = 0x55;

    /// <summary>The bytes of the sample entry before the table stream, plus the start-of-image marker and the table marker.</summary>
    private const int TablesStart = MotionJpegFieldCoding.FixedBytes + sizeof(uint);

    /// <summary>Checks that a default table with its marker and length is stored as its payload only.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateConfiguration_TableWithMarker_KeepsItsPayloadOnly()
    {
        var configuration = MotionJpegFieldCoding.CreateConfiguration([], false, MarkedTable(0), []);
        await Assert.That(configuration.AsSpan().IndexOf(Fill(TableBytes))).IsEqualTo(TablesStart + LengthBytes);
    }

    /// <summary>Checks that data after a marked default table is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateConfiguration_TableWithTrailingData_ThrowsInvalidData()
    {
        var table = MarkedTable(1);
        await Assert.That(() => MotionJpegFieldCoding.CreateConfiguration([], false, table, [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a table whose first word is its own length loses that word, and other tables are kept whole.</summary>
    /// <param name="prefixed">Whether the table starts with its length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CreateConfiguration_TableWithOrWithoutLengthWord_KeepsTheDefinitions(bool prefixed)
    {
        var table = prefixed ? (byte[])[0, TableBytes + LengthBytes, .. Fill(TableBytes)] : Fill(TableBytes + LengthBytes);
        var configuration = MotionJpegFieldCoding.CreateConfiguration([], false, [], table);
        var payload = prefixed ? TableBytes : TableBytes + LengthBytes;
        await Assert.That(configuration.Length).IsEqualTo(TablesStart + payload + sizeof(uint));
    }

    /// <summary>Checks that a table that cannot fit in one segment is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateConfiguration_TableTooLargeForASegment_ThrowsInvalidData()
    {
        var table = Fill(ushort.MaxValue);
        await Assert.That(() => MotionJpegFieldCoding.CreateConfiguration([], false, table, [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that field metadata of the wrong length or with an invalid order is refused.</summary>
    /// <param name="length">The bytes of metadata.</param>
    /// <param name="first">The first byte.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TableBytes, 1)]
    [Arguments(LengthBytes, byte.MaxValue)]
    public async Task CreateConfiguration_InvalidFields_ThrowsInvalidData(int length, byte first)
    {
        var fields = Fill(length);
        fields[0] = first;
        await Assert.That(() => MotionJpegFieldCoding.CreateConfiguration(fields, false, [], [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a one byte table is kept as it is.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateConfiguration_OneByteTable_IsKept()
    {
        var configuration = MotionJpegFieldCoding.CreateConfiguration([], false, Fill(1), []);
        await Assert.That(configuration.Length).IsEqualTo(TablesStart + 1 + sizeof(uint));
    }

    /// <summary>Makes bytes of table definitions.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Fill(int count) => [.. Enumerable.Repeat(Definition, count)];

    /// <summary>Makes a quantisation table with its marker and length word.</summary>
    /// <param name="trailing">The bytes of data after the table.</param>
    /// <returns>The table.</returns>
    private static byte[] MarkedTable(int trailing) => [byte.MaxValue, QuantisationMarker, 0, TableBytes + LengthBytes, .. Fill(TableBytes + trailing)];
}
