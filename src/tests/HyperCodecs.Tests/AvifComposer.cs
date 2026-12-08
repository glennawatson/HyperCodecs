// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Builds item-based AVIF containers box by box so that damaged or unusual layouts can be tested.</summary>
internal sealed class AvifComposer
{
    /// <summary>The size of a box header.</summary>
    private const int HeaderLength = 8;

    /// <summary>The shift that places a full box version above its flags.</summary>
    private const int VersionShift = 24;

    /// <summary>The size of a full box version and flags field.</summary>
    private const int FullBoxLength = 4;

    /// <summary>The replaceable boxes by part.</summary>
    private readonly Dictionary<Part, byte[]?> _parts = new() { [Part.FileType] = Ftyp("avif", "avif", "mif1"), [Part.PrimaryItem] = Pitm(0, 1), [Part.MediaData] = [] };

    /// <summary>The item location builder, which receives the file offset of the media data payload.</summary>
    private Func<int, byte[]>? _itemLocation;

    /// <summary>The parts of a file that tests can replace.</summary>
    internal enum Part
    {
        /// <summary>The file type box, which is always written.</summary>
        FileType = 0,

        /// <summary>The primary item box.</summary>
        PrimaryItem = 1,

        /// <summary>The item information box.</summary>
        ItemInformation = 2,

        /// <summary>The item reference box.</summary>
        ItemReference = 3,

        /// <summary>The property container box.</summary>
        PropertyContainer = 4,

        /// <summary>The property association box.</summary>
        PropertyAssociation = 5,

        /// <summary>The item data box.</summary>
        ItemData = 6,

        /// <summary>The media data payload.</summary>
        MediaData = 7,
    }

    /// <summary>Gets or sets a value indicating whether the metadata box is left out.</summary>
    internal bool OmitMetadata { get; set; }

    /// <summary>Gets or sets a value indicating whether the item property box is left out.</summary>
    internal bool OmitProperties { get; set; }

    /// <summary>Writes a box.</summary>
    /// <param name="type">The four-character type.</param>
    /// <param name="parts">The payload parts.</param>
    /// <returns>The box bytes.</returns>
    internal static byte[] Box(string type, params byte[][] parts)
    {
        var length = HeaderLength + parts.Sum(static part => part.Length);
        var box = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)length);
        _ = Encoding.ASCII.GetBytes(type, box.AsSpan(sizeof(uint)));
        var offset = HeaderLength;
        foreach (var part in parts)
        {
            part.CopyTo(box, offset);
            offset += part.Length;
        }

        return box;
    }

    /// <summary>Writes a full box.</summary>
    /// <param name="type">The four-character type.</param>
    /// <param name="version">The version.</param>
    /// <param name="flags">The flags.</param>
    /// <param name="parts">The payload parts.</param>
    /// <returns>The box bytes.</returns>
    internal static byte[] FullBox(string type, byte version, uint flags, params byte[][] parts)
    {
        var header = new byte[FullBoxLength];
        BinaryPrimitives.WriteUInt32BigEndian(header, ((uint)version << VersionShift) | flags);
        return Box(type, [header, .. parts]);
    }

    /// <summary>Encodes big-endian numbers.</summary>
    /// <param name="width">The width in bytes, from one to eight.</param>
    /// <param name="values">The values.</param>
    /// <returns>The encoded bytes.</returns>
    internal static byte[] Number(int width, params ulong[] values)
    {
        var bytes = new byte[width * values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            for (var position = 0; position < width; position++)
            {
                bytes[(index * width) + width - 1 - position] = (byte)(values[index] >> (position * HeaderLength));
            }
        }

        return bytes;
    }

    /// <summary>Describes one item location.</summary>
    /// <param name="identifier">The item identifier.</param>
    /// <param name="method">The construction method.</param>
    /// <param name="reference">The data reference index.</param>
    /// <param name="baseOffset">The base offset.</param>
    /// <param name="extents">The offset and length of each extent.</param>
    /// <returns>The location entry.</returns>
    internal static IlocItem Item(uint identifier, ushort method, ushort reference, ulong baseOffset, (ulong Offset, ulong Length)[] extents) =>
        new(identifier, method, reference, baseOffset, extents);

    /// <summary>Writes a file type box.</summary>
    /// <param name="major">The major brand.</param>
    /// <param name="brands">The compatible brands.</param>
    /// <returns>The file type box.</returns>
    internal static byte[] Ftyp(string major, params string[] brands) =>
        Box("ftyp", Encoding.ASCII.GetBytes(major), Number(sizeof(uint), 0), Encoding.ASCII.GetBytes(string.Concat(brands)));

    /// <summary>Writes a primary item box.</summary>
    /// <param name="version">The version.</param>
    /// <param name="identifier">The item identifier.</param>
    /// <returns>The box.</returns>
    internal static byte[] Pitm(byte version, uint identifier) =>
        FullBox("pitm", version, 0, Number(version == 0 ? sizeof(ushort) : sizeof(uint), identifier));

    /// <summary>Writes an item information entry.</summary>
    /// <param name="version">The entry version.</param>
    /// <param name="identifier">The item identifier.</param>
    /// <param name="protection">The protection index.</param>
    /// <param name="type">The item type.</param>
    /// <returns>The box.</returns>
    internal static byte[] Infe(byte version, uint identifier, ushort protection, string type) =>
        FullBox("infe", version, 0, Number(version == 0x03 ? sizeof(uint) : sizeof(ushort), identifier), Number(sizeof(ushort), protection), Encoding.ASCII.GetBytes(type), [0]);

    /// <summary>Writes an item information box.</summary>
    /// <param name="version">The box version.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The box.</returns>
    internal static byte[] Iinf(byte version, params byte[][] entries) =>
        FullBox("iinf", version, 0, Number(version == 0 ? sizeof(ushort) : sizeof(uint), (ulong)entries.Length), Concat(entries));

    /// <summary>Writes an item property container.</summary>
    /// <param name="properties">The property boxes.</param>
    /// <returns>The box.</returns>
    internal static byte[] Ipco(params byte[][] properties) => Box("ipco", [.. properties]);

    /// <summary>Writes a spatial extents property.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The box.</returns>
    internal static byte[] Ispe(uint width, uint height) => FullBox("ispe", 0, 0, Number(sizeof(uint), width, height));

    /// <summary>Writes an item property association table.</summary>
    /// <param name="version">The version.</param>
    /// <param name="wide">Whether indices use two bytes.</param>
    /// <param name="entries">The item identifier and property indices of each entry.</param>
    /// <returns>The box.</returns>
    internal static byte[] Ipma(byte version, bool wide, params (uint Item, ushort[] Indices)[] entries)
    {
        List<byte> payload = [];
        payload.AddRange(Number(sizeof(uint), (ulong)entries.Length));
        foreach (var (item, indices) in entries)
        {
            payload.AddRange(Number(version == 0 ? sizeof(ushort) : sizeof(uint), item));
            payload.Add((byte)indices.Length);
            foreach (var index in indices)
            {
                payload.AddRange(Number(wide ? sizeof(ushort) : sizeof(byte), index));
            }
        }

        return FullBox("ipma", version, wide ? 1U : 0U, [.. payload]);
    }

    /// <summary>Writes an item location builder.</summary>
    /// <param name="version">The table version.</param>
    /// <param name="widths">The offset, length, base offset and index widths.</param>
    /// <param name="items">The item locations.</param>
    /// <returns>A builder that takes the media data payload offset.</returns>
    internal static Func<int, byte[]> Iloc(byte version, (int Offset, int Length, int Base, int Index) widths, params IlocItem[] items) => mediaStart =>
    {
        List<byte> payload = [];
        payload.Add((byte)((widths.Offset << 4) | widths.Length));
        payload.Add((byte)((widths.Base << 4) | widths.Index));
        payload.AddRange(Number(version < 0x02 ? sizeof(ushort) : sizeof(uint), (ulong)items.Length));
        foreach (var item in items)
        {
            payload.AddRange(Number(version < 0x02 ? sizeof(ushort) : sizeof(uint), item.Identifier));
            if (version != 0)
            {
                payload.AddRange(Number(sizeof(ushort), item.Method));
            }

            payload.AddRange(Number(sizeof(ushort), item.Reference));
            payload.AddRange(Number(widths.Base, item.BaseOffset));
            payload.AddRange(Number(sizeof(ushort), (ulong)item.Extents.Length));
            foreach (var (offset, length) in item.Extents)
            {
                payload.AddRange(Number(widths.Index, 0));
                payload.AddRange(Number(widths.Offset, item.Method == 0 && item.Reference == 0 && item.BaseOffset == 0 ? (ulong)mediaStart + offset : offset));
                payload.AddRange(Number(widths.Length, length));
            }
        }

        return FullBox("iloc", version, 0, [.. payload]);
    };

    /// <summary>Writes an item reference box with the given references.</summary>
    /// <param name="version">The box version.</param>
    /// <param name="references">The reference boxes.</param>
    /// <returns>The box.</returns>
    internal static byte[] Iref(byte version, params byte[][] references) => FullBox("iref", version, 0, Concat(references));

    /// <summary>Writes a single reference list.</summary>
    /// <param name="type">The reference type.</param>
    /// <param name="version">The enclosing table version.</param>
    /// <param name="owner">The referencing item.</param>
    /// <param name="targets">The referenced items.</param>
    /// <returns>The reference box.</returns>
    internal static byte[] Reference(string type, byte version, uint owner, params uint[] targets)
    {
        var width = version == 0 ? sizeof(ushort) : sizeof(uint);
        return Box(type, Number(width, owner), Number(sizeof(ushort), (ulong)targets.Length), Number(width, [.. targets.Select(static target => (ulong)target)]));
    }

    /// <summary>Writes a grid descriptor.</summary>
    /// <param name="rows">The row count.</param>
    /// <param name="columns">The column count.</param>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <returns>The descriptor bytes.</returns>
    internal static byte[] GridDescriptor(int rows, int columns, int width, int height) =>
        [0, 0, (byte)(rows - 1), (byte)(columns - 1), (byte)(width >> HeaderLength), (byte)width, (byte)(height >> HeaderLength), (byte)height];

    /// <summary>Replaces a part.</summary>
    /// <param name="part">The part.</param>
    /// <param name="value">The bytes, or null to leave the part out.</param>
    internal void Set(Part part, byte[]? value) => _parts[part] = value;

    /// <summary>Replaces the item location builder.</summary>
    /// <param name="builder">The builder, or null to leave the box out.</param>
    internal void SetLocation(Func<int, byte[]>? builder) => _itemLocation = builder;

    /// <summary>Writes the file.</summary>
    /// <returns>The encoded bytes.</returns>
    internal byte[] Build()
    {
        var mediaLength = _parts[Part.MediaData]!.Length;
        return Assemble(Assemble(0).Length - mediaLength);
    }

    /// <summary>Adds an optional box.</summary>
    /// <param name="boxes">The list.</param>
    /// <param name="box">The box, or null.</param>
    private static void AddIfPresent(List<byte[]> boxes, byte[]? box)
    {
        if (box is not null)
        {
            boxes.Add(box);
        }
    }

    /// <summary>Joins byte arrays.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The concatenated bytes.</returns>
    private static byte[] Concat(byte[][] parts)
    {
        List<byte> bytes = [];
        foreach (var part in parts)
        {
            bytes.AddRange(part);
        }

        return [.. bytes];
    }

    /// <summary>Joins the boxes for a media data payload offset.</summary>
    /// <param name="mediaStart">The offset of the media data payload.</param>
    /// <returns>The file bytes.</returns>
    private byte[] Assemble(int mediaStart)
    {
        List<byte[]> children = [];
        AddIfPresent(children, _parts[Part.PrimaryItem]);
        AddIfPresent(children, _parts.GetValueOrDefault(Part.ItemInformation));
        if (_itemLocation is not null)
        {
            children.Add(_itemLocation(mediaStart));
        }

        AddIfPresent(children, _parts.GetValueOrDefault(Part.ItemReference));
        if (!OmitProperties)
        {
            List<byte[]> properties = [];
            AddIfPresent(properties, _parts.GetValueOrDefault(Part.PropertyContainer));
            AddIfPresent(properties, _parts.GetValueOrDefault(Part.PropertyAssociation));
            children.Add(Box("iprp", [.. properties]));
        }

        AddIfPresent(children, _parts.GetValueOrDefault(Part.ItemData));
        var file = new List<byte>(_parts[Part.FileType]!);
        if (!OmitMetadata)
        {
            file.AddRange(FullBox("meta", 0, 0, [.. children]));
        }

        file.AddRange(Box("mdat", _parts[Part.MediaData]!));
        return [.. file];
    }

    /// <summary>One item location entry.</summary>
    /// <param name="Identifier">The item identifier.</param>
    /// <param name="Method">The construction method.</param>
    /// <param name="Reference">The data reference index.</param>
    /// <param name="BaseOffset">The base offset.</param>
    /// <param name="Extents">The offset and length of each extent, relative to the media data payload for method zero.</param>
    internal readonly record struct IlocItem(uint Identifier, ushort Method, ushort Reference, ulong BaseOffset, (ulong Offset, ulong Length)[] Extents);
}
