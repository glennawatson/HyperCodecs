// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Fits;

/// <summary>Decodes integer RICE_1 tiles from FITS Tiled Image Compression section 6.1.</summary>
internal static class FitsRiceDecoder
{
    /// <summary>Decodes one tile to exact big-endian sample bits.</summary>
    /// <param name="source">A bounded compressed tile.</param>
    /// <param name="pixels">The tile's complete output.</param>
    /// <param name="width">The byte width of one sample.</param>
    /// <param name="blockSize">The block length from the image header.</param>
    /// <param name="token">Cancels decoding between blocks.</param>
    /// <exception cref="InvalidDataException">The tile size does not match the data.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> pixels, int width, int blockSize, CancellationToken token)
    {
        var format = FitsRiceFormat.ForWidth(width);
        var bits = new MostSignificantBitReader(source);
        var previous = bits.Read(format.SampleBits);
        var blockBytes = blockSize * width;
        while (!pixels.IsEmpty && !bits.IsOverrun)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(blockBytes, pixels.Length);
            previous = ReadBlock(ref bits, pixels[..count], width, previous, format);
            pixels = pixels[count..];
        }

        if (bits.IsOverrun || bits.BitsLeft >= FitsRiceFormat.ByteBits)
        {
            throw new InvalidDataException("The FITS Rice tile does not match its declared size.");
        }
    }

    /// <summary>Reads a constant, Rice-coded, or full-width block.</summary>
    /// <param name="bits">The tile bitstream.</param>
    /// <param name="pixels">The complete output for this block.</param>
    /// <param name="width">The byte width of one sample.</param>
    /// <param name="previous">The preceding sample, or the initial predictor.</param>
    /// <param name="format">The block framing.</param>
    /// <returns>The last reconstructed sample.</returns>
    /// <exception cref="InvalidDataException">The block parameter is reserved.</exception>
    private static uint ReadBlock(ref MostSignificantBitReader bits, Span<byte> pixels, int width, uint previous, FitsRiceFormat format)
    {
        var marker = bits.Read(format.HeaderBits);
        if (marker > format.Direct)
        {
            throw new InvalidDataException("The FITS Rice block uses a reserved parameter.");
        }

        if (marker == 0)
        {
            FitsSampleStorage.Fill(pixels, width, previous, swap: true);
            return previous;
        }

        var order = (int)marker - 1;
        var direct = marker == format.Direct;
        var mask = format.Mask;
        for (var offset = 0; offset < pixels.Length; offset += width)
        {
            var residual = direct ? bits.Read(format.SampleBits) : ReadResidual(ref bits, order, mask);

            // Unfold the sign and reconstruct the sample modulo the stored width.
            previous = unchecked(previous + ((residual >> 1) ^ (0U - (residual & 1)))) & mask;
            WriteSample(pixels[offset..], width, previous);
        }

        return previous;
    }

    /// <summary>Reads a Rice symbol, rejecting differences wider than the stored sample.</summary>
    /// <param name="bits">The tile bitstream.</param>
    /// <param name="order">The number of remainder bits.</param>
    /// <param name="mask">The maximum folded residual.</param>
    /// <returns>The folded residual.</returns>
    /// <exception cref="InvalidDataException">A quotient is out of range.</exception>
    private static uint ReadResidual(ref MostSignificantBitReader bits, int order, uint mask)
    {
        var value = bits.ReadRice(order);
        if (value > mask)
        {
            throw new InvalidDataException("The FITS Rice tile has an invalid unary quotient.");
        }

        return (uint)value;
    }

    /// <summary>Stores one sample in FITS byte order.</summary>
    /// <param name="bytes">The sample's output position.</param>
    /// <param name="width">The sample width in bytes.</param>
    /// <param name="value">The sample bits.</param>
    private static void WriteSample(Span<byte> bytes, int width, uint value)
    {
        switch (width)
        {
            case sizeof(byte):
            {
                bytes[0] = (byte)value;
                break;
            }

            case sizeof(short):
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
                break;
            }

            default:
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
                break;
            }
        }
    }
}
