// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Dds;

/// <summary>Writes the one-subset RGBA layout (mode 6) in BPTC Table.M.</summary>
internal static class DdsBc7Encoder
{
    /// <summary>The mode 6 unary prefix, including all six leading zero bits.</summary>
    private const uint Mode = 0b01000000;

    /// <summary>The width of the prefix and of each endpoint component before its P-bit.</summary>
    private const int ComponentBits = 7;

    /// <summary>The width of each normal texel index.</summary>
    private const int IndexBits = 4;

    /// <summary>The greatest index in the palette.</summary>
    private const int LastIndex = (1 << IndexBits) - 1;

    /// <summary>The first index with an anchor-incompatible upper bit.</summary>
    private const int AnchorLimit = 1 << (IndexBits - 1);

    /// <summary>The first bit of the index plane, after the prefix, endpoints and P-bits.</summary>
    private const int IndexOffset = ComponentBits + (ImageSize.PixelBytes * sizeof(ushort) * ComponentBits) + sizeof(ushort);

    /// <summary>Writes a complete BC7 block from sixteen tightly packed RGBA pixels.</summary>
    /// <param name="pixels">The source pixels, including replicated edges where needed.</param>
    /// <param name="destination">Storage for the sixteen encoded bytes.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, Span<byte> destination)
    {
        var start = BinaryPrimitives.ReadUInt32LittleEndian(pixels);
        var first = Farthest(pixels, start);
        var second = first == start ? first : Farthest(pixels, first);
        first = Quantize(first);
        second = Quantize(second);
        var indices = first == second ? 0 : SelectIndices(pixels, first, second);
        var reverse = (indices & AnchorLimit) != 0;
        var endpoints = PackEndpoints(reverse ? second : first, reverse ? first : second);
        indices = reverse ? ~indices : indices;

        // The anchor omits bit three. All other indices remain four bits wide.
        var reduced = ((indices >> IndexBits) << (IndexBits - 1)) | (indices & (AnchorLimit - 1));
        var block = endpoints | ((UInt128)reduced << IndexOffset);
        BinaryPrimitives.WriteUInt128LittleEndian(destination, block);
    }

    /// <summary>Finds a coherent colour endpoint even when channels vary in opposite directions.</summary>
    /// <param name="pixels">The sixteen input pixels.</param>
    /// <param name="start">The origin of the distance search.</param>
    /// <returns>The packed pixel with the largest squared RGBA distance from the origin.</returns>
    private static uint Farthest(ReadOnlySpan<byte> pixels, uint start)
    {
        var origin = Unpack(start);
        var best = start;
        var distance = 0;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = BinaryPrimitives.ReadUInt32LittleEndian(pixels[offset..]);
            var delta = Unpack(pixel) - origin;
            var candidate = Vector128.Dot(delta, delta);
            if (candidate <= distance)
            {
                continue;
            }

            distance = candidate;
            best = pixel;
        }

        return best;
    }

    /// <summary>Rounds each channel to the nearest value with one common least-significant bit.</summary>
    /// <param name="value">The packed RGBA endpoint.</param>
    /// <returns>The quantized endpoint.</returns>
    private static uint Quantize(uint value)
    {
        const uint LowBits = 0x01010101;
        var low = value & LowBits;

        // Preserve fully opaque or fully transparent endpoints. Otherwise prefer the majority parity.
        var alpha = (byte)(value >> (DdsBc7Endpoints.AlphaChannel * DdsBc7Endpoints.ChannelBits));
        var odd = alpha is 0 or byte.MaxValue ? (alpha & 1) != 0 : System.Numerics.BitOperations.PopCount(low) >= sizeof(ushort);
        return odd ? value | LowBits : value & ~LowBits;
    }

    /// <summary>Projects each pixel onto the endpoint line and selects a four-bit weight.</summary>
    /// <param name="pixels">The sixteen input pixels.</param>
    /// <param name="first">The first quantized endpoint.</param>
    /// <param name="second">The second quantized endpoint.</param>
    /// <returns>The packed indices before removing the anchor bit.</returns>
    private static ulong SelectIndices(ReadOnlySpan<byte> pixels, uint first, uint second)
    {
        var start = Unpack(first);
        var direction = Unpack(second) - start;
        var scale = LastIndex / (float)Vector128.Dot(direction, direction);
        ulong indices = 0;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = Unpack(BinaryPrimitives.ReadUInt32LittleEndian(pixels[offset..]));
            var projection = Vector128.Dot(pixel - start, direction);
            const float Round = 0.5F;
            var index = Math.Clamp((int)((projection * scale) + Round), 0, LastIndex);
            indices |= (ulong)index << offset;
        }

        return indices;
    }

    /// <summary>Packs the mode, component pairs and one P-bit per endpoint in wire order.</summary>
    /// <param name="first">The first quantized endpoint.</param>
    /// <param name="second">The second quantized endpoint.</param>
    /// <returns>The block bits before the index plane.</returns>
    private static UInt128 PackEndpoints(uint first, uint second)
    {
        const int ByteBits = DdsBc7Endpoints.ChannelBits;
        const int PBitOffset = IndexOffset - sizeof(ushort);
        const int ValuesPerChannel = sizeof(ushort);
        var block = Mode | ((UInt128)(first & 1) << PBitOffset) | ((UInt128)(second & 1) << (PBitOffset + 1));
        var offset = ComponentBits;
        for (var channel = 0; channel < ImageSize.PixelBytes; channel++)
        {
            var shift = channel * ByteBits;
            block |= (UInt128)((byte)(first >> shift) >> 1) << offset;
            block |= (UInt128)((byte)(second >> shift) >> 1) << (offset + ComponentBits);
            offset += ComponentBits * ValuesPerChannel;
        }

        return block;
    }

    /// <summary>Expands a packed pixel to four integer lanes for the distance and projection math.</summary>
    /// <param name="rgba">The packed RGBA pixel.</param>
    /// <returns>The four RGBA components.</returns>
    private static Vector128<int> Unpack(uint rgba)
    {
        const int ByteBits = DdsBc7Endpoints.ChannelBits;
        return BitConverter.IsLittleEndian
            ? Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(rgba).AsByte())).AsInt32()
            : Vector128.Create((byte)rgba, (byte)(rgba >> ByteBits), (byte)(rgba >> (ByteBits + ByteBits)), (int)(rgba >> (ByteBits * DdsBc7Endpoints.AlphaChannel)));
    }
}
