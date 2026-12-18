// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Locates a standalone ILBM and the properties that apply to its BODY.</summary>
internal static class IlbmChunks
{
    /// <summary>The IFF chunk type and length fields in bytes.</summary>
    private const int ChunkHeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The FORM type, length and subtype in bytes.</summary>
    private const int FormHeaderBytes = ChunkHeaderBytes + sizeof(uint);

    /// <summary>The number of bytes in each RGB palette entry.</summary>
    private const int ColorComponents = 3;

    /// <summary>The BMHD chunk identifier.</summary>
    private const uint BitmapHeader = 0x424D4844;

    /// <summary>The CMAP chunk identifier.</summary>
    private const uint ColorMap = 0x434D4150;

    /// <summary>The CAMG chunk identifier.</summary>
    private const uint ViewMode = 0x43414D47;

    /// <summary>The BODY chunk identifier.</summary>
    private const uint Body = 0x424F4459;

    /// <summary>Identifies a FORM with the ILBM subtype.</summary>
    /// <param name="source">The first bytes of the file.</param>
    /// <returns>Whether the FORM is an ILBM.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= FormHeaderBytes
        && source[..sizeof(uint)].SequenceEqual("FORM"u8)
        && source[ChunkHeaderBytes..FormHeaderBytes].SequenceEqual("ILBM"u8);

    /// <summary>Reads the raster layout, honoring the last occurrence of each property before BODY.</summary>
    /// <param name="source">The encoded FORM.</param>
    /// <param name="cancellationToken">Cancels scanning the chunk headers.</param>
    /// <returns>The raster properties and payload ranges.</returns>
    /// <exception cref="InvalidDataException">The FORM or raster properties are incomplete or invalid.</exception>
    internal static IlbmLayout Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var form = GetForm(source);
        var layout = default(IlbmLayout);
        var offset = FormHeaderBytes;
        while (offset < form.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (type, payload, nextOffset) = ReadChunk(form, offset);
            if (type == Body)
            {
                return layout.Header.Size.Width > 0
                    ? layout with { Body = payload }
                    : throw new InvalidDataException("The ILBM BODY precedes the bitmap header.");
            }

            layout = ReadProperty(type, form[payload], payload, layout);
            offset = nextOffset;
        }

        throw new InvalidDataException("The ILBM does not contain a raster BODY.");
    }

    /// <summary>Applies properties that affect raster decoding and leaves other chunks alone.</summary>
    /// <param name="type">The chunk identifier.</param>
    /// <param name="data">The bytes in the chunk.</param>
    /// <param name="payload">The chunk's range in the FORM.</param>
    /// <param name="layout">The properties found so far.</param>
    /// <returns>The updated raster properties.</returns>
    /// <exception cref="InvalidDataException">The palette or screen-mode payload has the wrong length.</exception>
    private static IlbmLayout ReadProperty(uint type, ReadOnlySpan<byte> data, Range payload, in IlbmLayout layout) => type switch
    {
        BitmapHeader => layout with { Header = IlbmHeader.Read(data) },
        ColorMap when data.Length % ColorComponents == 0 => layout with { ColorMap = payload },
        ColorMap => throw new InvalidDataException("The ILBM color map contains an incomplete color."),
        ViewMode when data.Length == sizeof(uint) => layout with { ViewMode = BinaryPrimitives.ReadUInt32BigEndian(data) },
        ViewMode => throw new InvalidDataException("The ILBM display mode has the wrong size."),
        _ => layout,
    };

    /// <summary>Limits reads to the extent declared in the FORM.</summary>
    /// <param name="source">The encoded input.</param>
    /// <returns>The declared FORM bytes.</returns>
    /// <exception cref="InvalidDataException">The FORM length exceeds the available bytes or omits the subtype.</exception>
    private static ReadOnlySpan<byte> GetForm(ReadOnlySpan<byte> source)
    {
        var length = BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]);
        if (length < sizeof(uint) || length > source.Length - ChunkHeaderBytes)
        {
            throw new InvalidDataException("The ILBM FORM has an invalid length.");
        }

        return source[..(ChunkHeaderBytes + (int)length)];
    }

    /// <summary>Validates the payload and word-alignment padding against the containing FORM.</summary>
    /// <param name="form">The declared FORM bytes.</param>
    /// <param name="offset">The start of the chunk header.</param>
    /// <returns>The chunk locations and identifier.</returns>
    /// <exception cref="InvalidDataException">The chunk overruns the end of the FORM.</exception>
    private static IlbmChunk ReadChunk(ReadOnlySpan<byte> form, int offset)
    {
        var remainder = form[offset..];
        if (remainder.Length < ChunkHeaderBytes)
        {
            throw new InvalidDataException("Truncated ILBM chunk header.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(remainder[sizeof(uint)..]);
        var paddedLength = (ulong)length + (length & 1);
        if (paddedLength > (uint)(remainder.Length - ChunkHeaderBytes))
        {
            throw new InvalidDataException("The ILBM chunk extends beyond the FORM.");
        }

        var payloadOffset = offset + ChunkHeaderBytes;
        return new(BinaryPrimitives.ReadUInt32BigEndian(remainder), payloadOffset..(payloadOffset + (int)length), payloadOffset + (int)paddedLength);
    }

    /// <summary>A validated chunk location in the FORM.</summary>
    /// <param name="Type">The four-character chunk identifier.</param>
    /// <param name="Payload">The payload range, excluding its padding and header.</param>
    /// <param name="NextOffset">The offset after the chunk, including padding.</param>
    private readonly record struct IlbmChunk(uint Type, Range Payload, int NextOffset);
}
