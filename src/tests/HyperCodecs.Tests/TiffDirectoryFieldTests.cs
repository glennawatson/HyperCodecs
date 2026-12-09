// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks how TIFF directory fields are sized, read and bounded.</summary>
public sealed class TiffDirectoryFieldTests
{
    /// <summary>The number of field type values to try, enough to pass every assigned type.</summary>
    private const int TypeCount = 20;

    /// <summary>A byte value that fills a one-byte field.</summary>
    private const byte ByteValue = 0xAB;

    /// <summary>The length of a classic header.</summary>
    private const ulong ClassicHeaderLength = 8;

    /// <summary>The length of a BigTIFF header.</summary>
    private const ulong BigHeaderLength = 16;

    /// <summary>A field count that is too large to hold in a span.</summary>
    private const ulong HugeCount = uint.MaxValue;

    /// <summary>The TileWidth tag.</summary>
    private const ushort TileWidth = 322;

    /// <summary>The TileLength tag.</summary>
    private const ushort TileLength = 323;

    /// <summary>A tile size that is not a multiple of sixteen.</summary>
    private const uint BadTile = 15;

    /// <summary>A tile size that is a multiple of sixteen.</summary>
    private const uint GoodTile = 16;

    /// <summary>The number of bytes of a short.</summary>
    private const int ShortBytes = 2;

    /// <summary>Checks that every unsigned integer type is read in both byte orders, and that other types are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadUnsigned_EachIntegerType_ReadsTheValue()
    {
        var little = new TiffDirectoryHeader(true, false, 0);
        var big = new TiffDirectoryHeader(false, true, 0);
        byte[] bytes = [ByteValue, 0x01, 0, 0, 0, 0, 0, 0];
        await Assert.That(TiffDirectoryReader.ReadUnsigned(bytes, little, TiffFieldType.Byte)).IsEqualTo(ByteValue);
        await Assert.That(TiffDirectoryReader.ReadUnsigned(bytes, little, TiffFieldType.Short)).IsEqualTo((ulong)(0x0100 | ByteValue));
        await Assert.That(TiffDirectoryReader.ReadUnsigned(bytes, little, TiffFieldType.Long)).IsEqualTo((ulong)(0x0100 | ByteValue));
        await Assert.That(TiffDirectoryReader.ReadUnsigned(bytes, little, TiffFieldType.ImageFileDirectory)).IsEqualTo((ulong)(0x0100 | ByteValue));
        await Assert.That(TiffDirectoryReader.ReadUnsigned(bytes, big, TiffFieldType.Long8)).IsEqualTo(0xAB01000000000000UL);
        await Assert.That(TiffDirectoryReader.ReadUnsigned(bytes, big, TiffFieldType.ImageFileDirectory8)).IsEqualTo(0xAB01000000000000UL);
        TiffFieldType[] accepted = [TiffFieldType.Byte, TiffFieldType.Short, TiffFieldType.Long, TiffFieldType.ImageFileDirectory, TiffFieldType.Long8, TiffFieldType.ImageFileDirectory8];
        var refused = Enumerable.Range(0, TypeCount).Select(static type => (TiffFieldType)type).Where(type => !accepted.Contains(type)).Append((TiffFieldType)ushort.MaxValue);
        foreach (var type in refused)
        {
            await Assert.That(() => TiffDirectoryReader.ReadUnsigned(bytes, little, type)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that field lengths are computed from the type and refused when they cannot be real.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValueLength_TypeAndCount_AreBounded()
    {
        var classic = new TiffDirectoryHeader(true, false, 0);
        var big = new TiffDirectoryHeader(true, true, 0);
        await Assert.That(TiffDirectoryReader.ValueLength(classic, new(0, TiffFieldType.Short, 1, 0))).IsEqualTo(ShortBytes);
        await Assert.That(TiffDirectoryReader.ValueLength(big, new(0, TiffFieldType.Long8, 1, 0))).IsEqualTo(sizeof(ulong));
        await Assert.That(() => TiffDirectoryReader.ValueLength(classic, new(0, TiffFieldType.Long8, 1, 0))).Throws<InvalidDataException>();
        await Assert.That(() => TiffDirectoryReader.ValueLength(classic, new(0, TiffFieldType.Short, HugeCount, 0))).Throws<InvalidDataException>();
        await Assert.That(() => TiffDirectoryReader.ValueLength(classic, new(0, (TiffFieldType)ushort.MaxValue, 1, 0))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a directory that starts inside the header, or a file with no directory, is refused.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadDirectory_InsideTheHeaderOrAbsent_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var classic = new TiffDirectoryHeader(true, false, 0);
        var big = new TiffDirectoryHeader(true, true, 0);
        var source = new byte[(int)(BigHeaderLength + BigHeaderLength)];
        await Assert.That(() => TiffDirectoryReader.ReadDirectory(source, classic, ClassicHeaderLength - 1, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => TiffDirectoryReader.ReadDirectory(source, big, BigHeaderLength - 1, cancellationToken)).Throws<InvalidDataException>();
        var empty = TiffTestFile.Build(true, [], []);
        await Assert.That(() => TiffImages.GetPageCount(empty, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a missing value of an integer field is reported rather than read out of bounds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Get_IndexOutsideTheField_ThrowsInvalidData()
    {
        var header = new TiffDirectoryHeader(true, false, 0);
        byte[] data = [1, 0];
        await Assert.That(() => new TiffIntegerField(data, TiffFieldType.Short, ShortBytes, header).Get(1)).Throws<InvalidDataException>();
        await Assert.That(() => new TiffIntegerField(data, TiffFieldType.Short, ShortBytes, header).Get(-1)).Throws<InvalidDataException>();
        await Assert.That(new TiffIntegerField(data, TiffFieldType.Short, ShortBytes, header).Get(0)).IsEqualTo(1UL);
    }

    /// <summary>Checks the tile size rule at its edges.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsTileDimension_Sizes_FollowTheMultipleOfSixteenRule()
    {
        await Assert.That(TiffGeometry.IsTileDimension(0)).IsFalse();
        await Assert.That(TiffGeometry.IsTileDimension(BadTile)).IsFalse();
        await Assert.That(TiffGeometry.IsTileDimension(GoodTile)).IsTrue();
        await Assert.That(TiffGeometry.IsTileDimension(uint.MaxValue - (GoodTile - 1))).IsFalse();
    }

    /// <summary>Checks that a zero strip height and tile sizes that break the rule are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadStripOrTileGeometry_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(TiffTestEntry.Long(RowsPerStrip, 0)),
            With(TiffTestEntry.Long(TileWidth, BadTile), TiffTestEntry.Long(TileLength, GoodTile)),
            With(TiffTestEntry.Long(TileWidth, GoodTile), TiffTestEntry.Long(TileLength, BadTile)),
            With(TiffTestEntry.Long(TileWidth, GoodTile)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }
}
