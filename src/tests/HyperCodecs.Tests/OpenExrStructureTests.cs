// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images;
using HyperCodecs.Images.OpenExr;

namespace HyperCodecs.Tests;

/// <summary>Checks that malformed OpenEXR headers, channel lists and chunk tables are rejected.</summary>
public sealed class OpenExrStructureTests
{
    /// <summary>The supported file version.</summary>
    private const uint Version = 0x02;

    /// <summary>The longest channel name without the long-name flag.</summary>
    private const int ShortNames = 0x1F;

    /// <summary>The name of the channel-list attribute.</summary>
    private const string ChannelsName = "channels";

    /// <summary>The type of the channel-list attribute.</summary>
    private const string ChannelListType = "chlist";

    /// <summary>The name of the compression attribute.</summary>
    private const string CompressionName = "compression";

    /// <summary>The type of the compression attribute.</summary>
    private const string CompressionType = "compression";

    /// <summary>The name of the data-window attribute.</summary>
    private const string WindowName = "dataWindow";

    /// <summary>The type of the data-window attribute.</summary>
    private const string WindowType = "box2i";

    /// <summary>The name of the tile-description attribute.</summary>
    private const string TilesName = "tiles";

    /// <summary>The FLOAT sample type code.</summary>
    private const int Float = 2;

    /// <summary>The compression code for uncompressed scanlines.</summary>
    private const byte NoCompression = 0;

    /// <summary>The compression code for one-line zlib chunks.</summary>
    private const byte ZipsCompression = 2;

    /// <summary>The version flag for a tiled image.</summary>
    private const uint TiledVersion = 0x202;

    /// <summary>The width that needs more than the decoder's scratch limit for two FLOAT channels.</summary>
    private const int HugeWidth = 8_388_609;

    /// <summary>Rejects a file that does not start with the OpenEXR magic.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WrongMagic_Throws(CancellationToken cancellationToken)
    {
        var source = Image(Version, NoCompression, 1, 1, "Y");
        source[0] ^= 0xFF;
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects versions and flags that the reader does not support.</summary>
    /// <param name="version">The version field.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3U)]
    [Arguments(0x802U)]
    public async Task Read_UnsupportedVersion_Throws(uint version, CancellationToken cancellationToken)
    {
        var source = Image(version, NoCompression, 1, 1, "Y");
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts channel names longer than 31 bytes when the long-name flag is set.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LongNameFlag_AcceptsLongChannelName(CancellationToken cancellationToken)
    {
        var source = Image(0x402, NoCompression, 1, 1, new string('Z', 0x28));
        var header = OpenExrHeader.Read(source, cancellationToken);
        await Assert.That(header.Channels.BytesPerPixel).IsEqualTo(sizeof(float));
    }

    /// <summary>Rejects channel lists that are unsorted, repeated, empty or followed by extra bytes.</summary>
    /// <param name="shape">The kind of malformed list.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task Read_MalformedChannelList_Throws(int shape, CancellationToken cancellationToken)
    {
        var channels = shape switch
        {
            0 => ChannelList("B", "A"),
            1 => ChannelList("A", "A"),
            0x02 => ChannelList(),
            _ => [.. ChannelList("A"), 0x01],
        };
        var source = File(
            Version,
            Attribute(ChannelsName, ChannelListType, channels),
            Attribute(CompressionName, CompressionType, [NoCompression]),
            Attribute(WindowName, WindowType, Window(0, 0, 0, 0)));
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects pixel attributes that repeat or have the wrong type or length.</summary>
    /// <param name="shape">The kind of malformed attribute.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Read_MalformedPixelAttribute_Throws(int shape, CancellationToken cancellationToken)
    {
        var channels = Attribute(ChannelsName, ChannelListType, ChannelList("Y"));
        var window = Attribute(WindowName, WindowType, Window(0, 0, 0, 0));
        var compression = Attribute(CompressionName, CompressionType, [NoCompression]);
        var source = shape switch
        {
            0 => File(Version, channels, window, window, compression),
            1 => File(Version, channels, Attribute(WindowName, WindowType, new byte[0x08]), compression),
            0x02 => File(Version, channels, Attribute("dataWindow", "box2f", Window(0, 0, 0, 0)), compression),
            0x03 => File(Version, channels, window, compression, compression),
            _ => File(Version, channels, channels, window, compression),
        };
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects data windows that are empty or too large.</summary>
    /// <param name="maximumX">The inclusive right edge.</param>
    /// <param name="maximumY">The inclusive bottom edge.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, 0)]
    [Arguments(0, -1)]
    [Arguments(int.MaxValue, 0)]
    [Arguments(0, int.MaxValue)]
    public async Task Read_InvalidDataWindow_Throws(int maximumX, int maximumY, CancellationToken cancellationToken)
    {
        var source = File(
            Version,
            Attribute(ChannelsName, ChannelListType, ChannelList("Y")),
            Attribute(CompressionName, CompressionType, [NoCompression]),
            Attribute(WindowName, WindowType, Window(0, 0, maximumX, maximumY)));
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects tile sizes that are zero or too large.</summary>
    /// <param name="width">The tile width.</param>
    /// <param name="height">The tile height.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 5U)]
    [Arguments(5U, 0U)]
    [Arguments(0x80000000U, 5U)]
    [Arguments(5U, 0x80000000U)]
    public async Task Read_InvalidTileSize_Throws(uint width, uint height, CancellationToken cancellationToken)
    {
        var tiles = new byte[9];
        BinaryPrimitives.WriteUInt32LittleEndian(tiles, width);
        BinaryPrimitives.WriteUInt32LittleEndian(tiles.AsSpan(0x04), height);
        var source = File(
            TiledVersion,
            Attribute(ChannelsName, ChannelListType, ChannelList("Y")),
            Attribute(CompressionName, CompressionType, [NoCompression]),
            Attribute(WindowName, WindowType, Window(0, 0, 0, 0)),
            Attribute(TilesName, "tiledesc", tiles));
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an image with several tile resolution levels.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MultiLevelTiles_Throws(CancellationToken cancellationToken)
    {
        var tiles = new byte[9];
        tiles[0] = 0x05;
        tiles[0x04] = 0x05;
        tiles[0x08] = 0x01;
        var source = File(
            TiledVersion,
            Attribute(ChannelsName, ChannelListType, ChannelList("Y")),
            Attribute(CompressionName, CompressionType, [NoCompression]),
            Attribute(WindowName, WindowType, Window(0, 0, 0, 0)),
            Attribute(TilesName, "tiledesc", tiles));
        await Assert.That(() => OpenExrHeader.Read(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Maps single luminance, green, blue or alpha channels to output colour channels.</summary>
    /// <param name="name">The only channel name.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("G")]
    [Arguments("B")]
    [Arguments("Y")]
    [Arguments("A")]
    public async Task GetOutputChannels_SingleSupportedChannel_Maps(string name, CancellationToken cancellationToken)
    {
        var channels = OpenExrChannels.Read(ChannelList(name), ShortNames, cancellationToken);
        await Assert.That(channels.GetOutputChannels().BytesPerPixel).IsEqualTo(sizeof(float));
    }

    /// <summary>Rejects channel sets that have no colour, luminance or alpha plane, or use chroma.</summary>
    /// <param name="first">The first channel name.</param>
    /// <param name="second">The second channel name, or empty.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("RY", "")]
    [Arguments("BY", "RY")]
    [Arguments("Z", "")]
    [Arguments("A", "BY")]
    [Arguments("Z1", "Z2")]
    public async Task GetOutputChannels_UnsupportedChannelSet_Throws(string first, string second, CancellationToken cancellationToken)
    {
        var names = string.IsNullOrEmpty(second) ? ChannelList(first) : ChannelList(first, second);
        var channels = OpenExrChannels.Read(names, ShortNames, cancellationToken);
        await Assert.That(() => channels.GetOutputChannels()).Throws<NotSupportedException>();
    }

    /// <summary>Allows auxiliary channels next to the colour channels.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetOutputChannels_ColourAndAuxiliaryChannels_Succeeds(CancellationToken cancellationToken)
    {
        var channels = OpenExrChannels.Read(ChannelList("A", "B", "G", "R", "Z"), ShortNames, cancellationToken);
        await Assert.That(channels.GetOutputChannels().BytesPerPixel).IsEqualTo(0x05 * sizeof(float));
    }

    /// <summary>Reads a luminance-only image and ignores a two-letter auxiliary channel.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetOutputChannels_LuminanceWithAuxiliaryName_Succeeds(CancellationToken cancellationToken)
    {
        var channels = OpenExrChannels.Read(ChannelList("XX", "Y"), ShortNames, cancellationToken);
        await Assert.That(channels.GetOutputChannels().BytesPerPixel).IsGreaterThan(0);
    }

    /// <summary>Rejects a compression method with no decoder.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownCompression_Throws(CancellationToken cancellationToken)
    {
        var source = Image(Version, 0x09, 1, 1, "Y");
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => OpenExrImage.DecodeRedGreenBlueAlpha8(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects offset-table entries that point before the chunks or beyond the file.</summary>
    /// <param name="offset">How the offset is chosen.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Decode_ChunkOffsetOutsidePixelData_Throws(int offset, CancellationToken cancellationToken)
    {
        var header = Image(Version, NoCompression, 1, 1, "Y");
        var source = new byte[header.Length + sizeof(ulong)];
        header.CopyTo(source, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(source.AsSpan(header.Length), offset == 0 ? 0UL : (ulong)source.Length);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => OpenExrImage.DecodeRedGreenBlueAlpha8(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an uncompressed chunk that is shorter than its pixels.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortUncompressedChunk_Throws(CancellationToken cancellationToken)
    {
        var source = WithChunk(Image(Version, NoCompression, 1, 1, "Y"), [0x00, 0x00]);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => OpenExrImage.DecodeRedGreenBlueAlpha8(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compressed chunk whose expanded size is above the scratch limit.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ChunkExpandingBeyondLimit_Throws(CancellationToken cancellationToken)
    {
        var source = WithChunk(Image(Version, ZipsCompression, HugeWidth, 1, "A", "Y"), [0x00, 0x00, 0x00, 0x00]);
        var output = new byte[HugeWidth * ImageSize.PixelBytes];
        await Assert.That(() => OpenExrImage.DecodeRedGreenBlueAlpha8(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Encodes a name with its terminator.</summary>
    /// <param name="name">The ASCII name.</param>
    /// <returns>The terminated name.</returns>
    private static byte[] Name(string name) => [.. Encoding.ASCII.GetBytes(name), 0];

    /// <summary>Encodes one header attribute.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="type">The attribute type.</param>
    /// <param name="payload">The attribute value.</param>
    /// <returns>The encoded attribute.</returns>
    private static byte[] Attribute(string name, string type, byte[] payload)
    {
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
        return [.. Name(name), .. Name(type), .. length, .. payload];
    }

    /// <summary>Encodes a channel list of FLOAT channels.</summary>
    /// <param name="names">The channel names, in file order.</param>
    /// <returns>The channel-list payload.</returns>
    private static byte[] ChannelList(params string[] names)
    {
        var list = new List<byte>();
        foreach (var name in names)
        {
            list.AddRange(Name(name));
            var fields = new byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(fields, Float);
            BinaryPrimitives.WriteInt32LittleEndian(fields.AsSpan(0x08), 1);
            BinaryPrimitives.WriteInt32LittleEndian(fields.AsSpan(0x0C), 1);
            list.AddRange(fields);
        }

        list.Add(0);
        return [.. list];
    }

    /// <summary>Encodes a data window.</summary>
    /// <param name="minimumX">The inclusive left edge.</param>
    /// <param name="minimumY">The inclusive top edge.</param>
    /// <param name="maximumX">The inclusive right edge.</param>
    /// <param name="maximumY">The inclusive bottom edge.</param>
    /// <returns>The box payload.</returns>
    private static byte[] Window(int minimumX, int minimumY, int maximumX, int maximumY)
    {
        var box = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(box, minimumX);
        BinaryPrimitives.WriteInt32LittleEndian(box.AsSpan(0x04), minimumY);
        BinaryPrimitives.WriteInt32LittleEndian(box.AsSpan(0x08), maximumX);
        BinaryPrimitives.WriteInt32LittleEndian(box.AsSpan(0x0C), maximumY);
        return box;
    }

    /// <summary>Encodes the magic, version and attributes.</summary>
    /// <param name="version">The version field.</param>
    /// <param name="attributes">The encoded attributes.</param>
    /// <returns>The file up to the offset table.</returns>
    private static byte[] File(uint version, params byte[][] attributes)
    {
        var file = new List<byte>();
        var fixedFields = new byte[0x08];
        BinaryPrimitives.WriteUInt32LittleEndian(fixedFields, OpenExrHeader.Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(fixedFields.AsSpan(0x04), version);
        file.AddRange(fixedFields);
        foreach (var attribute in attributes)
        {
            file.AddRange(attribute);
        }

        file.Add(0);
        return [.. file];
    }

    /// <summary>Builds a header for a single-row image.</summary>
    /// <param name="version">The version field.</param>
    /// <param name="compression">The compression code.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="names">The channel names.</param>
    /// <returns>The file up to the offset table.</returns>
    private static byte[] Image(uint version, byte compression, int width, int height, params string[] names) => File(
        version,
        Attribute(ChannelsName, ChannelListType, ChannelList(names)),
        Attribute(CompressionName, CompressionType, [compression]),
        Attribute(WindowName, WindowType, Window(0, 0, width - 1, height - 1)));

    /// <summary>Appends a one-entry offset table and a scanline chunk with the given payload.</summary>
    /// <param name="header">The file up to the offset table.</param>
    /// <param name="payload">The bytes after the chunk header.</param>
    /// <returns>The complete file.</returns>
    private static byte[] WithChunk(byte[] header, byte[] payload)
    {
        var table = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(table, (ulong)(header.Length + table.Length));
        var chunkHeader = new byte[0x08];
        BinaryPrimitives.WriteInt32LittleEndian(chunkHeader.AsSpan(0x04), payload.Length);
        return [.. header, .. table, .. chunkHeader, .. payload];
    }
}
