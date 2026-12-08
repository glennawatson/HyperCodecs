// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXl;

namespace HyperCodecs.Tests;

/// <summary>Builds JPEG XL container boxes around a small codestream made by the library's own encoder.</summary>
internal static class JpegXlTestBoxes
{
    /// <summary>The side of the square image in the codestream.</summary>
    internal const int Side = 2;

    /// <summary>The index of the last partial codestream box.</summary>
    internal const uint FinalPart = 0x80000000;

    /// <summary>The number of bytes in a regular box header.</summary>
    private const int HeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>Gets the signature box of a JPEG XL file.</summary>
    internal static ReadOnlySpan<byte> Signature => [0, 0, 0, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    /// <summary>Encodes a small image to a bare codestream.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    internal static byte[] Codestream(CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        var writer = new ArrayBufferWriter<byte>();
        JpegXlEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Gets the first bytes of a codestream whose signature is wrong.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] BadSignature() => [0xFF, 0x0B, 0, 0, 0, 0, 0, 0];

    /// <summary>Gets the first bytes of a codestream whose width, taken from the aspect ratio, is too large for an image.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] WideHeader()
    {
        const uint CodestreamSignature = 0x0AFF;
        const int SignatureBits = 16;
        const uint LargestHeight = 0x3FFFFFFF;
        const int LargestHeightBits = 30;
        const uint TwoToOne = 7;
        const int RatioBits = 3;
        var bits = new JpegXlTestBits();
        bits.Write(CodestreamSignature, SignatureBits);
        bits.Write(0, 1);
        bits.Write(0x03, 0x02);
        bits.Write(LargestHeight, LargestHeightBits);
        bits.Write(TwoToOne, RatioBits);
        bits.Align();
        return bits.ToArray();
    }

    /// <summary>Writes a box with a regular header.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The box.</returns>
    internal static byte[] Box(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var box = new byte[HeaderBytes + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        type.CopyTo(box.AsSpan(sizeof(uint)));
        payload.CopyTo(box.AsSpan(HeaderBytes));
        return box;
    }

    /// <summary>Writes a box whose length field is replaced.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="length">The length field to write.</param>
    /// <returns>The box.</returns>
    internal static byte[] BoxWithLength(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload, uint length)
    {
        var box = Box(type, payload);
        BinaryPrimitives.WriteUInt32BigEndian(box, length);
        return box;
    }

    /// <summary>Writes a box that uses the eight-byte extended length.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The box.</returns>
    internal static byte[] ExtendedBox(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var box = new byte[HeaderBytes + sizeof(ulong) + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, 1);
        type.CopyTo(box.AsSpan(sizeof(uint)));
        BinaryPrimitives.WriteUInt64BigEndian(box.AsSpan(HeaderBytes), (ulong)box.Length);
        payload.CopyTo(box.AsSpan(HeaderBytes + sizeof(ulong)));
        return box;
    }

    /// <summary>Writes a partial codestream box.</summary>
    /// <param name="index">The part index, with the high bit set on the last part.</param>
    /// <param name="payload">The codestream bytes of this part.</param>
    /// <returns>The box.</returns>
    internal static byte[] Part(uint index, ReadOnlySpan<byte> payload)
    {
        var content = new byte[sizeof(uint) + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(content, index);
        payload.CopyTo(content.AsSpan(sizeof(uint)));
        return Box("jxlp"u8, content);
    }

    /// <summary>Joins the signature and boxes into a file.</summary>
    /// <param name="boxes">The boxes after the signature.</param>
    /// <returns>The file.</returns>
    internal static byte[] File(params byte[][] boxes) => [.. Signature, .. boxes.SelectMany(static box => box)];

    /// <summary>Writes the file type box of a JPEG XL file.</summary>
    /// <returns>The box.</returns>
    internal static byte[] FileType() => Box("ftyp"u8, "jxl \0\0\0\0jxl "u8);
}
