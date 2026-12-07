// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXs;

/// <summary>Unpacks JPEG XS precincts into coefficient planes.</summary>
internal static class JpegXsPackets
{
    /// <summary>The number of coefficients per bit-plane count.</summary>
    internal const int GroupSize = 4;

    /// <summary>The number of groups per significance flag.</summary>
    private const int SignificanceSize = 8;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits in a band's coding mode.</summary>
    private const int ModeBits = 2;

    /// <summary>The largest coefficient bit-plane count.</summary>
    private const int MaxPlanes = 15;

    /// <summary>The largest allowed precinct payload in bytes.</summary>
    private const int MaxPrecinctBytes = (1 << 20) - 1;

    /// <summary>The width times component count at which packet headers are always long.</summary>
    private const int LongHeaderWidth = 32_752;

    /// <summary>The packet long header flag.</summary>
    private const byte LongHeaderFlag = 0x80;

    /// <summary>The packet raw-mode capability flag.</summary>
    private const byte RawAllowedFlag = 0x40;

    /// <summary>The uniform quantizer flag.</summary>
    private const byte UniformFlag = 0x10;

    /// <summary>The separate sign stream flag.</summary>
    private const byte SeparateSignFlag = 0x04;

    /// <summary>The significance coding mode mask.</summary>
    private const int SignificanceFlag = 0x02;

    /// <summary>The vertical prediction coding mode mask.</summary>
    private const int PredictionFlag = 0x01;

    /// <summary>Unpacks successive JPEG XS slices and checks the end marker.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="layout">The marker locations and coding parameters.</param>
    /// <param name="bands">The component subband rectangles.</param>
    /// <param name="planes">The packed coefficient planes.</param>
    /// <param name="cancellationToken">Cancels unpacking.</param>
    /// <exception cref="InvalidDataException">The codestream contains extra bytes after its end marker.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, in JpegXsLayout layout, ReadOnlySpan<JpegXsBand> bands, Span<int> planes, CancellationToken cancellationToken)
    {
        var picture = layout.Picture;
        var rowHeight = 1 << picture.Coding.Vertical;
        var rowCount = (picture.Size.Height + rowHeight - 1) / rowHeight;
        var position = layout.SlicesOffset;
        var sliceIndex = 0;
        var weights = source.Slice(layout.Tables.WeightsOffset, layout.Tables.WeightsLength);
        for (var row = 0; row < rowCount; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = row % picture.SliceHeight == 0;
            if (first)
            {
                ReadSlice(source, ref position, sliceIndex);
                sliceIndex++;
            }

            var precinct = new JpegXsPrecinct(picture, bands, planes, row);
            ReadPrecinct(source, ref position, weights, precinct, first);
        }

        JpegXsHeader.RequireMarker(source, ref position, JpegXsHeader.End);
        if (position != source.Length)
        {
            throw new InvalidDataException("Invalid JPEG XS codestream length.");
        }
    }

    /// <summary>Checks a slice header and its increasing index.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="position">The slice byte offset.</param>
    /// <param name="sliceIndex">The expected slice index.</param>
    /// <exception cref="InvalidDataException">The slice header length or index is invalid.</exception>
    private static void ReadSlice(ReadOnlySpan<byte> source, ref int position, int sliceIndex)
    {
        JpegXsHeader.RequireMarker(source, ref position, JpegXsHeader.Slice);
        var body = JpegXsHeader.ReadSegment(source, ref position);
        if (body.Length != sizeof(ushort) || BinaryPrimitives.ReadUInt16BigEndian(body) != sliceIndex)
        {
            throw new InvalidDataException("Invalid JPEG XS slice header.");
        }
    }

    /// <summary>Reads one precinct's mode table and packets.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="position">The precinct byte offset.</param>
    /// <param name="weights">The band gains and priorities.</param>
    /// <param name="precinct">The precinct geometry and destination.</param>
    /// <param name="firstInSlice">Whether this precinct starts a slice.</param>
    /// <exception cref="InvalidDataException">The precinct length or prediction mode is invalid.</exception>
    private static void ReadPrecinct(ReadOnlySpan<byte> source, ref int position, ReadOnlySpan<byte> weights, JpegXsPrecinct precinct, bool firstInSlice)
    {
        const int PrecinctPrefixBytes = 5;
        const int LengthBits = 24;
        var count = precinct.Bands.Length * precinct.Picture.Components;
        var modeBytes = BytesForBits(count * ModeBits);
        var header = Take(source, ref position, PrecinctPrefixBytes + modeBytes);
        var bits = new MsbBitReader(header);
        var length = (int)bits.Read(LengthBits);
        if (length > MaxPrecinctBytes)
        {
            throw new InvalidDataException("Invalid JPEG XS precinct length.");
        }

        var quantization = (int)bits.Read(ByteBits);
        var refinement = (int)bits.Read(ByteBits);
        Span<JpegXsBandCoding> bandCoding = stackalloc JpegXsBandCoding[JpegXsWavelet.MaxBands * JpegXsImage.RgbComponents];
        for (var band = 0; band < count; band++)
        {
            var mode = (byte)bits.Read(ModeBits);
            if (firstInSlice && (mode & PredictionFlag) != 0)
            {
                throw new InvalidDataException("The first JPEG XS precinct of a slice uses vertical prediction.");
            }

            var weight = band * JpegXsHeader.PairSize;
            var correction = weights[weight + 1] < refinement ? 1 : 0;
            var truncation = (byte)Math.Clamp(quantization - weights[weight] - correction, 0, MaxPlanes);
            bandCoding[band] = new(mode, truncation);
        }

        var payload = Take(source, ref position, length);
        DecodePayload(payload, precinct, bandCoding[..count]);
    }

    /// <summary>Visits packets in resolution and subband order.</summary>
    /// <param name="payload">The precinct payload.</param>
    /// <param name="precinct">The precinct geometry and destination.</param>
    /// <param name="bandCoding">The subband coding modes and truncation positions.</param>
    private static void DecodePayload(ReadOnlySpan<byte> payload, JpegXsPrecinct precinct, ReadOnlySpan<JpegXsBandCoding> bandCoding)
    {
        var position = 0;
        var coding = precinct.Picture.Coding;
        var firstBands = coding.Horizontal - coding.Vertical + 1;
        DecodePacket(payload, ref position, precinct, bandCoding, new(0, firstBands, 0));
        for (var band = firstBands; band < precinct.Bands.Length; band++)
        {
            DecodePacket(payload, ref position, precinct, bandCoding, new(band, 1, 0));
        }

        if (coding.Vertical == JpegXsHeader.MaxVertical)
        {
            const int OuterBands = 3;
            for (var band = precinct.Bands.Length - OuterBands; band < precinct.Bands.Length; band++)
            {
                DecodePacket(payload, ref position, precinct, bandCoding, new(band, 1, 1));
            }
        }
    }

    /// <summary>Decodes one packet and checks the lengths of its independent bitstreams.</summary>
    /// <param name="payload">The precinct payload.</param>
    /// <param name="position">The packet byte offset.</param>
    /// <param name="precinct">The precinct geometry and destination.</param>
    /// <param name="bandCoding">The subband coding modes and truncation positions.</param>
    /// <param name="packetBands">The bands and line carried by the packet.</param>
    private static void DecodePacket(
        ReadOnlySpan<byte> payload,
        ref int position,
        JpegXsPrecinct precinct,
        ReadOnlySpan<JpegXsBandCoding> bandCoding,
        JpegXsPacketBands packetBands)
    {
        if (precinct.LineIndex(packetBands.Start, packetBands.Line) >= precinct.Bands[packetBands.Start].Height)
        {
            return;
        }

        var longHeader = (precinct.Picture.Coding.Flags & LongHeaderFlag) != 0
            || precinct.Picture.Size.Width * precinct.Picture.Components >= LongHeaderWidth;
        var header = ReadPacketHeader(payload, ref position, longHeader);
        ValidateRawMode(precinct.Picture.Coding.Flags, header.Raw);
        var significanceBytes = header.Raw ? 0 : SignificanceBytes(precinct, bandCoding, packetBands);
        var reader = new JpegXsPacketReader(
            Take(payload, ref position, significanceBytes),
            Take(payload, ref position, header.CountBytes),
            Take(payload, ref position, header.DataBytes),
            Take(payload, ref position, header.SignBytes));

        for (var band = packetBands.Start; band < packetBands.End; band++)
        {
            ReadBand(precinct, bandCoding, packetBands.Line, band, header.Raw, ref reader);
        }

        reader.CheckPadding();
    }

    /// <summary>Reads the short or long JPEG XS packet header.</summary>
    /// <param name="payload">The precinct payload.</param>
    /// <param name="position">The packet byte offset.</param>
    /// <param name="longHeader">Whether the long form is required.</param>
    /// <returns>The packet lengths and raw flag.</returns>
    private static JpegXsPacketLengths ReadPacketHeader(ReadOnlySpan<byte> payload, ref int position, bool longHeader)
    {
        const int ShortHeaderBytes = 5;
        const int LongHeaderBytes = 7;
        const int LongLengthBits = 20;
        const int ShortDataBits = 15;
        const int ShortCountBits = 13;
        const int ShortSignBits = 11;
        var reader = new MsbBitReader(Take(payload, ref position, longHeader ? LongHeaderBytes : ShortHeaderBytes));
        var raw = reader.ReadBit();
        var data = (int)reader.Read(longHeader ? LongLengthBits : ShortDataBits);
        var counts = (int)reader.Read(longHeader ? LongLengthBits : ShortCountBits);
        var signs = (int)reader.Read(longHeader ? ShortDataBits : ShortSignBits);
        return new(raw, data, counts, signs);
    }

    /// <summary>Checks that raw packet coding was permitted by the picture header.</summary>
    /// <param name="flags">The picture coding flags.</param>
    /// <param name="raw">Whether the packet carries raw bit-plane counts.</param>
    /// <exception cref="InvalidDataException">A packet uses raw coding without permission from the picture header.</exception>
    private static void ValidateRawMode(byte flags, bool raw)
    {
        if (raw && (flags & RawAllowedFlag) == 0)
        {
            throw new InvalidDataException("JPEG XS raw packet coding is not enabled.");
        }
    }

    /// <summary>Computes the packed byte length of the packet's significance flags.</summary>
    /// <param name="precinct">The precinct geometry and destination.</param>
    /// <param name="bandCoding">The subband coding modes and truncation positions.</param>
    /// <param name="packetBands">The bands and line carried by the packet.</param>
    /// <returns>The significance subpacket byte length.</returns>
    private static int SignificanceBytes(JpegXsPrecinct precinct, ReadOnlySpan<JpegXsBandCoding> bandCoding, JpegXsPacketBands packetBands)
    {
        var bits = 0;
        var components = precinct.Picture.Components;
        for (var band = packetBands.Start; band < packetBands.End; band++)
        {
            var geometry = precinct.Bands[band];
            if (precinct.LineIndex(band, packetBands.Line) >= geometry.Height)
            {
                continue;
            }

            var groups = (geometry.Width + GroupSize - 1) / GroupSize;
            for (var component = 0; component < components; component++)
            {
                if ((bandCoding[(band * components) + component].Mode & SignificanceFlag) != 0)
                {
                    bits += (groups + SignificanceSize - 1) / SignificanceSize;
                }
            }
        }

        return BytesForBits(bits);
    }

    /// <summary>Reads the component lines of one subband.</summary>
    /// <param name="precinct">The precinct geometry and destination.</param>
    /// <param name="bandCoding">The subband coding modes and truncation positions.</param>
    /// <param name="line">The line within the precinct.</param>
    /// <param name="band">The subband number.</param>
    /// <param name="raw">Whether the packet carries raw bit-plane counts.</param>
    /// <param name="reader">The packet's independent subpacket readers.</param>
    /// <exception cref="NotSupportedException">The band uses vertical bit-plane count prediction.</exception>
    private static void ReadBand(
        JpegXsPrecinct precinct,
        ReadOnlySpan<JpegXsBandCoding> bandCoding,
        int line,
        int band,
        bool raw,
        scoped ref JpegXsPacketReader reader)
    {
        var y = precinct.LineIndex(band, line);
        var geometry = precinct.Bands[band];
        if (y >= geometry.Height)
        {
            return;
        }

        var components = precinct.Picture.Components;
        var flags = precinct.Picture.Coding.Flags;
        var separateSigns = (flags & SeparateSignFlag) != 0;
        var uniform = (flags & UniformFlag) != 0;
        for (var component = 0; component < components; component++)
        {
            var (mode, truncation) = bandCoding[(band * components) + component];
            if (!raw && (mode & PredictionFlag) != 0)
            {
                throw new NotSupportedException("JPEG XS vertical bit-plane count prediction is not supported.");
            }

            var row = precinct.GetRow(geometry, y, component);
            var coding = new JpegXsGroupCoding(truncation, precinct.Picture.Coding.Fractional, raw, !raw && (mode & SignificanceFlag) != 0, separateSigns, uniform);
            ReadGroups(row, coding, ref reader);
        }
    }

    /// <summary>Reads the coefficient groups in one subband line.</summary>
    /// <param name="row">The target coefficient line.</param>
    /// <param name="coding">The coefficient coding parameters.</param>
    /// <param name="reader">The packet's independent subpacket readers.</param>
    private static void ReadGroups(Span<int> row, JpegXsGroupCoding coding, scoped ref JpegXsPacketReader reader)
    {
        var group = 0;
        var omitted = false;
        for (var offset = 0; offset < row.Length; offset += GroupSize)
        {
            if (coding.Significance && group % SignificanceSize == 0)
            {
                omitted = reader.ReadSignificanceBit();
            }

            var count = ReadCount(coding, omitted, ref reader);
            var values = row.Slice(offset, Math.Min(GroupSize, row.Length - offset));
            ReadCoefficients(values, count, coding, ref reader);
            group++;
        }
    }

    /// <summary>Decodes a raw or unary bit-plane count.</summary>
    /// <param name="coding">The coefficient coding parameters.</param>
    /// <param name="omitted">Whether the significance flag omits the group.</param>
    /// <param name="reader">The packet's independent subpacket readers.</param>
    /// <returns>The number of bit planes before truncation.</returns>
    /// <exception cref="InvalidDataException">The bit-plane count exceeds the coding range.</exception>
    private static int ReadCount(JpegXsGroupCoding coding, bool omitted, scoped ref JpegXsPacketReader reader)
    {
        if (coding.Raw)
        {
            return reader.ReadRawCount();
        }

        var count = coding.Truncation;
        if (!omitted)
        {
            while (reader.ReadCountBit())
            {
                count++;
                if (count > MaxPlanes)
                {
                    throw new InvalidDataException("Invalid JPEG XS coefficient bit-plane count.");
                }
            }
        }

        return count;
    }

    /// <summary>Decodes one group of interleaved coefficient bit planes.</summary>
    /// <param name="values">The real coefficients in the group.</param>
    /// <param name="count">The number of bit planes before truncation.</param>
    /// <param name="coding">The coefficient coding parameters.</param>
    /// <param name="reader">The packet's independent subpacket readers.</param>
    private static void ReadCoefficients(Span<int> values, int count, JpegXsGroupCoding coding, scoped ref JpegXsPacketReader reader)
    {
        var bitPlanes = count - coding.Truncation;
        if (bitPlanes <= 0)
        {
            values.Clear();
            return;
        }

        var inlineSigns = coding.SeparateSigns ? 0 : reader.ReadDataGroup();
        Span<int> magnitude = stackalloc int[GroupSize];
        magnitude.Clear();
        for (var plane = 0; plane < bitPlanes; plane++)
        {
            var code = reader.ReadDataGroup();
            for (var index = 0; index < GroupSize; index++)
            {
                magnitude[index] = (magnitude[index] << 1) | ((code >> (GroupSize - index - 1)) & 1);
            }
        }

        for (var index = 0; index < GroupSize; index++)
        {
            var negative = coding.SeparateSigns
                ? magnitude[index] != 0 && reader.ReadSignBit()
                : ((inlineSigns >> (GroupSize - index - 1)) & 1) != 0;
            if (index >= values.Length)
            {
                continue;
            }

            var scaled = Dequantize(magnitude[index], bitPlanes, coding) << coding.Fractional;
            values[index] = negative ? -scaled : scaled;
        }
    }

    /// <summary>Reconstructs the magnitude of a quantized coefficient.</summary>
    /// <param name="value">The coefficient magnitude.</param>
    /// <param name="bitPlanes">The number of retained bit planes.</param>
    /// <param name="coding">The coefficient coding parameters.</param>
    /// <returns>The unquantized magnitude.</returns>
    private static int Dequantize(int value, int bitPlanes, JpegXsGroupCoding coding)
    {
        var magnitude = value << coding.Truncation;
        if (value == 0 || coding.Truncation == 0)
        {
            return magnitude;
        }

        if (!coding.Uniform)
        {
            return magnitude | (1 << (coding.Truncation - 1));
        }

        var sum = 0;
        for (var remainder = magnitude; remainder != 0; remainder >>= bitPlanes + 1)
        {
            sum += remainder;
        }

        return sum;
    }

    /// <summary>Rounds a bit count up to a byte count.</summary>
    /// <param name="bits">The bit count.</param>
    /// <returns>The byte count.</returns>
    private static int BytesForBits(int bits) => (bits + ByteBits - 1) / ByteBits;

    /// <summary>Consumes a bounded byte range.</summary>
    /// <param name="source">The containing bytes.</param>
    /// <param name="position">The byte offset.</param>
    /// <param name="length">The byte length.</param>
    /// <returns>The consumed bytes.</returns>
    /// <exception cref="InvalidDataException">The packet range exceeds its containing data.</exception>
    private static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> source, scoped ref int position, int length)
    {
        if (length > source.Length - position)
        {
            throw new InvalidDataException("Truncated JPEG XS packet.");
        }

        var bytes = source.Slice(position, length);
        position += length;
        return bytes;
    }
}
