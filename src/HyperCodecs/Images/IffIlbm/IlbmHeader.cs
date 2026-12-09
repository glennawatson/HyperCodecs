// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>The raster fields from the ILBM bitmap header.</summary>
/// <param name="Size">The dimensions before any pixel aspect correction.</param>
/// <param name="ColorPlanes">The count of planes exclusive of the mask.</param>
/// <param name="Mask">The transparency technique.</param>
/// <param name="Compression">The compression identifier.</param>
/// <param name="TransparentIndex">The source value used for transparency.</param>
internal readonly record struct IlbmHeader(ImageSize Size, int ColorPlanes, IlbmMask Mask, byte Compression, ushort TransparentIndex)
{
    /// <summary>The compression identifier for uncompressed plane rows.</summary>
    internal const byte Uncompressed = 0;

    /// <summary>The compression identifier for independently packed plane rows.</summary>
    internal const byte ByteRun1 = 1;

    /// <summary>The number of bits in a plane byte.</summary>
    internal const int BitsPerByte = 8;

    /// <summary>The fixed BMHD payload size in bytes.</summary>
    internal const int HeaderSize = 20;

    /// <summary>The byte offset of the color plane count.</summary>
    private const int ColorPlaneOffset = 8;

    /// <summary>The byte offset of the masking technique.</summary>
    private const int MaskOffset = 9;

    /// <summary>The byte offset of the BODY compression identifier.</summary>
    private const int CompressionOffset = 10;

    /// <summary>The byte offset of the transparent pixel value.</summary>
    private const int TransparentIndexOffset = 12;

    /// <summary>The byte offset of the pixel width aspect component.</summary>
    private const int AspectOffset = 14;

    /// <summary>The byte offset of the signed page width.</summary>
    private const int PageSizeOffset = 16;

    /// <summary>The storage alignment of a plane row, in bits.</summary>
    private const int BitsPerWord = BitsPerByte * sizeof(ushort);

    /// <summary>Gets the width of a plane in bytes including word alignment.</summary>
    internal int PlaneBytes => ((Size.Width + BitsPerWord - 1) / BitsPerWord) * sizeof(ushort);

    /// <summary>Gets the count of color and mask planes together.</summary>
    internal int StoredPlanes => ColorPlanes + (Mask == IlbmMask.Plane ? 1 : 0);

    /// <summary>Reads the raster fields without decoding the body.</summary>
    /// <param name="chunk">The BMHD payload.</param>
    /// <returns>The raster layout.</returns>
    /// <exception cref="InvalidDataException">The header has an invalid length or the image is too large for a span.</exception>
    internal static IlbmHeader Read(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length != HeaderSize)
        {
            throw new InvalidDataException("The ILBM bitmap header has the wrong size.");
        }

        var size = new ImageSize(BinaryPrimitives.ReadUInt16BigEndian(chunk), BinaryPrimitives.ReadUInt16BigEndian(chunk[sizeof(ushort)..]));
        _ = size.RedGreenBlueAlphaByteCount;
        return new(
            size,
            chunk[ColorPlaneOffset],
            (IlbmMask)chunk[MaskOffset],
            chunk[CompressionOffset],
            BinaryPrimitives.ReadUInt16BigEndian(chunk[TransparentIndexOffset..]));
    }

    /// <summary>Writes a bitmap header with a square pixel aspect and origin at the upper left.</summary>
    /// <param name="chunk">Exactly one BMHD payload.</param>
    internal void Write(Span<byte> chunk)
    {
        chunk.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(chunk, (ushort)Size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(chunk[sizeof(ushort)..], (ushort)Size.Height);
        chunk[ColorPlaneOffset] = (byte)ColorPlanes;
        chunk[MaskOffset] = (byte)Mask;
        chunk[CompressionOffset] = Compression;
        BinaryPrimitives.WriteUInt16BigEndian(chunk[TransparentIndexOffset..], TransparentIndex);
        chunk[AspectOffset] = 1;
        chunk[AspectOffset + 1] = 1;
        BinaryPrimitives.WriteInt16BigEndian(chunk[PageSizeOffset..], (short)Math.Min(Size.Width, short.MaxValue));
        BinaryPrimitives.WriteInt16BigEndian(chunk[(PageSizeOffset + sizeof(short))..], (short)Math.Min(Size.Height, short.MaxValue));
    }
}
