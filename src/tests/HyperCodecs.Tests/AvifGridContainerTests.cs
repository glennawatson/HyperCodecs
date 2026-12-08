// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;
using HyperCodecs.Mp4;
using static HyperCodecs.Tests.AvifComposer;

namespace HyperCodecs.Tests;

/// <summary>Decodes recomposed AVIF grids with unusual or damaged boxes.</summary>
public sealed class AvifGridContainerTests
{
    /// <summary>The tile width and height.</summary>
    private const int Tile = 64;

    /// <summary>The number of tile columns.</summary>
    private const int Columns = 2;

    /// <summary>The length of a grid descriptor.</summary>
    private const int DescriptorLength = 8;

    /// <summary>The width of a 32-bit item location field.</summary>
    private const int Word = 4;

    /// <summary>The AV1 item type.</summary>
    private const string Av01 = "av01";

    /// <summary>The derived image reference type.</summary>
    private const string Derived = "dimg";

    /// <summary>The grid item type.</summary>
    private const string GridType = "grid";

    /// <summary>The size of a box header plus the version and flags of a full box.</summary>
    private const int FullBoxHeaderLength = 0x0C;

    /// <summary>The number of tile columns that does not fit the stack.</summary>
    private const int ManyColumns = 9;

    /// <summary>The widths of 32-bit offsets and lengths without a base offset or index.</summary>
    private static readonly (int Offset, int Length, int Base, int Index) Plain = (Word, Word, 0, 0);

    /// <summary>The grid edits that must be rejected as invalid data.</summary>
    private static readonly Dictionary<string, Action<AvifComposer>> InvalidEdits = new(StringComparer.Ordinal)
    {
        ["ref-version"] = static composer => composer.Set(Part.ItemReference, FullBox("iref", 0x02, 0)),
        ["ref-missing"] = static composer => composer.Set(Part.ItemReference, null),
        ["ref-no-derived"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference("cdsc", 0, 1, 0x02))),
        ["ref-twice"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference(Derived, 0, 1, 0x02, 0x03), Reference(Derived, 0, 1, 0x02, 0x03))),
        ["ref-count"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference(Derived, 0, 1, 0x02))),
        ["ref-trailing"] = static composer => composer.Set(Part.ItemReference, Iref(0, Box(Derived, Number(0x02, 1, 0x02, 0x02, 0x03), [0]))),
        ["ref-zero"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference(Derived, 0, 1, 0, 0x03))),
        ["ref-self"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference(Derived, 0, 1, 1, 0x03))),
        ["descriptor-size"] = static composer => composer.Set(Part.MediaData, [.. GridDescriptor(1, Columns, Tile * Columns, Tile + 1), .. TilePayload()]),
        ["descriptor-version"] = static composer => composer.Set(Part.MediaData, [1, 0, 0, 1, 0, Tile * Columns, 0, Tile, .. TilePayload()]),
        ["descriptor-too-large"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, DescriptorLength), (0, 0x05)]), TileItem(0x02), TileItem(0x03))),
        ["tile-no-info"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 0, GridType), Infe(0x02, 0x02, 0, Av01))),
        ["tile-no-location"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, DescriptorLength)]), TileItem(0x02))),
        ["tile-location-twice"] = static composer =>
            composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, DescriptorLength)]), TileItem(0x02), TileItem(0x03), TileItem(0x03))),
        ["tile-no-extents"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, DescriptorLength)]), TileItem(0x02), Item(0x03, 0, 0, 0, []))),
        ["tile-size-differs"] = static composer =>
        {
            composer.Set(Part.PropertyContainer, Ipco(Ispe(Tile * Columns, Tile), Ispe(Tile, Tile), Ispe(Tile / 0x02, Tile)));
            composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [1]), (0x02, [0x02]), (0x03, [0x03])));
        },
        ["association-trailing"] = static composer =>
            composer.Set(Part.PropertyAssociation, FullBox("ipma", 0, 0, Ipma(0, false, (1, [1]), (0x02, [0x02]), (0x03, [0x02]))[FullBoxHeaderLength..], [0])),
        ["tile-property-index"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [1]), (0x02, [0x02]), (0x03, [0x09]))),
    };

    /// <summary>The grid edits that must be rejected as unsupported.</summary>
    private static readonly Dictionary<string, Action<AvifComposer>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["ref-auxiliary"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference("auxl", 0, 1, 0x02), Reference(Derived, 0, 1, 0x02, 0x03))),
        ["tile-type"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 0, GridType), Infe(0x02, 0x02, 0, Av01), Infe(0x02, 0x03, 0, "hvc1"))),
        ["tile-described-twice"] = static composer =>
            composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 0, GridType), Infe(0x02, 0x02, 0, Av01), Infe(0x02, 0x03, 0, Av01), Infe(0x02, 0x03, 0, Av01))),
        ["tile-protected"] = static composer => composer.Set(Part.ItemInformation, Iinf(0, Infe(0x02, 1, 0, GridType), Infe(0x02, 0x02, 0, Av01), Infe(0x02, 0x03, 1, Av01))),
        ["tile-rotated"] = static composer =>
        {
            composer.Set(Part.PropertyContainer, Ipco(Ispe(Tile * Columns, Tile), Ispe(Tile, Tile), Box("irot", [0])));
            composer.Set(Part.PropertyAssociation, Ipma(0, false, (1, [1]), (0x02, [0x02]), (0x03, [0x02, 0x03])));
        },
    };

    /// <summary>The grid edits that must still decode.</summary>
    private static readonly Dictionary<string, Action<AvifComposer>> AcceptedEdits = new(StringComparer.Ordinal)
    {
        ["wide-identifiers"] = static composer =>
        {
            composer.Set(Part.ItemReference, Iref(1, Reference(Derived, 1, 1, 0x02, 0x03)));
            composer.Set(Part.ItemInformation, Iinf(1, Infe(0x03, 1, 0, GridType), Infe(0x03, 0x02, 0, Av01), Infe(0x03, 0x03, 0, Av01)));
            composer.Set(Part.PropertyAssociation, Ipma(1, true, (1, [1]), (0x02, [0x02]), (0x03, [0x02])));
        },
        ["other-owner-list"] = static composer => composer.Set(Part.ItemReference, Iref(0, Reference(Derived, 0, 0x09, 0x02), Reference(Derived, 0, 1, 0x02, 0x03))),
        ["split-descriptor"] = static composer => composer.SetLocation(Iloc(0, Plain, Item(1, 0, 0, 0, [(0, 0x04), (0x04, 0x04)]), TileItem(0x02), TileItem(0x03))),
        ["many-properties"] = static composer => composer.Set(Part.PropertyContainer, Ipco([Ispe(Tile * Columns, Tile), Ispe(Tile, Tile), .. Enumerable.Repeat(Box("zzzz", Number(Word, 0)), 0x14)])),
        ["other-item-association"] = static composer => composer.Set(Part.PropertyAssociation, Ipma(0, false, (0x09, [0x02]), (1, [1]), (0x02, [0, 0x02]), (0x03, [0x02]))),
    };

    /// <summary>Gets the names of the invalid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidEdits.Keys;

    /// <summary>Gets the names of the unsupported cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Gets the names of the accepted cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> AcceptedNames() => AcceptedEdits.Keys;

    /// <summary>Decodes the unedited grid.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ComposedGrid_PlacesTheTilesSideBySide(CancellationToken cancellationToken)
    {
        var decoded = new byte[Tile * Tile * Columns * ImageSize.PixelBytes];
        var size = AvifImages.Decode(Compose().Build(), decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Tile * Columns, Tile));
        await Assert.That(decoded.AsSpan().SequenceEqual(ExpectedGrid(Columns))).IsTrue();
    }

    /// <summary>Rejects grids with damaged boxes.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task Decode_DamagedGrid_Throws(string name, CancellationToken cancellationToken)
    {
        var composer = Compose();
        InvalidEdits[name](composer);
        var file = composer.Build();
        var decoded = new byte[Tile * Tile * Columns * ImageSize.PixelBytes];
        await Assert.That(() => AvifImages.Decode(file, decoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects grids that use unsupported features.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task Decode_UnsupportedGrid_Throws(string name, CancellationToken cancellationToken)
    {
        var composer = Compose();
        UnsupportedEdits[name](composer);
        var file = composer.Build();
        var decoded = new byte[Tile * Tile * Columns * ImageSize.PixelBytes];
        await Assert.That(() => AvifImages.Decode(file, decoded, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes grids that use optional layouts.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(AcceptedNames))]
    public async Task Decode_OptionalGridLayout_PlacesTheTiles(string name, CancellationToken cancellationToken)
    {
        var composer = Compose();
        AcceptedEdits[name](composer);
        var decoded = new byte[Tile * Tile * Columns * ImageSize.PixelBytes];
        _ = AvifImages.Decode(composer.Build(), decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(ExpectedGrid(Columns))).IsTrue();
    }

    /// <summary>Rejects trailing association bytes when the tile properties are read without the primary pass.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadGrid_TrailingAssociationBytes_Throws(CancellationToken cancellationToken)
    {
        var composer = Compose();
        composer.Set(Part.PropertyAssociation, FullBox("ipma", 0, 0, Ipma(0, false, (1, [1]), (0x02, [0x02]), (0x03, [0x02]))[FullBoxHeaderLength..], [0]));
        var file = composer.Build();
        var metadata = AvifPrimaryItem.GetMetadata(file, cancellationToken);
        await Assert.That(() => ReadGridProperties(file, metadata, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes a grid with more references than fit on the stack, all pointing at one tile.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ManyReferences_UsesRentedStorage(CancellationToken cancellationToken)
    {
        var composer = Compose(ManyColumns);
        var decoded = new byte[Tile * Tile * ManyColumns * ImageSize.PixelBytes];
        _ = AvifImages.Decode(composer.Build(), decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(ExpectedGrid(ManyColumns))).IsTrue();
    }

    /// <summary>Encodes and decodes an image with more than the stack-allocated number of tiles.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ManyTiles_RoundTrips(CancellationToken cancellationToken)
    {
        const int Width = Tile * 0x41;
        var pixels = new byte[Width * Tile * ImageSize.PixelBytes];
        for (var index = 0; index < Width * Tile; index++)
        {
            pixels.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes - 1).Fill((byte)(index % Tile < Tile / 0x02 ? 0x30 : 0xC0));
            pixels[(index * ImageSize.PixelBytes) + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        AvifEncoder.Encode(pixels, new(Width, Tile), writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        _ = AvifImages.Decode(writer.WrittenSpan, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Reads the tile properties of a grid.</summary>
    /// <param name="file">The file bytes.</param>
    /// <param name="metadata">The file metadata box.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    private static void ReadGridProperties(byte[] file, Mp4Box metadata, CancellationToken cancellationToken)
    {
        AvifGridCell[] cells = [new(0x02, 0), new(0x03, 1)];
        AvifProperties.ReadGrid(file, metadata, cells, cancellationToken);
    }

    /// <summary>Builds a two-tile grid in which both tiles share one coded image.</summary>
    /// <param name="columns">The number of tile columns.</param>
    /// <returns>The composer.</returns>
    private static AvifComposer Compose(int columns = Columns)
    {
        var composer = new AvifComposer();
        var tile = TilePayload();
        List<byte[]> infos = [Infe(0x02, 1, 0, GridType), Infe(0x02, 0x02, 0, Av01)];
        List<uint> references = [];
        for (var index = 0; index < columns; index++)
        {
            references.Add(columns == Columns ? (uint)(index + 0x02) : 0x02);
        }

        if (columns == Columns)
        {
            infos.Add(Infe(0x02, 0x03, 0, Av01));
        }

        composer.Set(Part.PrimaryItem, Pitm(0, 1));
        composer.Set(Part.ItemInformation, Iinf(0, [.. infos]));
        composer.SetLocation(columns == Columns
            ? Iloc(0, Plain, Item(1, 0, 0, 0, [(0, DescriptorLength)]), TileItem(0x02), TileItem(0x03))
            : Iloc(0, Plain, Item(1, 0, 0, 0, [(0, DescriptorLength)]), TileItem(0x02)));
        composer.Set(Part.ItemReference, Iref(0, Reference(Derived, 0, 1, [.. references])));
        composer.Set(Part.PropertyContainer, Ipco(Ispe((uint)(Tile * columns), Tile), Ispe(Tile, Tile)));
        composer.Set(
            Part.PropertyAssociation,
            columns == Columns ? Ipma(0, false, (1, [1]), (0x02, [0x02]), (0x03, [0x02])) : Ipma(0, false, (1, [1]), (0x02, [0x02])));
        composer.Set(Part.MediaData, [.. GridDescriptor(1, columns, Tile * columns, Tile), .. tile]);
        return composer;
    }

    /// <summary>Describes a tile item that shares the coded image stored after the descriptor.</summary>
    /// <param name="identifier">The item identifier.</param>
    /// <returns>The location entry.</returns>
    private static IlocItem TileItem(uint identifier) => Item(identifier, 0, 0, 0, [(DescriptorLength, (ulong)TilePayload().Length)]);

    /// <summary>Encodes one tile.</summary>
    /// <returns>The AV1 item payload.</returns>
    private static byte[] TilePayload()
    {
        var writer = new ArrayBufferWriter<byte>();
        AvifEncoder.Encode(TilePixels(), new(Tile, Tile), writer, CancellationToken.None);
        var payload = new byte[AvifImages.GetPrimaryAv1ByteCount(writer.WrittenSpan, CancellationToken.None)];
        _ = AvifImages.CopyPrimaryAv1(writer.WrittenSpan, payload, CancellationToken.None);
        return payload;
    }

    /// <summary>Gets the pixels of one tile.</summary>
    /// <returns>Opaque pixels in two grays.</returns>
    private static byte[] TilePixels()
    {
        var pixels = new byte[Tile * Tile * ImageSize.PixelBytes];
        for (var index = 0; index < Tile * Tile; index++)
        {
            pixels.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes - 1).Fill((byte)(index % Tile < Tile / 0x02 ? 0x30 : 0xC0));
            pixels[(index * ImageSize.PixelBytes) + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Repeats the tile pixels across a row of tiles.</summary>
    /// <param name="columns">The number of tile columns.</param>
    /// <returns>The expected grid pixels.</returns>
    private static byte[] ExpectedGrid(int columns)
    {
        var tile = TilePixels();
        const int RowBytes = Tile * ImageSize.PixelBytes;
        var grid = new byte[RowBytes * columns * Tile];
        for (var row = 0; row < Tile; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                tile.AsSpan(row * RowBytes, RowBytes).CopyTo(grid.AsSpan(((row * columns) + column) * RowBytes));
            }
        }

        return grid;
    }
}
