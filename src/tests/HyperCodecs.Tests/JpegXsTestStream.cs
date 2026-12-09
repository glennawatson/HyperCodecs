// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXs;

namespace HyperCodecs.Tests;

/// <summary>Writes small JPEG XS codestreams whose coefficients are known.</summary>
public static class JpegXsTestStream
{
    /// <summary>The byte offset of the codestream length.</summary>
    public static readonly int LengthOffset = 10;

    /// <summary>The byte offset of the capabilities header length.</summary>
    public static readonly int CapabilitiesLengthOffset = 4;

    /// <summary>The byte offset of the picture header length.</summary>
    public static readonly int PictureLengthOffset = 8;

    /// <summary>The byte offset of the picture width.</summary>
    public static readonly int WidthOffset = 18;

    /// <summary>The byte offset of the picture height.</summary>
    public static readonly int HeightOffset = 20;

    /// <summary>The byte offset of the precinct width.</summary>
    public static readonly int PrecinctWidthOffset = 22;

    /// <summary>The byte offset of the slice height.</summary>
    public static readonly int SliceHeightOffset = 24;

    /// <summary>The byte offset of the component count.</summary>
    public static readonly int ComponentsOffset = 26;

    /// <summary>The byte offset of the coefficient group size.</summary>
    public static readonly int CoefficientGroupOffset = 27;

    /// <summary>The byte offset of the significance group size.</summary>
    public static readonly int SignificanceGroupOffset = 28;

    /// <summary>The byte offset of the wavelet precision.</summary>
    public static readonly int PrecisionOffset = 29;

    /// <summary>The byte offset of the fractional bits and the bit-plane count size.</summary>
    public static readonly int FractionalOffset = 30;

    /// <summary>The byte offset of the slice mode and the component transform.</summary>
    public static readonly int TransformOffset = 31;

    /// <summary>The byte offset of the decomposition depths.</summary>
    public static readonly int DecompositionOffset = 32;

    /// <summary>The byte offset of the coding flags.</summary>
    public static readonly int FlagsOffset = 33;

    /// <summary>The byte offset of the component table marker.</summary>
    public static readonly int ComponentTableOffset = 34;

    /// <summary>The byte offset of the component table length.</summary>
    public static readonly int ComponentTableLengthOffset = 36;

    /// <summary>The byte offset of the first component's precision.</summary>
    public static readonly int ComponentPrecisionOffset = 38;

    /// <summary>The byte offset of the first component's sampling.</summary>
    public static readonly int ComponentSamplingOffset = 39;

    /// <summary>The number of coefficients in a group.</summary>
    private const int GroupSize = 4;

    /// <summary>The size of the fixed picture header.</summary>
    private const int PictureBytes = 24;

    /// <summary>The marker that starts a codestream.</summary>
    private const int StartMarker = 0xFF10;

    /// <summary>The capabilities marker.</summary>
    private const int CapabilitiesMarker = 0xFF50;

    /// <summary>The picture header marker.</summary>
    private const int PictureMarker = 0xFF12;

    /// <summary>The component table marker.</summary>
    private const int ComponentsMarker = 0xFF13;

    /// <summary>The weights table marker.</summary>
    private const int WeightsMarker = 0xFF14;

    /// <summary>The marker for the end of the codestream.</summary>
    private const int EndMarker = 0xFF11;

    /// <summary>The marker for a slice header.</summary>
    private const int SliceMarker = 0xFF20;

    /// <summary>The length field size.</summary>
    private const int LengthBytes = 2;

    /// <summary>The slice header length field.</summary>
    private const int SliceHeaderLength = 4;

    /// <summary>The nibble size in bits.</summary>
    private const int NibbleBits = 4;

    /// <summary>The significance group size.</summary>
    private const int SignificanceSize = 8;

    /// <summary>The number of bits describing a band's mode.</summary>
    private const int ModeBits = 2;

    /// <summary>The number of high-frequency bands in a vertical split.</summary>
    private const int SplitBands = 3;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The shift to the top byte of a three-byte length.</summary>
    private const int ThreeByteShift = 16;

    /// <summary>The 'all four coefficients set' bit pattern.</summary>
    private const int AllSet = 0xF;

    /// <summary>The picture body offset of the width.</summary>
    private const int BodyWidth = 8;

    /// <summary>The picture body offset of the height.</summary>
    private const int BodyHeight = 10;

    /// <summary>The picture body offset of the slice height.</summary>
    private const int BodySliceHeight = 14;

    /// <summary>The picture body offset of the component count.</summary>
    private const int BodyComponents = 16;

    /// <summary>The picture body offset of the coefficient group size.</summary>
    private const int BodyCoefficientGroup = 17;

    /// <summary>The picture body offset of the significance group size.</summary>
    private const int BodySignificanceGroup = 18;

    /// <summary>The picture body offset of the wavelet precision.</summary>
    private const int BodyPrecision = 19;

    /// <summary>The picture body offset of the bit-plane count size.</summary>
    private const int BodyPlaneCount = 20;

    /// <summary>The picture body offset of the transform.</summary>
    private const int BodyTransform = 21;

    /// <summary>The picture body offset of the decomposition depths.</summary>
    private const int BodyDecomposition = 22;

    /// <summary>The picture body offset of the flags.</summary>
    private const int BodyFlags = 23;

    /// <summary>The width times components at which packet headers are long.</summary>
    private const int LongHeaderWidth = 32_752;

    /// <summary>The flag that selects long packet headers.</summary>
    private const int LongHeaderFlag = 0x80;

    /// <summary>The flag that codes signs apart from the data.</summary>
    private const int SeparateSignFlag = 0x04;

    /// <summary>The bits of the short packet data length.</summary>
    private const int ShortDataBits = 15;

    /// <summary>The bits of the short packet count length.</summary>
    private const int ShortCountBits = 13;

    /// <summary>The bits of the short packet sign length.</summary>
    private const int ShortSignBits = 11;

    /// <summary>The bits of the long data and count lengths.</summary>
    private const int LongLengthBits = 20;

    /// <summary>The bits of the long sign length.</summary>
    private const int LongSignBits = 15;

    /// <summary>The full-resolution sampling byte.</summary>
    private const int FullSampling = 0x11;

    /// <summary>Builds a codestream.</summary>
    /// <param name="options">The stream description.</param>
    /// <returns>The encoded bytes.</returns>
    public static byte[] Build(JpegXsTestOptions options)
    {
        var picture = CreatePicture(options);
        var bandCount = JpegXsWavelet.BandCount(picture);
        var stream = new List<byte>();
        WriteWord(stream, StartMarker);
        WriteWord(stream, CapabilitiesMarker);
        WriteWord(stream, LengthBytes);
        WriteWord(stream, PictureMarker);
        WriteWord(stream, PictureBytes + LengthBytes);
        WritePicture(stream, options);
        if (options.IncludeComponents)
        {
            WriteWord(stream, ComponentsMarker);
            WriteWord(stream, LengthBytes + (options.Components * LengthBytes));
            for (var component = 0; component < options.Components; component++)
            {
                stream.Add((byte)options.Depth);
                stream.Add(FullSampling);
            }
        }

        if (options.IncludeWeights)
        {
            var weightBytes = options.WeightBytes < 0 ? bandCount * options.Components * LengthBytes : options.WeightBytes;
            WriteWord(stream, WeightsMarker);
            WriteWord(stream, LengthBytes + weightBytes);
            stream.AddRange(new byte[weightBytes]);
        }

        stream.AddRange(options.ExtraMarkers);
        if (options.HeaderOnly)
        {
            WriteWord(stream, SliceMarker);
            return [.. stream];
        }

        WriteSlices(stream, options, picture, bandCount);
        WriteWord(stream, EndMarker);
        var bytes = stream.ToArray();
        if (options.DeclareLength)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(LengthOffset), (uint)bytes.Length);
        }

        return bytes;
    }

    /// <summary>Appends a big-endian word.</summary>
    /// <param name="stream">The output bytes.</param>
    /// <param name="value">The word.</param>
    private static void WriteWord(List<byte> stream, int value)
    {
        stream.Add((byte)(value >> ByteBits));
        stream.Add((byte)value);
    }

    /// <summary>Creates the decoder's description of the picture.</summary>
    /// <param name="options">The stream description.</param>
    /// <returns>The picture parameters.</returns>
    private static JpegXsPicture CreatePicture(JpegXsTestOptions options) => new(
        new ImageSize(options.Width, options.Height),
        0,
        0,
        options.SliceHeight,
        options.Components,
        new JpegXsCoding(options.Precision, 0, 0, options.Transform, options.Horizontal, options.Vertical, options.Flags));

    /// <summary>Writes the 24-byte picture header body.</summary>
    /// <param name="stream">The output bytes.</param>
    /// <param name="options">The stream description.</param>
    private static void WritePicture(List<byte> stream, JpegXsTestOptions options)
    {
        stream.AddRange(new byte[PictureBytes]);
        var body = stream.Count - PictureBytes;
        var span = CollectionsMarshal.AsSpan(stream);
        BinaryPrimitives.WriteUInt16BigEndian(span[(body + BodyWidth)..], (ushort)options.Width);
        BinaryPrimitives.WriteUInt16BigEndian(span[(body + BodyHeight)..], (ushort)options.Height);
        BinaryPrimitives.WriteUInt16BigEndian(span[(body + BodySliceHeight)..], (ushort)options.SliceHeight);
        span[body + BodyComponents] = (byte)options.Components;
        span[body + BodyCoefficientGroup] = GroupSize;
        span[body + BodySignificanceGroup] = SignificanceSize;
        span[body + BodyPrecision] = (byte)options.Precision;
        span[body + BodyPlaneCount] = GroupSize;
        span[body + BodyTransform] = (byte)options.Transform;
        span[body + BodyDecomposition] = (byte)((options.Horizontal << NibbleBits) | options.Vertical);
        span[body + BodyFlags] = options.Flags;
    }

    /// <summary>Writes every slice with its precincts.</summary>
    /// <param name="stream">The output bytes.</param>
    /// <param name="options">The stream description.</param>
    /// <param name="picture">The picture parameters.</param>
    /// <param name="bandCount">The bands in one component.</param>
    private static void WriteSlices(List<byte> stream, JpegXsTestOptions options, in JpegXsPicture picture, int bandCount)
    {
        var bands = new JpegXsBand[bandCount];
        JpegXsWavelet.Build(picture, bands, new ImageSize[JpegXsWavelet.MaximumStages]);
        var rowHeight = 1 << options.Vertical;
        var rows = (options.Height + rowHeight - 1) / rowHeight;
        var slice = 0;
        for (var row = 0; row < rows; row++)
        {
            if (row % options.SliceHeight == 0)
            {
                WriteWord(stream, SliceMarker);
                WriteWord(stream, SliceHeaderLength);
                WriteWord(stream, slice);
                slice++;
            }

            WritePrecinct(stream, options, bands, row);
        }
    }

    /// <summary>Writes one precinct header and payload.</summary>
    /// <param name="stream">The output bytes.</param>
    /// <param name="options">The stream description.</param>
    /// <param name="bands">The band rectangles.</param>
    /// <param name="row">The precinct row.</param>
    private static void WritePrecinct(List<byte> stream, JpegXsTestOptions options, JpegXsBand[] bands, int row)
    {
        var payload = BuildPayload(options, bands, row);
        stream.Add((byte)(payload.Length >> ThreeByteShift));
        stream.Add((byte)(payload.Length >> ByteBits));
        stream.Add((byte)payload.Length);
        stream.Add((byte)options.Quantization);
        stream.Add(0);
        var modes = new BitList();
        var mode = row == options.PredictionPrecinct ? 1 : 0;
        for (var index = 0; index < bands.Length * options.Components; index++)
        {
            modes.Write(mode, ModeBits);
        }

        stream.AddRange(modes.ToBytes());
        stream.AddRange(payload);
    }

    /// <summary>Builds the packets of one precinct.</summary>
    /// <param name="options">The stream description.</param>
    /// <param name="bands">The band rectangles.</param>
    /// <param name="row">The precinct row.</param>
    /// <returns>The payload bytes.</returns>
    private static byte[] BuildPayload(JpegXsTestOptions options, JpegXsBand[] bands, int row)
    {
        var payload = new List<byte>();
        var firstBands = options.Horizontal - options.Vertical + 1;
        WritePacket(payload, options, bands, row, new(0, firstBands, 0));
        for (var band = firstBands; band < bands.Length; band++)
        {
            WritePacket(payload, options, bands, row, new(band, 1, 0));
        }

        if (options.Vertical == JpegXsHeader.MaximumVertical)
        {
            for (var band = bands.Length - SplitBands; band < bands.Length; band++)
            {
                WritePacket(payload, options, bands, row, new(band, 1, 1));
            }
        }

        return [.. payload];
    }

    /// <summary>Writes one packet unless its first band has no such line.</summary>
    /// <param name="payload">The precinct payload.</param>
    /// <param name="options">The stream description.</param>
    /// <param name="bands">The band rectangles.</param>
    /// <param name="row">The precinct row.</param>
    /// <param name="packetBands">The bands and line of the packet.</param>
    private static void WritePacket(List<byte> payload, JpegXsTestOptions options, JpegXsBand[] bands, int row, JpegXsPacketBands packetBands)
    {
        var first = bands[packetBands.Start];
        if ((row * first.RowsPerPrecinct) + packetBands.Line >= first.Height)
        {
            return;
        }

        var counts = new BitList();
        var data = new BitList();
        var signs = new BitList();
        var separateSigns = (options.Flags & SeparateSignFlag) != 0;
        for (var band = packetBands.Start; band < packetBands.End; band++)
        {
            var groups = (bands[band].Width + GroupSize - 1) / GroupSize;
            for (var group = 0; group < groups * options.Components; group++)
            {
                WriteGroup(options, separateSigns, counts, data, signs);
            }
        }

        var longHeader = (options.Flags & LongHeaderFlag) != 0 || options.Width * options.Components >= LongHeaderWidth;
        var header = new BitList();
        header.Write(options.Raw ? 1 : 0, 1);
        header.Write(data.ByteCount, longHeader ? LongLengthBits : ShortDataBits);
        header.Write(counts.ByteCount, longHeader ? LongLengthBits : ShortCountBits);
        header.Write(signs.ByteCount, longHeader ? LongSignBits : ShortSignBits);
        payload.AddRange(header.ToBytes());
        payload.AddRange(counts.ToBytes());
        payload.AddRange(data.ToBytes());
        payload.AddRange(signs.ToBytes());
    }

    /// <summary>Writes the count, data and sign bits of one coefficient group.</summary>
    /// <param name="options">The stream description.</param>
    /// <param name="separateSigns">Whether signs are coded apart from the data.</param>
    /// <param name="counts">The count subpacket.</param>
    /// <param name="data">The data subpacket.</param>
    /// <param name="signs">The sign subpacket.</param>
    private static void WriteGroup(JpegXsTestOptions options, bool separateSigns, BitList counts, BitList data, BitList signs)
    {
        var truncation = options.Quantization;
        if (options.Raw)
        {
            counts.Write(options.Dense ? truncation + 1 : truncation, NibbleBits);
        }
        else if (options.Dense)
        {
            counts.Write(1, 1);
            counts.Write(0, 1);
        }
        else
        {
            counts.Write(0, 1);
        }

        if (!options.Dense)
        {
            return;
        }

        if (!separateSigns)
        {
            data.Write(AllSet, GroupSize);
        }

        data.Write(AllSet, GroupSize);
        if (separateSigns)
        {
            signs.Write(AllSet, GroupSize);
        }
    }

    /// <summary>Accumulates bits, most significant first.</summary>
    private sealed class BitList
    {
        /// <summary>The high bit of a byte.</summary>
        private const int HighBit = 0x80;

        /// <summary>The written bits.</summary>
        private readonly List<bool> _bits = [];

        /// <summary>Gets the number of bytes needed for the bits.</summary>
        public int ByteCount => (_bits.Count + ByteBits - 1) / ByteBits;

        /// <summary>Appends bits.</summary>
        /// <param name="value">The value.</param>
        /// <param name="count">The number of low bits.</param>
        public void Write(int value, int count)
        {
            for (var bit = count - 1; bit >= 0; bit--)
            {
                _bits.Add(((value >> bit) & 1) != 0);
            }
        }

        /// <summary>Packs the bits into bytes, padding with zeros.</summary>
        /// <returns>The packed bytes.</returns>
        public byte[] ToBytes()
        {
            var bytes = new byte[ByteCount];
            for (var index = 0; index < _bits.Count; index++)
            {
                if (_bits[index])
                {
                    bytes[index / ByteBits] |= (byte)(HighBit >> (index % ByteBits));
                }
            }

            return bytes;
        }
    }
}
