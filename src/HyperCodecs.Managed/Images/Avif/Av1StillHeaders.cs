// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Images.Avif;

/// <summary>Parses reduced-still AV1 headers and enforces the implemented decoding subset.</summary>
internal static class Av1StillHeaders
{
    /// <summary>The block size when the small-superblock flag is used.</summary>
    private const int SmallSuperblock = 64;

    /// <summary>The block size when the large-superblock flag is used.</summary>
    private const int LargeSuperblock = 128;

    /// <summary>The number of bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the sequence profile field.</summary>
    private const int ProfileBits = 3;

    /// <summary>The width of the sequence level field.</summary>
    private const int LevelBits = 5;

    /// <summary>The width of the fields encoding the size field widths.</summary>
    private const int SizeWidthBits = 4;

    /// <summary>The width of a loop filter strength.</summary>
    private const int FilterLevelBits = 6;

    /// <summary>The width of the loop filter sharpness field.</summary>
    private const int SharpnessBits = 3;

    /// <summary>The width of the colour description's three eight-bit fields.</summary>
    private const int ColorDescriptionBits = 24;

    /// <summary>Reads the sequence header and checks its mandatory trailing bits.</summary>
    /// <param name="payload">The sequence header open bitstream unit body.</param>
    /// <param name="cancellationToken">Cancels padding validation.</param>
    /// <returns>The dimensions and decoding options of the reduced still sequence.</returns>
    /// <exception cref="NotSupportedException">The profile, operating mode, dimensions, or prediction tools are outside the implemented subset.</exception>
    internal static Av1StillSequence ReadSequence(ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        var reader = new MostSignificantBitReader(payload);
        var profile = reader.Read(ProfileBits);
        var stillPicture = reader.ReadBit();
        var reducedHeader = reader.ReadBit();
        if (profile != 0 || !stillPicture || !reducedHeader)
        {
            throw CreateUnsupported(ref reader, "AVIF decoding supports only AV1 Main profile reduced-still headers.");
        }

        reader.Skip(LevelBits);
        var size = ReadSize(ref reader);
        var superblock = reader.ReadBit() ? LargeSuperblock : SmallSuperblock;
        CheckSequenceTools(ref reader);
        var fullRange = ReadColor(ref reader);
        if (reader.ReadBit() || size.Width > superblock || size.Height > superblock)
        {
            throw CreateUnsupported(ref reader, "AVIF decoding does not support film grain or more than one superblock.");
        }

        CheckTrailing(ref reader, cancellationToken);
        return new(size, fullRange);
    }

    /// <summary>Reads the reduced key frame header up to its byte-aligned tile data.</summary>
    /// <param name="payload">The frame open bitstream unit body.</param>
    /// <returns>The tile offset, quantizer and block coding flags.</returns>
    /// <exception cref="InvalidDataException">The frame header is truncated or its alignment bits are not zero.</exception>
    internal static Av1StillFrame ReadFrame(ReadOnlySpan<byte> payload)
    {
        var reader = new MostSignificantBitReader(payload);
        var updateCumulativeDistribution = !reader.ReadBit();
        var screenTools = ReadTileInformation(ref reader);
        var baseQuantizer = ReadQuantizer(ref reader);
        var selectTransformSize = ReadFilterAndTransform(ref reader, baseQuantizer);
        reader.Skip(1); // reduced_tx_set has no effect on zero-residual reconstruction.
        var alignment = (int)((-reader.BitPosition) & (ByteBits - 1));
        if (reader.Read(alignment) != 0 || reader.IsOverrun)
        {
            throw new InvalidDataException("Invalid AV1 frame header alignment.");
        }

        return new((int)(reader.BitPosition / ByteBits), baseQuantizer, selectTransformSize, screenTools, updateCumulativeDistribution);
    }

    /// <summary>Reads the coded width and height, both stored as one less than their values.</summary>
    /// <param name="reader">The sequence header bits.</param>
    /// <returns>The coded frame size in pixels.</returns>
    private static ImageSize ReadSize(ref MostSignificantBitReader reader)
    {
        var widthBits = (int)reader.Read(SizeWidthBits) + 1;
        var heightBits = (int)reader.Read(SizeWidthBits) + 1;
        return new((int)reader.Read(widthBits) + 1, (int)reader.Read(heightBits) + 1);
    }

    /// <summary>Rejects intra filtering, super-resolution, CDEF and restoration.</summary>
    /// <param name="reader">The sequence header bits.</param>
    private static void CheckSequenceTools(ref MostSignificantBitReader reader)
    {
        var filterIntra = reader.ReadBit();
        reader.Skip(1); // Intra-edge filtering has no effect on average prediction.
        const int PostfilterBits = 3;
        if (filterIntra || reader.Read(PostfilterBits) != 0)
        {
            throw CreateUnsupported(ref reader, "AVIF decoding does not support filter-intra, super-resolution, CDEF or restoration.");
        }
    }

    /// <summary>Reads only eight-bit monochrome colour configurations.</summary>
    /// <param name="reader">The sequence header bits.</param>
    /// <returns>True for full-range luma.</returns>
    private static bool ReadColor(ref MostSignificantBitReader reader)
    {
        if (reader.ReadBit() || !reader.ReadBit())
        {
            throw CreateUnsupported(ref reader, "AVIF decoding supports only 8-bit monochrome AV1.");
        }

        if (reader.ReadBit())
        {
            reader.Skip(ColorDescriptionBits);
        }

        return reader.ReadBit();
    }

    /// <summary>Validates the sequence open bitstream unit's trailing one bit and any zero padding.</summary>
    /// <param name="reader">The sequence header bits.</param>
    /// <param name="cancellationToken">Cancels padding validation.</param>
    /// <exception cref="InvalidDataException">The trailing bits are missing or malformed.</exception>
    private static void CheckTrailing(ref MostSignificantBitReader reader, CancellationToken cancellationToken)
    {
        if (!reader.ReadBit() || reader.IsOverrun)
        {
            throw new InvalidDataException("Invalid AV1 sequence header trailing bits.");
        }

        while (reader.BitsLeft != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.Read((int)Math.Min(reader.BitsLeft, ByteBits)) != 0)
            {
                throw new InvalidDataException("Invalid AV1 sequence header padding.");
            }
        }
    }

    /// <summary>Reads screen tools and skips the single-superblock uniform tile flag.</summary>
    /// <param name="reader">The frame header bits.</param>
    /// <returns>True if palette coding may be present.</returns>
    private static bool ReadTileInformation(ref MostSignificantBitReader reader)
    {
        var screenTools = reader.ReadBit();
        if (screenTools)
        {
            reader.Skip(1); // Integer motion vectors are fixed for an intra frame.
        }

        var differentRenderSize = reader.ReadBit();
        if (differentRenderSize || (screenTools && reader.ReadBit()))
        {
            throw CreateUnsupported(ref reader, "AVIF decoding does not support alternate render sizes or intra block copy.");
        }

        reader.Skip(1); // Both uniform and non-uniform spacing infer a single tile for one superblock.
        return screenTools;
    }

    /// <summary>Reads the base quantizer while rejecting per-block quantization tools.</summary>
    /// <param name="reader">The frame header bits.</param>
    /// <returns>The base quantizer index.</returns>
    private static int ReadQuantizer(ref MostSignificantBitReader reader)
    {
        var baseQuantizer = (int)reader.Read(ByteBits);
        if (reader.ReadBit() || reader.ReadBit() || reader.ReadBit() || (baseQuantizer != 0 && reader.ReadBit()))
        {
            throw CreateUnsupported(ref reader, "AVIF decoding does not support DC quantizer deltas, quantization matrices, segmentation or block quantizers.");
        }

        return baseQuantizer;
    }

    /// <summary>Checks that deblocking does not modify the decoded plane.</summary>
    /// <param name="reader">The frame header bits.</param>
    /// <param name="baseQuantizer">The base quantizer index, zero for lossless.</param>
    /// <returns>True for explicit transform size selection.</returns>
    private static bool ReadFilterAndTransform(ref MostSignificantBitReader reader, int baseQuantizer)
    {
        if (baseQuantizer == 0)
        {
            return false;
        }

        var level = reader.Read(FilterLevelBits + FilterLevelBits);
        reader.Skip(SharpnessBits);
        if (level != 0 || (reader.ReadBit() && reader.ReadBit()))
        {
            throw CreateUnsupported(ref reader, "AVIF decoding does not support frame deblocking or updated loop filter deltas.");
        }

        return reader.ReadBit();
    }

    /// <summary>Distinguishes missing header bits from an unimplemented coding tool.</summary>
    /// <param name="reader">The reader at the unsupported field.</param>
    /// <param name="message">The reason the coding tool is unsupported.</param>
    /// <returns>An invalid data error for a truncated header, otherwise a not supported error.</returns>
    private static Exception CreateUnsupported(ref MostSignificantBitReader reader, string message) =>
        reader.IsOverrun ? new InvalidDataException("Truncated AV1 header.") : new NotSupportedException(message);
}
