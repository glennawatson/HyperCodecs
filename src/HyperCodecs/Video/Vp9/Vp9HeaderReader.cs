// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Vp9;

/// <summary>Reads the VP9 section 6.2 header of an eight-bit lossless keyframe or reference display.</summary>
internal static class Vp9HeaderReader
{
    /// <summary>Bits in the marker and frame context index.</summary>
    private const int PairBits = 2;

    /// <summary>The expected two-bit frame marker.</summary>
    private const uint FrameMarker = 2;

    /// <summary>The three-byte keyframe sync word.</summary>
    private const uint SyncCode = 0x49_83_42;

    /// <summary>The width in bits of the sync word.</summary>
    private const int SyncBits = 24;

    /// <summary>The width in bits of a coded dimension.</summary>
    private const int DimensionBits = 16;

    /// <summary>The width of an eight-bit literal.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of a loop filter delta magnitude.</summary>
    private const int LoopDeltaBits = 6;

    /// <summary>The width of a quantizer delta magnitude.</summary>
    private const int QuantizerDeltaBits = 4;

    /// <summary>The width of the color space field and loop filter sharpness.</summary>
    private const int SmallFieldBits = 3;

    /// <summary>The color space reserved for planar RGB signaling.</summary>
    private const uint RedGreenBlueColorSpace = 7;

    /// <summary>The wire code for profile 1, which transmits the low profile bit first.</summary>
    private const uint ProfileOne = 2;

    /// <summary>The number of optional reference and mode filter deltas.</summary>
    private const int FilterDeltas = 6;

    /// <summary>The size of a superblock in pixels.</summary>
    private const int SuperblockSize = 64;

    /// <summary>The minimum tile width in superblocks when multiple tile columns are present.</summary>
    private const int MinimumTileWidth = 4;

    /// <summary>The maximum tile width in superblocks.</summary>
    private const int MaximumTileWidth = 64;

    /// <summary>Validates the frame header and partition lengths before slicing the packet.</summary>
    /// <param name="frame">One bounded VP9 frame.</param>
    /// <returns>The fields that determine how to display or reconstruct the frame.</returns>
    /// <exception cref="InvalidDataException">The VP9 frame marker is missing.</exception>
    /// <exception cref="NotSupportedException">The profile is not supported.</exception>
    internal static Vp9FrameHeader Read(ReadOnlySpan<byte> frame)
    {
        var bits = new MostSignificantBitReader(frame);
        if (bits.Read(PairBits) != FrameMarker)
        {
            throw new InvalidDataException("The VP9 frame marker is missing.");
        }

        var profile = bits.Read(PairBits);
        if (profile is not (0 or ProfileOne))
        {
            throw new NotSupportedException("This VP9 decoder only reconstructs eight-bit profiles 0 and 1.");
        }

        return bits.ReadBit() ? ReadExisting(ref bits, frame.Length) : ReadKeyframe(ref bits, frame.Length, profile == ProfileOne);
    }

    /// <summary>Consumes the reference-map index in a display-only frame.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <param name="length">The full frame length.</param>
    /// <returns>A display-only header.</returns>
    /// <exception cref="InvalidDataException">The display-only packet has an invalid length.</exception>
    private static Vp9FrameHeader ReadExisting(ref MostSignificantBitReader bits, int length)
    {
        // A keyframe refreshes every slot; no intervening partial refresh is supported.
        bits.Skip(SmallFieldBits);
        if (length != 1)
        {
            throw new InvalidDataException("Invalid VP9 reference-display packet length.");
        }

        return new(0, 0, length, 0, 0, 0, true, true);
    }

    /// <summary>Reads a keyframe and validates its reconstruction settings.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <param name="length">The full frame length.</param>
    /// <param name="explicitSampling">Whether profile 1 signals the chroma layout.</param>
    /// <returns>The geometry and partition organization.</returns>
    /// <exception cref="InvalidDataException">The compressed header or tile data is missing.</exception>
    /// <exception cref="NotSupportedException">The frame is not a keyframe.</exception>
    private static Vp9FrameHeader ReadKeyframe(ref MostSignificantBitReader bits, int length, bool explicitSampling)
    {
        if (bits.ReadBit())
        {
            throw new NotSupportedException("VP9 inter and intra-only frames are not reconstructed by this decoder.");
        }

        var show = bits.ReadBit();
        var resilient = bits.ReadBit();
        ReadColor(ref bits, explicitSampling, out var horizontal, out var vertical);
        var width = (int)bits.Read(DimensionBits) + 1;
        var height = (int)bits.Read(DimensionBits) + 1;
        SkipDisplaySettings(ref bits, resilient);
        ReadCodingSettings(ref bits);
        var columnBits = ReadTileColumnBits(ref bits, (width + SuperblockSize - 1) / SuperblockSize);
        var rowBits = bits.ReadBit() ? 1 + (int)bits.Read(1) : 0;
        var compressedBytes = (int)bits.Read(DimensionBits);
        var headerBytes = ReadPadding(ref bits);
        if (compressedBytes <= 0 || compressedBytes >= length - headerBytes)
        {
            throw new InvalidDataException("The VP9 compressed header or tile data is missing.");
        }

        return new(width, height, headerBytes, compressedBytes, columnBits, rowBits, show, false) { HorizontalChromaShift = horizontal, VerticalChromaShift = vertical };
    }

    /// <summary>Reads YCbCr subsampling, which is implicit 4:2:0 in profile 0.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <param name="explicitSampling">Whether profile 1 signals the chroma layout.</param>
    /// <param name="horizontal">The horizontal chroma shift.</param>
    /// <param name="vertical">The vertical chroma shift.</param>
    /// <exception cref="InvalidDataException">The sync word is missing or the color format contradicts the profile.</exception>
    /// <exception cref="NotSupportedException">The coded planes are RGB, not YCbCr.</exception>
    private static void ReadColor(ref MostSignificantBitReader bits, bool explicitSampling, out byte horizontal, out byte vertical)
    {
        if (bits.Read(SyncBits) != SyncCode)
        {
            throw new InvalidDataException("The VP9 keyframe synchronization word is missing.");
        }

        if (bits.Read(SmallFieldBits) == RedGreenBlueColorSpace)
        {
            if (explicitSampling)
            {
                throw new NotSupportedException("VP9 RGB planes are not supported by the YCbCr video output.");
            }

            throw new InvalidDataException("VP9 profile 0 does not support RGB signaling.");
        }

        bits.Skip(1);
        horizontal = 1;
        vertical = 1;
        if (explicitSampling)
        {
            ReadSampling(ref bits, out horizontal, out vertical);
        }
    }

    /// <summary>Reads the explicit profile 1 layout and rejects the reserved bit and profile 0 sampling.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <param name="horizontal">The horizontal chroma shift.</param>
    /// <param name="vertical">The vertical chroma shift.</param>
    /// <exception cref="InvalidDataException">The chroma configuration is invalid.</exception>
    private static void ReadSampling(ref MostSignificantBitReader bits, out byte horizontal, out byte vertical)
    {
        horizontal = (byte)bits.Read(1);
        vertical = (byte)bits.Read(1);
        if (bits.ReadBit() || bits.IsOverrun || (horizontal & vertical) != 0)
        {
            throw new InvalidDataException("Invalid VP9 profile 1 chroma configuration.");
        }
    }

    /// <summary>Consumes the optional render dimensions and frame context fields.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <param name="resilient">Whether context updates are disabled by error resilience.</param>
    private static void SkipDisplaySettings(ref MostSignificantBitReader bits, bool resilient)
    {
        if (bits.ReadBit())
        {
            bits.Skip(DimensionBits + DimensionBits);
        }

        bits.Skip(resilient ? PairBits : PairBits + PairBits);
    }

    /// <summary>Checks that no lossy quantization, segmentation, or filtering is needed.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <exception cref="InvalidDataException">The header is truncated.</exception>
    /// <exception cref="NotSupportedException">The frame needs segmentation, filtering, or lossy quantization.</exception>
    private static void ReadCodingSettings(ref MostSignificantBitReader bits)
    {
        var filter = bits.Read(LoopDeltaBits);
        bits.Skip(SmallFieldBits);
        SkipFilterDeltas(ref bits);
        var quantizer = bits.Read(ByteBits);
        for (var index = 0; index < SmallFieldBits; index++)
        {
            if (!bits.ReadBit())
            {
                continue;
            }

            quantizer |= bits.Read(QuantizerDeltaBits);
            bits.Skip(1);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("The VP9 frame header is truncated.");
        }

        if (bits.ReadBit() || filter != 0 || quantizer != 0)
        {
            throw new NotSupportedException("This VP9 decoder requires unsegmented, unfiltered lossless keyframes.");
        }
    }

    /// <summary>Consumes the signed optional loop filter offsets.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    private static void SkipFilterDeltas(ref MostSignificantBitReader bits)
    {
        if (!bits.ReadBit() || !bits.ReadBit())
        {
            return;
        }

        for (var index = 0; index < FilterDeltas; index++)
        {
            if (!bits.ReadBit())
            {
                continue;
            }

            bits.Skip(LoopDeltaBits + 1);
        }
    }

    /// <summary>Decodes the bounded unary tile column count.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <param name="superblockColumns">The coded width rounded up to superblocks.</param>
    /// <returns>The tile column exponent.</returns>
    private static int ReadTileColumnBits(ref MostSignificantBitReader bits, int superblockColumns)
    {
        var minimum = 0;
        while ((MaximumTileWidth << minimum) < superblockColumns)
        {
            minimum++;
        }

        var maximum = 1;
        while ((superblockColumns >> maximum) >= MinimumTileWidth)
        {
            maximum++;
        }

        while (minimum < maximum - 1 && bits.ReadBit())
        {
            minimum++;
        }

        return minimum;
    }

    /// <summary>Checks the zero bits aligning the start of the compressed header.</summary>
    /// <param name="bits">The uncompressed header bits.</param>
    /// <returns>The byte-aligned offset.</returns>
    /// <exception cref="InvalidDataException">The header has invalid padding.</exception>
    private static int ReadPadding(ref MostSignificantBitReader bits)
    {
        var padding = (int)((-bits.BitPosition) & (ByteBits - 1));
        if (bits.Read(padding) != 0 || bits.IsOverrun)
        {
            throw new InvalidDataException("The VP9 frame header has invalid byte padding.");
        }

        return (int)(bits.BitPosition / ByteBits);
    }
}
