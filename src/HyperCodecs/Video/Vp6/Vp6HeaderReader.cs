// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Video.Vp6;

/// <summary>Reads the VP6 frame header of section 9, as the reference decoder lays it out.</summary>
/// <remarks>
/// The specification shows the picture dimensions as range coded, but the reference decoder stores them as plain bytes before the
/// range coded data starts, and counts them in macroblocks. The partition offset is present whenever the stream has no filter
/// fields (the Simple profile), even if the picture does not set the two-partition flag.
/// </remarks>
internal static class Vp6HeaderReader
{
    /// <summary>The highest encoder version the format defines: VP6.2.</summary>
    internal const int NewestVersion = 8;

    /// <summary>The first version with a variance threshold in quarter units and extra filter fields: VP6.2.</summary>
    private const int FilterFieldsVersion = 8;

    /// <summary>The shift applied to the variance threshold before VP6.2.</summary>
    private const int OlderVarianceShift = 5;

    /// <summary>The bit of the first byte that marks an inter picture.</summary>
    private const int InterFlag = 0x80;

    /// <summary>The bits of the version byte that hold the profile; nonzero means filter fields are present.</summary>
    private const int ProfileMask = 0x06;

    /// <summary>The offset of the plain size fields in a key picture, after the optional partition offset.</summary>
    private const int KeySizeOffset = 2;

    /// <summary>The offset of the range coded data in a key picture, after the optional partition offset.</summary>
    private const int KeyRangeOffset = 6;

    /// <summary>The offset of the range coded data in an inter picture, after the optional partition offset.</summary>
    private const int InterRangeOffset = 1;

    /// <summary>The smallest vector length limit, which the coded value doubles.</summary>
    private const int ShortestVectorLimit = 2;

    /// <summary>The number of scaling mode bits, which do not affect decoding.</summary>
    private const int ScalingBits = 2;

    /// <summary>The number of bits in the coded variance threshold.</summary>
    private const int VarianceBits = 5;

    /// <summary>The number of bits in the coded vector length limit.</summary>
    private const int VectorLengthBits = 3;

    /// <summary>The number of bits in the coded bicubic filter set.</summary>
    private const int FilterSetBits = 4;

    /// <summary>The partition offset value that means the coefficients follow the modes.</summary>
    private const int NoPartitionOffset = 2;

    /// <summary>Reads the header and starts the range decoder that follows it.</summary>
    /// <param name="data">The VP6 picture.</param>
    /// <param name="stream">The stream state, whose settings the header updates.</param>
    /// <param name="decoder">Receives the range decoder for the modes, positioned after the header.</param>
    /// <returns>The per-picture fields.</returns>
    /// <exception cref="InvalidDataException">The header is truncated, names an unknown version, has no size, or follows no decoded key picture.</exception>
    internal static Vp6FrameHeader Read(ReadOnlySpan<byte> data, Vp6Stream stream, out Vp6RangeDecoder decoder)
    {
        if (data.IsEmpty)
        {
            throw new InvalidDataException("A VP6 picture is empty.");
        }

        var first = data[0];
        var isKey = (first & InterFlag) == 0;
        SetQuantizer(stream, (first >> 1) & Vp6LoopFilter.QuantizerMask);
        var hasPartitionOffset = (first & 1) != 0;
        return isKey
            ? ReadKey(data, stream, hasPartitionOffset, out decoder)
            : ReadInter(data, stream, hasPartitionOffset, out decoder);
    }

    /// <summary>Reads the coded size of a key picture without changing any stream state.</summary>
    /// <param name="data">The start of a VP6 picture.</param>
    /// <returns>The coded size in pixels, or null when the data is not a complete key picture header.</returns>
    internal static Images.ImageSize? CodedSize(ReadOnlySpan<byte> data)
    {
        if (data.Length < KeySizeOffset || (data[0] & InterFlag) != 0)
        {
            return null;
        }

        var start = (data[0] & 1) != 0 || (data[1] & ProfileMask) == 0 ? sizeof(ushort) : 0;
        if (data.Length < start + KeySizeOffset + KeySizeOffset)
        {
            return null;
        }

        var rows = data[start + KeySizeOffset];
        var columns = data[start + KeySizeOffset + 1];
        return rows == 0 || columns == 0 ? null : new(columns * Vp6Geometry.MacroblockSize, rows * Vp6Geometry.MacroblockSize);
    }

    /// <summary>Reads the fields of a key picture.</summary>
    /// <param name="data">The VP6 picture.</param>
    /// <param name="stream">The stream state.</param>
    /// <param name="separate">Whether the picture sets the two-partition flag.</param>
    /// <param name="decoder">Receives the range decoder.</param>
    /// <returns>The per-picture fields.</returns>
    /// <exception cref="InvalidDataException">The header is truncated, names an unknown version or has no size.</exception>
    private static Vp6FrameHeader ReadKey(ReadOnlySpan<byte> data, Vp6Stream stream, bool separate, out Vp6RangeDecoder decoder)
    {
        RequireLength(data, KeySizeOffset);
        var version = data[1] >> 3;
        if (version > NewestVersion)
        {
            throw new InvalidDataException("The VP6 picture names an unknown encoder version.");
        }

        var hasFilterHeader = (data[1] & ProfileMask) != 0;
        stream.HasFilterHeader = hasFilterHeader;
        stream.IsInterlaced = (data[1] & 1) != 0;
        var partitionOffset = -1;
        var start = 0;
        if (separate || !hasFilterHeader)
        {
            partitionOffset = ReadPartitionOffset(data, KeySizeOffset);
            start = sizeof(ushort);
        }

        RequireLength(data, start + KeyRangeOffset + 1);
        var rows = data[start + KeySizeOffset];
        var columns = data[start + KeySizeOffset + 1];
        if (rows == 0 || columns == 0)
        {
            throw new InvalidDataException("The VP6 key picture has no size.");
        }

        decoder = new(data[(start + KeyRangeOffset)..]);
        _ = decoder.ReadLiteral(ScalingBits);
        stream.Version = version;
        if (hasFilterHeader)
        {
            ReadFilterInformation(ref decoder, stream, version < FilterFieldsVersion ? OlderVarianceShift : 0);
        }

        return Finish(ref decoder, data, new(true, columns, rows, false, false, -1), partitionOffset);
    }

    /// <summary>Reads the fields of an inter picture.</summary>
    /// <param name="data">The VP6 picture.</param>
    /// <param name="stream">The stream state.</param>
    /// <param name="separate">Whether the picture sets the two-partition flag.</param>
    /// <param name="decoder">Receives the range decoder.</param>
    /// <returns>The per-picture fields.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or follows no decoded key picture.</exception>
    private static Vp6FrameHeader ReadInter(ReadOnlySpan<byte> data, Vp6Stream stream, bool separate, out Vp6RangeDecoder decoder)
    {
        // A key picture that failed part way leaves its size and version behind but no picture to predict from.
        if (stream.Previous is null)
        {
            throw new InvalidDataException("A VP6 inter picture comes before any decoded key picture.");
        }

        var partitionOffset = -1;
        var start = 0;
        if (separate || !stream.HasFilterHeader)
        {
            partitionOffset = ReadPartitionOffset(data, 1);
            start = sizeof(ushort);
        }

        RequireLength(data, start + InterRangeOffset + 1);
        decoder = new(data[(start + InterRangeOffset)..]);
        var refreshesGolden = decoder.ReadEven();
        if (stream.HasFilterHeader)
        {
            stream.UsesLoopFilter = decoder.ReadEven();
            if (stream.UsesLoopFilter)
            {
                // The loop filter type; only the basic filter is defined, so the reference decoder ignores this bit.
                _ = decoder.ReadEven();
            }

            if (stream.Version >= FilterFieldsVersion && decoder.ReadEven())
            {
                ReadFilterInformation(ref decoder, stream, 0);
            }
        }

        return Finish(ref decoder, data, new(false, 0, 0, refreshesGolden, false, -1), partitionOffset);
    }

    /// <summary>Reads the interpolation filter fields.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="stream">The stream state.</param>
    /// <param name="varianceShift">The shift applied to the coded variance threshold.</param>
    private static void ReadFilterInformation(ref Vp6RangeDecoder decoder, Vp6Stream stream, int varianceShift)
    {
        if (decoder.ReadEven())
        {
            stream.FilterMode = Vp6Prediction.AutomaticFilter;
            stream.VarianceThreshold = decoder.ReadLiteral(VarianceBits) << varianceShift;
            stream.LongestBicubicVector = ShortestVectorLimit << decoder.ReadLiteral(VectorLengthBits);
        }
        else
        {
            stream.FilterMode = decoder.ReadEven() ? Vp6Prediction.BicubicFilter : Vp6Prediction.BilinearFilter;
        }

        stream.FilterSet = stream.Version >= FilterFieldsVersion ? decoder.ReadLiteral(FilterSetBits) : Vp6Tables.OlderBicubicFilterSet;
    }

    /// <summary>Reads the Huffman flag and locates the coefficient partition.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="data">The VP6 picture.</param>
    /// <param name="header">The fields read so far.</param>
    /// <param name="partitionOffset">The coded partition offset, or -1 when absent.</param>
    /// <returns>The completed fields.</returns>
    /// <exception cref="InvalidDataException">The coefficient partition starts past the end of the picture.</exception>
    private static Vp6FrameHeader Finish(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> data, Vp6FrameHeader header, int partitionOffset)
    {
        var usesHuffman = decoder.ReadEven();

        // The reference decoder treats an offset of two, which would point inside the header, as "no second partition".
        if (partitionOffset < 0 || partitionOffset == NoPartitionOffset)
        {
            return header with { UsesHuffmanModels = usesHuffman };
        }

        if (partitionOffset > data.Length || (!usesHuffman && partitionOffset == data.Length))
        {
            throw new InvalidDataException("The VP6 coefficient partition starts past the end of the picture.");
        }

        return header with { UsesHuffmanModels = usesHuffman, SecondPartitionStart = partitionOffset };
    }

    /// <summary>Reads the 16-bit offset of the coefficient partition.</summary>
    /// <param name="data">The VP6 picture.</param>
    /// <param name="offset">The position of the field.</param>
    /// <returns>The offset, from the start of the picture.</returns>
    private static int ReadPartitionOffset(ReadOnlySpan<byte> data, int offset)
    {
        RequireLength(data, offset + sizeof(ushort));
        return BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
    }

    /// <summary>Sets the dequantization factors and loop filter limit of a quantizer.</summary>
    /// <param name="stream">The stream state.</param>
    /// <param name="quantizer">The quantizer, from 0 to 63.</param>
    private static void SetQuantizer(Vp6Stream stream, int quantizer)
    {
        stream.LoopFilterLimit = Vp6Tables.LoopFilterLimits[quantizer];
        stream.FirstFactor = Vp6Tables.FirstCoefficientDequantization[quantizer];
        stream.LaterFactor = Vp6Tables.LaterCoefficientDequantization[quantizer];
    }

    /// <summary>Checks that the picture holds enough bytes.</summary>
    /// <param name="data">The VP6 picture.</param>
    /// <param name="length">The bytes needed.</param>
    /// <exception cref="InvalidDataException">The picture is shorter.</exception>
    private static void RequireLength(ReadOnlySpan<byte> data, int length)
    {
        if (data.Length < length)
        {
            throw new InvalidDataException("A VP6 frame header is truncated.");
        }
    }
}
