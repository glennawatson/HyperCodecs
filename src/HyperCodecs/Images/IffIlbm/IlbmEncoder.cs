// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Writes uncompressed 24-plane ILBM with full eight-bit RGB and an optional one-bit alpha mask.</summary>
internal static class IlbmEncoder
{
    /// <summary>The bits written for the red, green and blue components.</summary>
    internal const int ColorPlanes = (ImageSize.PixelBytes - 1) * IlbmHeader.BitsPerByte;

    /// <summary>The byte length of an IFF chunk identifier and length.</summary>
    private const int ChunkHeaderBytes = sizeof(ulong);

    /// <summary>The first byte of the BMHD payload.</summary>
    private const int BitmapHeaderOffset = ChunkHeaderBytes + sizeof(uint) + ChunkHeaderBytes;

    /// <summary>The first byte of the BODY chunk header.</summary>
    private const int BodyOffset = BitmapHeaderOffset + IlbmHeader.HeaderSize;

    /// <summary>The combined FORM, BMHD and BODY header size.</summary>
    private const int PrefixBytes = BodyOffset + ChunkHeaderBytes;

    /// <summary>Appends a deep ILBM. Alpha below 128 becomes transparent; all other alpha becomes opaque.</summary>
    /// <param name="pixels">The exact packed, top-down, straight-alpha RGBA8 image.</param>
    /// <param name="size">The positive image dimensions, up to 65,535 pixels per axis.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels encoding, possibly leaving a partial FORM in the writer.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)ushort.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, (int)ushort.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();

        var mask = IlbmEncodeRows.HasTransparency(pixels, cancellationToken) ? IlbmMask.Plane : IlbmMask.None;
        var header = new IlbmHeader(size, ColorPlanes, mask, IlbmHeader.Uncompressed, 0);
        var rowBytes = header.PlaneBytes * header.StoredPlanes;
        cancellationToken.ThrowIfCancellationRequested();
        WritePrefix(destination, header, checked(rowBytes * size.Height));
        WriteRows(pixels, destination, header, rowBytes, cancellationToken);
    }

    /// <summary>Writes the enclosing IFF chunk and image metadata before the raster.</summary>
    /// <param name="destination">The IFF output.</param>
    /// <param name="header">The chosen bitmap layout.</param>
    /// <param name="bodyBytes">The byte size of all the word-padded rows.</param>
    private static void WritePrefix(IBufferWriter<byte> destination, IlbmHeader header, int bodyBytes)
    {
        var prefix = destination.GetSpan(PrefixBytes)[..PrefixBytes];
        "FORM"u8.CopyTo(prefix);
        BinaryPrimitives.WriteInt32BigEndian(prefix[sizeof(uint)..], checked(PrefixBytes - ChunkHeaderBytes + bodyBytes));
        "ILBM"u8.CopyTo(prefix[ChunkHeaderBytes..]);
        "BMHD"u8.CopyTo(prefix[(ChunkHeaderBytes + sizeof(uint))..]);
        BinaryPrimitives.WriteInt32BigEndian(prefix[(BitmapHeaderOffset - sizeof(uint))..], IlbmHeader.HeaderSize);
        header.Write(prefix[BitmapHeaderOffset..BodyOffset]);
        "BODY"u8.CopyTo(prefix[BodyOffset..]);
        BinaryPrimitives.WriteInt32BigEndian(prefix[(BodyOffset + sizeof(uint))..], bodyBytes);
        destination.Advance(PrefixBytes);
    }

    /// <summary>Appends one interleaved group of color and mask planes per image row.</summary>
    /// <param name="pixels">The source RGBA raster.</param>
    /// <param name="destination">The IFF output.</param>
    /// <param name="header">The chosen bitmap layout.</param>
    /// <param name="rowBytes">The length of each group of planes.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteRows(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, IlbmHeader header, int rowBytes, CancellationToken cancellationToken)
    {
        var pixelStride = header.Size.Width * ImageSize.PixelBytes;
        var vectorize = IlbmEncodeRows.CanVectorize;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IlbmEncodeRows.Write(pixels[..pixelStride], destination.GetSpan(rowBytes)[..rowBytes], header, vectorize, cancellationToken);
            destination.Advance(rowBytes);
            pixels = pixels[pixelStride..];
        }
    }
}
