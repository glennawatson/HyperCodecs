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

    /// <summary>The colour value of the base JPEG average coefficient zero.</summary>
    internal const byte Gray = 128;

    /// <summary>The opacity value of the grayscale JPEG average coefficient -512.</summary>
    internal const byte Opacity = 64;

    /// <summary>The side of the square test fixture, exercising a scalar tail after SIMD.</summary>
    internal const ushort Side = 9;

    /// <summary>The average coefficient that decodes to opacity 64.</summary>
    internal const int DarkAverage = -512;

    /// <summary>The number of four-channel samples in a test fixture.</summary>
    internal const int SampleCount = Side * Side * ImageSize.PixelBytes;

    /// <summary>The Huffman code of the category-ten average symbol.</summary>
    private const int AverageCode = 1;

    /// <summary>The number of bits of the 13-bit first block that spill into the second byte.</summary>
    private const int TrailingBits = 5;

    /// <summary>The mask of the ten bits of a category-ten sample.</summary>
    private const int CategoryMask = 0x3FF;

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
    internal static byte[] HighDynamicRange(ushort side, CancellationToken cancellationToken)
    {
        byte[] specification = [.. Box("LPTS"u8, [0, 0]), .. Box("OCON"u8, [0x86, 0, 0])];
        return Insert(
            GrayJpeg(side, dark: false, cancellationToken),
            [Packet("ftyp"u8, "jpxt\0\0\0\0xrrf"u8), Packet("SPEC"u8, specification), Packet("TONE"u8, ToneTable(0, cancellationToken))]);
    }

    /// <summary>Creates a 256-entry, 16-bit TONE box payload that divides each index by 32.</summary>
    /// <param name="destination">The table destination index from zero to fifteen.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The TONE payload.</returns>
    internal static byte[] ToneTable(int destination, CancellationToken cancellationToken)
    {
        const int Levels = byte.MaxValue + 1;
        const byte RangeBits = 8;
        const float Scale = 32;
        const int DestinationShift = 4;
        var lookup = new byte[1 + (Levels * sizeof(ushort))];
        lookup[0] = (byte)((destination << DestinationShift) | RangeBits);
        for (var index = 0; index < Levels; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bits = BitConverter.HalfToUInt16Bits((Half)(index / Scale));
            BinaryPrimitives.WriteUInt16BigEndian(lookup.AsSpan(1 + (index * sizeof(ushort))), bits);
        }

        return lookup;
    }

    /// <summary>Switches a baseline frame to the extended sequential process with another sample precision.</summary>
    /// <param name="jpeg">The grayscale baseline JPEG, changed in place.</param>
    /// <param name="precision">The precision to declare.</param>
    /// <returns>The same array.</returns>
    internal static byte[] WithExtendedPrecision(byte[] jpeg, byte precision)
    {
        const int PrecisionAfterMarker = 4;
        const byte ExtendedSequential = 0xC1;
        var frame = jpeg.AsSpan().IndexOf<byte>([0xFF, 0xC0]);
        jpeg[frame + 1] = ExtendedSequential;
        jpeg[frame + PrecisionAfterMarker] = precision;
        return jpeg;
    }

    /// <summary>Creates a baseline JPEG header that declares four components.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream, whose scan data is not decodable.</returns>
    internal static byte[] FourComponents(ushort side, CancellationToken cancellationToken)
    {
        const int FrameDimensions = 5;
        const int GrayFrameLength = 0x0B;
        const int ComponentCount = 4;
        const byte FourComponentFrameLength = 0x14;
        var gray = GrayJpeg(side, dark: false, cancellationToken);
        var frame = gray.AsSpan().IndexOf<byte>([0xFF, 0xC0]);
        var bytes = new List<byte>(gray.Length);
        bytes.AddRange(gray.AsSpan(0, frame));
        bytes.AddRange([0xFF, 0xC0, 0, FourComponentFrameLength]);
        bytes.AddRange(gray.AsSpan(frame + sizeof(uint), FrameDimensions));
        bytes.Add(ComponentCount);
        for (byte component = 1; component <= ComponentCount; component++)
        {
            bytes.AddRange([component, 0x11, 0]);
        }

        bytes.AddRange(gray.AsSpan(frame + sizeof(ushort) + GrayFrameLength));
        return [.. bytes];
    }

    /// <summary>Creates an Adobe APP14 segment.</summary>
    /// <param name="transform">The colour transform code.</param>
    /// <returns>The marker segment.</returns>
    internal static byte[] Adobe(byte transform)
    {
        const int Length = 14;
        return [0xFF, 0xEE, 0, Length, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 0x64, 0, 0, 0, 0, transform];
    }

    /// <summary>Creates a constant grayscale baseline JPEG without using a codec package.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="dark">Whether the average coefficient is -512 rather than zero.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The encoded baseline image.</returns>
    internal static byte[] GrayJpeg(ushort side, bool dark, CancellationToken cancellationToken) => GrayJpeg(side, dark ? DarkAverage : 0, cancellationToken);

    /// <summary>Creates a constant grayscale baseline JPEG whose first block carries one category-ten average coefficient.</summary>
    /// <param name="side">The square frame dimension.</param>
    /// <param name="average">The average coefficient: zero, or a value from 512 to 1023 in magnitude.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The encoded baseline image.</returns>
    internal static byte[] GrayJpeg(ushort side, int average, CancellationToken cancellationToken)
    {
        const int BlockSide = 8;
        const int BlockSamples = BlockSide * BlockSide;
        const int FramePrecision = 8;
        const int CategoryTen = 10;
        const int ByteBits = 8;
        const int DiscreteCosineTransformBlockBits = 3;
        const int HuffmanDepths = 16;
        const byte AverageCodes = 2;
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
        counts[1] = AverageCodes;
        bytes.AddRange(counts);
        bytes.AddRange([0, CategoryTen, 0x10]);
        counts[0] = 1;
        counts[1] = 0;
        bytes.AddRange(counts);
        bytes.AddRange([0, 0xFF, 0xDA, 0, 0x08, 1, 1, 0, 0, 0x3F, 0]);
        var blocks = (side + BlockSide - 1) / BlockSide;
        var bits = (blocks * blocks * DiscreteCosineTransformBlockBits) + (average != 0 ? CategoryTen : 0);
        var entropy = new byte[(bits + ByteBits - 1) / ByteBits];
        if (average != 0)
        {
            // Average code 01, the category-10 sample (negative values are one's complement), and detail end-of-block code 0.
            var sample = average > 0 ? average : (average - 1) & CategoryMask;
            var packed = (AverageCode << (CategoryTen + 1)) | (sample << 1);
            entropy[0] = (byte)(packed >> TrailingBits);
            entropy[1] = (byte)((packed & ((1 << TrailingBits) - 1)) << (ByteBits - TrailingBits));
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
    internal static byte[] Packet(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload, int boxPayloadBytes, uint sequence) =>
        Packet(type, payload, boxPayloadBytes, sequence, 1);

    /// <summary>Wraps one packet of a potentially fragmented box with an explicit instance number.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The fragment payload.</param>
    /// <param name="boxPayloadBytes">The full payload size of the box.</param>
    /// <param name="sequence">The fragment sequence number.</param>
    /// <param name="instance">The box instance number.</param>
    /// <returns>The complete JPEG marker segment.</returns>
    internal static byte[] Packet(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload, int boxPayloadBytes, uint sequence, ushort instance)
    {
        const int SequenceOffset = sizeof(uint) + sizeof(ushort) + sizeof(ushort);
        const int LengthOffset = SequenceOffset + sizeof(uint);
        const int BoxHeader = sizeof(uint) + sizeof(uint);
        var marker = new byte[PayloadOffset + payload.Length];
        marker[0] = 0xFF;
        marker[1] = 0xEB;
        BinaryPrimitives.WriteUInt16BigEndian(marker.AsSpan(sizeof(ushort)), (ushort)(marker.Length - sizeof(ushort)));
        "JP"u8.CopyTo(marker.AsSpan(sizeof(uint)));
        BinaryPrimitives.WriteUInt16BigEndian(marker.AsSpan(sizeof(uint) + sizeof(ushort)), instance);
        BinaryPrimitives.WriteUInt32BigEndian(marker.AsSpan(SequenceOffset), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(marker.AsSpan(LengthOffset), (uint)(BoxHeader + boxPayloadBytes));
        type.CopyTo(marker.AsSpan(TypeOffset));
        payload.CopyTo(marker.AsSpan(PayloadOffset));
        return marker;
    }

    /// <summary>Wraps a payload in a box that uses the eight-byte extended length.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The content of the nested box.</param>
    /// <returns>The serialized box.</returns>
    internal static byte[] ExtendedBox(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        const int HeaderBytes = sizeof(uint) + sizeof(uint) + sizeof(ulong);
        var box = new byte[HeaderBytes + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, 1);
        type.CopyTo(box.AsSpan(sizeof(uint)));
        BinaryPrimitives.WriteUInt64BigEndian(box.AsSpan(sizeof(uint) + sizeof(uint)), (ulong)box.Length);
        payload.CopyTo(box.AsSpan(HeaderBytes));
        return box;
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
    internal static byte[] Box(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        const int HeaderBytes = sizeof(uint) + sizeof(uint);
        var box = new byte[HeaderBytes + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        type.CopyTo(box.AsSpan(sizeof(uint)));
        payload.CopyTo(box.AsSpan(HeaderBytes));
        return box;
    }
}
