// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads interleaved or separate TIFF components without rearranging the samples.</summary>
/// <param name="data">The segment's planes, stored one after another.</param>
/// <param name="layout">The numerical and color interpretation of the page.</param>
/// <param name="planeBytes">The size of one decoded plane.</param>
/// <param name="rowOffset">The byte offset of the current row within each plane.</param>
/// <param name="conversion">The precision rule for converting samples to bytes.</param>
internal readonly ref struct TiffSampleReader(ReadOnlySpan<byte> data, TiffSampleLayout layout, int planeBytes, int rowOffset, TiffRasterConversion conversion)
{
    /// <summary>The packed data for all component planes of the segment.</summary>
    private readonly ReadOnlySpan<byte> _data = data;

    /// <summary>Gets the precision rule used for sample and colour arithmetic.</summary>
    internal TiffRasterConversion Conversion { get; } = conversion;

    /// <summary>Reads a sample without rescaling an index or signed CIELAB value.</summary>
    /// <param name="x">The column within the segment.</param>
    /// <param name="channel">The sample index within a pixel.</param>
    /// <returns>The stored bit pattern, widened to 32 bits.</returns>
    internal uint Raw(int x, int channel)
    {
        var start = rowOffset + (layout.Planar ? channel * planeBytes : 0);
        var slot = layout.Planar ? x : (x * (long)layout.Samples) + channel;
        var bit = slot * layout.Bits;
        var bytes = _data[(start + (int)(bit / TiffSampleLayout.ByteBits))..];
        return layout.Bits switch
        {
            TiffSampleLayout.ByteBits => bytes[0],
            TiffSampleLayout.ShortBits => layout.LittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes),
            TiffSampleLayout.LongBits => layout.LittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes),
            _ => ExtractPacked(bytes[0], bit),
        };
    }

    /// <summary>Reads a numerical sample as an 8-bit channel.</summary>
    /// <param name="x">The column within the segment.</param>
    /// <param name="channel">The sample index within a pixel.</param>
    /// <returns>The normalized sample from 0 through 255.</returns>
    internal byte Channel(int x, int channel)
    {
        var raw = Raw(x, channel);
        return layout.Format == TiffSampleLayout.FloatingPoint
            ? ScaleFloat(raw)
            : ScaleInteger(raw);
    }

    /// <summary>Clamps and quantizes a floating-point channel in the unit interval.</summary>
    /// <param name="value">The IEEE binary32 bits.</param>
    /// <returns>The normalized channel, with NaN interpreted as zero.</returns>
    private static byte ScaleFloat(uint value)
    {
        var sample = BitConverter.UInt32BitsToSingle(value);
        return float.IsNaN(sample) ? (byte)0 : (byte)MathF.Round(Math.Clamp(sample, 0, 1) * byte.MaxValue);
    }

    /// <summary>Reading packed samples uses the highest bits of each byte first.</summary>
    /// <param name="value">The byte that contains the sample.</param>
    /// <param name="bit">The bit position of the start of the sample.</param>
    /// <returns>The extracted sample.</returns>
    private uint ExtractPacked(byte value, long bit)
    {
        var shift = TiffSampleLayout.ByteBits - layout.Bits - (int)(bit % TiffSampleLayout.ByteBits);
        return (uint)(value >> shift) & ((1U << layout.Bits) - 1);
    }

    /// <summary>Maps the integer representation's full range to 0 through 255.</summary>
    /// <param name="value">The original sample bits.</param>
    /// <returns>The normalized channel.</returns>
    private byte ScaleInteger(uint value)
    {
        if (Conversion == TiffRasterConversion.Truncate && layout is { Bits: TiffSampleLayout.ShortBits, Format: TiffSampleLayout.UnsignedInteger })
        {
            return (byte)(value >> TiffSampleLayout.ByteBits);
        }

        const int Half = 2;
        var maximum = layout.Bits == TiffSampleLayout.LongBits ? uint.MaxValue : (1U << layout.Bits) - 1;
        if (layout.Format == TiffSampleLayout.SignedInteger)
        {
            value ^= 1U << (layout.Bits - 1);
        }

        return (byte)(((value * (ulong)byte.MaxValue) + (maximum / Half)) / maximum);
    }
}
