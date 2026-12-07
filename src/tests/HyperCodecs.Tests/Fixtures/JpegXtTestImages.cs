// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.TestImages;

/// <summary>Builds fixed JPEG XT fixtures with pixel values derived directly from the coding syntax.</summary>
internal static class JpegXtTestImages
{
    /// <summary>The JPEG start-of-image marker length.</summary>
    internal const int StartMarkerBytes = sizeof(ushort);

    /// <summary>The colour value of the base JPEG DC coefficient zero.</summary>
    internal const byte Gray = 128;

    /// <summary>The opacity value of the grayscale JPEG DC coefficient -512.</summary>
    internal const byte Opacity = 64;

    /// <summary>The side of the square test fixture, exercising a scalar tail after SIMD.</summary>
    internal const ushort Side = 9;

    /// <summary>The number of four-channel samples in a test fixture.</summary>
    internal const int SampleCount = Side * Side * ImageSize.PixelBytes;

    /// <summary>The byte offset of a box type from the start of its APP11 marker.</summary>
    private const int TypeOffset = sizeof(uint) + sizeof(ushort) + sizeof(ushort) + sizeof(uint) + sizeof(uint);

    /// <summary>The byte offset of the APP11 box payload.</summary>
    private const int PayloadOffset = TypeOffset + sizeof(uint);

    /// <summary>Creates a JPEG XT file with straight eight-bit alpha.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The encoded test image.</returns>
    internal static byte[] Alpha(ushort side, CancellationToken cancellationToken) => Alpha(side, 0x10, 0, 0, 0, cancellationToken);

    /// <summary>Creates a JPEG XT file with two out-of-order alpha packets.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="mode">The high-nibble composition selector.</param>
    /// <param name="red">The matte red byte.</param>
    /// <param name="green">The matte green byte.</param>
    /// <param name="blue">The matte blue byte.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The encoded test image.</returns>
    internal static byte[] Alpha(ushort side, byte mode, byte red, byte green, byte blue, CancellationToken cancellationToken)
    {
        const int SecondPacket = 2;
        var baseImage = GrayJpeg(side, dark: false, cancellationToken);
        var alpha = GrayJpeg(side, dark: true, cancellationToken);
        var specification = Box("AMUL"u8, [mode, 0, 0, red, 0, green, 0, blue, 0, 0]);
        var first = Packet("ALFA"u8, alpha.AsSpan(0, 1), alpha.Length, 1);
        var second = Packet("ALFA"u8, alpha.AsSpan(1), alpha.Length, SecondPacket);
        return Insert(baseImage, [Packet("ASPC"u8, specification), second, first]);
    }

    /// <summary>Creates an eight-bit JPEG XT Profile D file with a half-float output lookup.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The encoded test image.</returns>
    internal static byte[] Hdr(ushort side, CancellationToken cancellationToken)
    {
        const int Levels = byte.MaxValue + 1;
        const byte RangeBits = 8;
        const float Scale = 32;
        var lookup = new byte[1 + (Levels * sizeof(ushort))];
        lookup[0] = RangeBits;
        for (var index = 0; index < Levels; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bits = BitConverter.HalfToUInt16Bits((Half)(index / Scale));
            BinaryPrimitives.WriteUInt16BigEndian(lookup.AsSpan(1 + (index * sizeof(ushort))), bits);
        }

        byte[] specification = [.. Box("LPTS"u8, [0, 0]), .. Box("OCON"u8, [0x86, 0, 0])];
        return Insert(
            GrayJpeg(side, dark: false, cancellationToken),
            [Packet("ftyp"u8, "jpxt\0\0\0\0xrrf"u8), Packet("SPEC"u8, specification), Packet("TONE"u8, lookup)]);
    }

    /// <summary>Creates a constant grayscale baseline JPEG without using a codec package.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="dark">Whether the DC coefficient is -512 rather than zero.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The encoded baseline image.</returns>
    internal static byte[] GrayJpeg(ushort side, bool dark, CancellationToken cancellationToken)
    {
        const int BlockSide = 8;
        const int BlockSamples = BlockSide * BlockSide;
        const int FramePrecision = 8;
        const int CategoryTen = 10;
        const int ByteBits = 8;
        const int DctBlockBits = 3;
        const int HuffmanDepths = 16;
        const byte DcCodes = 2;
        var bytes = new List<byte> { 0xFF, 0xD8, 0xFF, 0xDB, 0, 0x43, 0 };
        for (var index = 0; index < BlockSamples; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytes.Add(1);
        }

        bytes.AddRange([0xFF, 0xC0, 0, 0x0B, FramePrecision, (byte)(side >> ByteBits), unchecked((byte)side),
            (byte)(side >> ByteBits), unchecked((byte)side), 1, 1, 0x11, 0]);
        bytes.AddRange([0xFF, 0xC4, 0, 0x27, 0]);
        Span<byte> counts = stackalloc byte[HuffmanDepths];
        counts.Clear();
        counts[1] = DcCodes;
        bytes.AddRange(counts);
        bytes.AddRange([0, CategoryTen, 0x10]);
        counts[0] = 1;
        counts[1] = 0;
        bytes.AddRange(counts);
        bytes.AddRange([0, 0xFF, 0xDA, 0, 0x08, 1, 1, 0, 0, 0x3F, 0]);
        var blocks = (side + BlockSide - 1) / BlockSide;
        var bits = (blocks * blocks * DctBlockBits) + (dark ? CategoryTen : 0);
        var entropy = new byte[(bits + ByteBits - 1) / ByteBits];
        if (dark)
        {
            // DC code 01, signed category-10 sample 0111111111, and AC end-of-block code 0.
            entropy[0] = 0x5F;
            entropy[1] = 0xF0;
        }

        var padding = (ByteBits - (bits % ByteBits)) % ByteBits;
        entropy[^1] |= (byte)((1 << padding) - 1);
        bytes.AddRange(entropy);
        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }

    /// <summary>Wraps a complete box payload in a single APP11 packet.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The box payload.</param>
    /// <returns>The complete JPEG marker segment.</returns>
    internal static byte[] Packet(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload) => Packet(type, payload, payload.Length, 1);

    /// <summary>Wraps one packet of a potentially fragmented box.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The fragment payload.</param>
    /// <param name="boxPayloadBytes">The full payload size of the box.</param>
    /// <param name="sequence">The fragment sequence number.</param>
    /// <returns>The complete JPEG marker segment.</returns>
    internal static byte[] Packet(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload, int boxPayloadBytes, uint sequence)
    {
        const int SequenceOffset = sizeof(uint) + sizeof(ushort) + sizeof(ushort);
        const int LengthOffset = SequenceOffset + sizeof(uint);
        const int BoxHeader = sizeof(uint) + sizeof(uint);
        var marker = new byte[PayloadOffset + payload.Length];
        marker[0] = 0xFF;
        marker[1] = 0xEB;
        BinaryPrimitives.WriteUInt16BigEndian(marker.AsSpan(sizeof(ushort)), (ushort)(marker.Length - sizeof(ushort)));
        "JP\0\u0001"u8.CopyTo(marker.AsSpan(sizeof(uint)));
        BinaryPrimitives.WriteUInt32BigEndian(marker.AsSpan(SequenceOffset), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(marker.AsSpan(LengthOffset), (uint)(BoxHeader + boxPayloadBytes));
        type.CopyTo(marker.AsSpan(TypeOffset));
        payload.CopyTo(marker.AsSpan(PayloadOffset));
        return marker;
    }

    /// <summary>Inserts application markers after SOI.</summary>
    /// <param name="jpeg">The base JPEG.</param>
    /// <param name="markers">The ordered APP11 packets.</param>
    /// <returns>The combined codestream.</returns>
    internal static byte[] Insert(byte[] jpeg, ReadOnlySpan<byte[]> markers)
    {
        var bytes = new List<byte>(jpeg.Length);
        bytes.AddRange(jpeg.AsSpan(0, StartMarkerBytes));
        foreach (var marker in markers)
        {
            bytes.AddRange(marker);
        }

        bytes.AddRange(jpeg.AsSpan(StartMarkerBytes));
        return [.. bytes];
    }

    /// <summary>Builds a nested box with its length and type fields.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The content of the nested box.</param>
    /// <returns>The serialized box.</returns>
    private static byte[] Box(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        const int HeaderBytes = sizeof(uint) + sizeof(uint);
        var box = new byte[HeaderBytes + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        type.CopyTo(box.AsSpan(sizeof(uint)));
        payload.CopyTo(box.AsSpan(HeaderBytes));
        return box;
    }
}
