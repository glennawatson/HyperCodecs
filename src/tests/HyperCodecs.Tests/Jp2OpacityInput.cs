// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds small JP2 channel-definition cases from the published grayscale and RGBA fixtures.</summary>
internal static class Jp2OpacityInput
{
    /// <summary>The offset of Typ within a CDEF description.</summary>
    internal const int TypeOffset = sizeof(ushort);

    /// <summary>The offset of Asoc within a CDEF description.</summary>
    internal const int AssociationOffset = sizeof(uint);

    /// <summary>The byte count of a CDEF description.</summary>
    internal const int DefinitionBytes = AssociationOffset + sizeof(ushort);

    /// <summary>The size of one SIZ component descriptor.</summary>
    private const int DescriptorBytes = 3;

    /// <summary>The location of Psot within its marker segment.</summary>
    private const int PartLengthOffset = sizeof(ushort) + sizeof(uint);

    /// <summary>The size of an IHDR payload.</summary>
    private const int ImageHeaderBytes = 14;

    /// <summary>The length of a box header without an extended length.</summary>
    private const int BoxHeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The channel type for straight opacity.</summary>
    private const ushort StraightOpacity = 1;

    /// <summary>The channel type for premultiplied opacity.</summary>
    private const ushort PremultipliedOpacity = 2;

    /// <summary>Locates the descriptions in the released JP2 fixture's CDEF box.</summary>
    /// <param name="source">The released JP2 fixture bytes.</param>
    /// <returns>The first description, immediately following the record count.</returns>
    /// <exception cref="InvalidDataException">The released fixture does not contain its expected box.</exception>
    internal static int FindFirstDefinition(ReadOnlySpan<byte> source)
    {
        var name = source.IndexOf("cdef"u8);
        return name >= 0 ? name + sizeof(uint) + sizeof(ushort) : throw new InvalidDataException("Missing fixture CDEF box.");
    }

    /// <summary>Finds the straight opacity definition in the released JP2 fixture.</summary>
    /// <param name="source">The original fixture.</param>
    /// <returns>The opacity description's byte offset.</returns>
    /// <exception cref="InvalidDataException">The JP2 fixture has no straight opacity description.</exception>
    internal static int FindOpacity(ReadOnlySpan<byte> source)
    {
        var first = FindFirstDefinition(source);
        var count = BinaryPrimitives.ReadUInt16BigEndian(source[(first - sizeof(ushort))..]);
        for (var index = 0; index < count; index++)
        {
            var description = first + (index * DefinitionBytes);
            if (BinaryPrimitives.ReadUInt16BigEndian(source[(description + TypeOffset)..]) == StraightOpacity)
            {
                return description;
            }
        }

        throw new InvalidDataException("Missing fixture opacity definition.");
    }

    /// <summary>Builds a grayscale JP2 with the opacity plane in the first component and all opacity samples at midpoint.</summary>
    /// <param name="source">The released codestream with one coded grayscale block.</param>
    /// <param name="empty">Whether to write an empty grayscale packet as well.</param>
    /// <param name="premultiplied">Whether to label stored colour as premultiplied.</param>
    /// <param name="token">Cancels reading the grayscale block.</param>
    /// <returns>The two-component JP2 file.</returns>
    internal static byte[] BuildGray(ReadOnlySpan<byte> source, bool empty, bool premultiplied, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var fixture = Jpeg2000SingleBlockFixture.Read(source, token);
        var codestream = AddEmptyFirstComponent(source, layout.Position, fixture, empty);
        var output = new ArrayBufferWriter<byte>(codestream.Length);
        output.Write(Jpeg2000Image.Jp2Signature);
        WriteBox(output, "ftyp"u8, [.. "jp2 "u8, 0, 0, 0, 0, .. "jp2 "u8]);
        WriteHeader(output, layout.Size, premultiplied);
        WriteBox(output, "jp2c"u8, codestream);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Appends a short JP2 box to the stream.</summary>
    /// <param name="output">The destination buffer.</param>
    /// <param name="name">A four-byte JP2 box type.</param>
    /// <param name="data">The payload without the box header.</param>
    internal static void WriteBox(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> name, ReadOnlySpan<byte> data)
    {
        var length = data.Length + BoxHeaderBytes;
        var box = output.GetSpan(length);
        BinaryPrimitives.WriteInt32BigEndian(box, length);
        name.CopyTo(box[sizeof(uint)..]);
        data.CopyTo(box[BoxHeaderBytes..]);
        output.Advance(length);
    }

    /// <summary>Adds an 8-bit component before the existing grayscale packet.</summary>
    /// <param name="source">The single-component source.</param>
    /// <param name="endOfSize">The first byte after SIZ.</param>
    /// <param name="fixture">The source markers and packet offsets.</param>
    /// <param name="empty">Whether to replace the grayscale codestream packet with an empty one.</param>
    /// <returns>The assembled two-component codestream.</returns>
    private static byte[] AddEmptyFirstComponent(ReadOnlySpan<byte> source, int endOfSize, in Jpeg2000SingleBlockFixtureBlock fixture, bool empty)
    {
        const byte Components = 2;
        const int SizeLength = sizeof(uint);
        var pixels = empty ? [] : source[fixture.PacketStart..^sizeof(ushort)];
        var start = fixture.PacketStart + DescriptorBytes;
        var data = new byte[start + 1 + Math.Max(1, pixels.Length) + sizeof(ushort)];
        source[..endOfSize].CopyTo(data);
        data[endOfSize - DescriptorBytes - 1] = Components;
        source.Slice(endOfSize - DescriptorBytes, DescriptorBytes).CopyTo(data.AsSpan(endOfSize));
        var size = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(SizeLength));
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(SizeLength), (ushort)(size + DescriptorBytes));
        source[endOfSize..fixture.PacketStart].CopyTo(data.AsSpan(endOfSize + DescriptorBytes));
        pixels.CopyTo(data.AsSpan(start + 1));
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        var tile = fixture.FirstTile + DescriptorBytes;
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(tile + PartLengthOffset), data.Length - tile - sizeof(ushort));
        return data;
    }

    /// <summary>Writes a JP2 Header box with enumerated grayscale and image-wide opacity.</summary>
    /// <param name="output">The JP2 writer.</param>
    /// <param name="size">The image dimensions from SIZ.</param>
    /// <param name="premultiplied">Whether to label the opacity as premultiplied.</param>
    private static void WriteHeader(ArrayBufferWriter<byte> output, ImageSize size, bool premultiplied)
    {
        var header = new ArrayBufferWriter<byte>();
        Span<byte> image = stackalloc byte[ImageHeaderBytes];
        image.Clear();
        BinaryPrimitives.WriteInt32BigEndian(image, size.Height);
        BinaryPrimitives.WriteInt32BigEndian(image[sizeof(uint)..], size.Width);
        WriteImageDescription(image[BoxHeaderBytes..]);
        WriteBox(header, "ihdr"u8, image);
        WriteBox(header, "colr"u8, [0x01, 0, 0, 0, 0, 0, 0x11]);
        Span<byte> definitions = stackalloc byte[sizeof(ushort) + DefinitionBytes + DefinitionBytes];
        definitions.Clear();
        const ushort Records = 2;
        BinaryPrimitives.WriteUInt16BigEndian(definitions, Records);
        BinaryPrimitives.WriteUInt16BigEndian(definitions[(sizeof(ushort) + TypeOffset)..], premultiplied ? PremultipliedOpacity : StraightOpacity);
        BinaryPrimitives.WriteUInt16BigEndian(definitions[(sizeof(ushort) + DefinitionBytes)..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(definitions[(sizeof(ushort) + DefinitionBytes + AssociationOffset)..], 1);
        WriteBox(header, "cdef"u8, definitions);
        WriteBox(output, "jp2h"u8, header.WrittenSpan);
    }

    /// <summary>Writes two components with unsigned eight-bit JPEG 2000 samples.</summary>
    /// <param name="description">The IHDR payload after its dimensions.</param>
    private static void WriteImageDescription(Span<byte> description) =>
        ((ReadOnlySpan<byte>)[0x00, 0x02, 0x07, 0x07]).CopyTo(description);
}
