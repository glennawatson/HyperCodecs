// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.Dds;

/// <summary>Decodes the eight unsigned RGBA block modes in the BPTC specification.</summary>
internal static class DdsBc7Decoder
{
    /// <summary>The maximum palette storage, reached by mode 0 with three eight-entry palettes.</summary>
    private const int MaximumColors = 24;

    /// <summary>Opaque alpha at the high byte of a packed pixel.</summary>
    private const uint OpaqueAlpha = 0xFF000000;

    /// <summary>The mode with a single subset and 16 possible weights per texel.</summary>
    private const int FourBitMode = 6;

    /// <summary>Expands one 128-bit block to four rows of RGBA8.</summary>
    /// <param name="source">The complete BC7 block.</param>
    /// <param name="destination">The top-left corner of the output block.</param>
    /// <param name="stride">The row pitch in bytes.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, int stride)
    {
        var prefix = source[0];
        if (prefix == 0)
        {
            // The reserved encoding produces transparent black rather than inheriting prior pixels.
            for (var row = 0; row < DdsBlockDecoder.Edge; row++)
            {
                destination.Slice(row * stride, DdsBlockDecoder.RowBytes).Clear();
            }

            return;
        }

        var modeNumber = BitOperations.TrailingZeroCount((uint)prefix);
        var mode = DdsBc7Mode.Get(modeNumber);
        var bits = BinaryPrimitives.ReadUInt128LittleEndian(source) >> (modeNumber + 1);
        var partition = DdsBc7Bits.Take(ref bits, mode.PartitionBits);
        var rotation = DdsBc7Bits.Take(ref bits, mode.RotationBits);
        var selection = DdsBc7Bits.Take(ref bits, mode.SelectionBits);
        Span<uint> storage = stackalloc uint[DdsBc7Endpoints.MaximumEndpoints];
        var endpoints = storage[..(mode.Subsets + mode.Subsets)];
        endpoints.Fill(mode.AlphaBits == 0 ? OpaqueAlpha : 0);
        DdsBc7Endpoints.Read(ref bits, mode, endpoints);

        if (modeNumber == FourBitMode && DdsBc7Palette.CanShuffle)
        {
            DdsBc7Palette.WriteFourBitBlock(destination, stride, endpoints[0], endpoints[1], (ulong)bits);
            return;
        }

        if (mode.SecondaryBits != 0)
        {
            DecodeDualIndices(destination, stride, endpoints, bits, new(mode.PrimaryBits, mode.SecondaryBits, rotation, selection));
        }
        else
        {
            var flags = DdsBc7Partitions.Get(mode.Subsets, partition);
            DecodeIndices(destination, stride, endpoints, (ulong)bits, new(mode.PrimaryBits, flags));
        }
    }

    /// <summary>Builds a palette for each subset and reads its indices, omitting the high bit at each anchor.</summary>
    /// <param name="destination">The first RGBA output row.</param>
    /// <param name="stride">The row pitch in bytes.</param>
    /// <param name="endpoints">The RGBA endpoint pairs.</param>
    /// <param name="bits">The packed primary indices.</param>
    /// <param name="layout">The index width and packed subset layout.</param>
    private static void DecodeIndices(Span<byte> destination, int stride, ReadOnlySpan<uint> endpoints, ulong bits, IndexLayout layout)
    {
        const int Edge = DdsBlockDecoder.Edge;
        var colors = 1 << layout.Width;
        Span<uint> palette = stackalloc uint[MaximumColors];
        for (var index = 0; index < endpoints.Length; index += sizeof(ushort))
        {
            DdsBc7Palette.Build(palette.Slice(index / sizeof(ushort) * colors, colors), endpoints[index], endpoints[index + 1]);
        }

        var flags = layout.Partition;
        for (var y = 0; y < Edge; y++)
        {
            var row = destination.Slice(y * stride, DdsBlockDecoder.RowBytes);
            for (var x = 0; x < Edge; x++)
            {
                const int AnchorShift = DdsBc7Partitions.AnchorShift;
                var width = layout.Width - (int)((flags >> AnchorShift) & 1);
                var subset = (int)flags & DdsBc7Partitions.SubsetMask;
                var index = TakeIndex(ref bits, width);
                BinaryPrimitives.WriteUInt32LittleEndian(row[(x * ImageSize.PixelBytes)..], palette[(subset * colors) + index]);
                flags >>= DdsBc7Partitions.TexelBits;
            }
        }
    }

    /// <summary>Decodes the separate RGB and alpha index planes used by modes 4 and 5.</summary>
    /// <param name="destination">The first RGBA output row.</param>
    /// <param name="stride">The row pitch in bytes.</param>
    /// <param name="endpoints">The RGBA endpoint pair.</param>
    /// <param name="bits">Both packed index planes.</param>
    /// <param name="layout">The index widths, rotation and plane selection.</param>
    private static void DecodeDualIndices(Span<byte> destination, int stride, ReadOnlySpan<uint> endpoints, UInt128 bits, DualIndexLayout layout)
    {
        const int Edge = DdsBlockDecoder.Edge;
        Span<uint> storage = stackalloc uint[MaximumColors];
        var primary = storage[..(1 << layout.PrimaryWidth)];
        var secondary = storage.Slice(primary.Length, 1 << layout.SecondaryWidth);
        DdsBc7Palette.Build(primary, endpoints[0], endpoints[1]);
        DdsBc7Palette.Build(secondary, endpoints[0], endpoints[1]);
        var first = (ulong)bits;
        var second = (ulong)(bits >> ((layout.PrimaryWidth * DdsBlockDecoder.Pixels) - 1));
        var redGreenBlueMask = layout.SecondaryIsColor == 0 ? ~OpaqueAlpha : OpaqueAlpha;
        for (var y = 0; y < Edge; y++)
        {
            var row = destination.Slice(y * stride, DdsBlockDecoder.RowBytes);
            for (var x = 0; x < Edge; x++)
            {
                var anchor = (x | y) == 0 ? 1 : 0;
                var primaryColor = primary[TakeIndex(ref first, layout.PrimaryWidth - anchor)];
                var secondaryColor = secondary[TakeIndex(ref second, layout.SecondaryWidth - anchor)];
                var color = (primaryColor & redGreenBlueMask) | (secondaryColor & ~redGreenBlueMask);
                BinaryPrimitives.WriteUInt32LittleEndian(row[(x * ImageSize.PixelBytes)..], Rotate(color, layout.Rotation));
            }
        }
    }

    /// <summary>Swaps alpha with the specified colour byte after interpolation.</summary>
    /// <param name="redGreenBlueAlpha">The packed RGBA value.</param>
    /// <param name="rotation">Zero for unchanged, or one through three for red through blue.</param>
    /// <returns>The rotated RGBA value.</returns>
    private static uint Rotate(uint redGreenBlueAlpha, int rotation)
    {
        if (rotation == 0)
        {
            return redGreenBlueAlpha;
        }

        const int AlphaShift = DdsBc7Endpoints.AlphaChannel * DdsBc7Endpoints.ChannelBits;
        var shift = (rotation - 1) * DdsBc7Endpoints.ChannelBits;
        var difference = ((redGreenBlueAlpha >> shift) ^ (redGreenBlueAlpha >> AlphaShift)) & byte.MaxValue;
        return redGreenBlueAlpha ^ (difference << shift) ^ (difference << AlphaShift);
    }

    /// <summary>Reads the next index from one plane.</summary>
    /// <param name="bits">The remaining index bits.</param>
    /// <param name="width">The width of this index, accounting for its subset's anchor.</param>
    /// <returns>The index into the relevant palette.</returns>
    private static int TakeIndex(ref ulong bits, int width)
    {
        var value = (int)bits & ((1 << width) - 1);
        bits >>= width;
        return value;
    }

    /// <summary>Describes a single index plane with one or more subsets.</summary>
    /// <param name="Width">The usual width of one index.</param>
    /// <param name="Partition">The subset and anchor flags.</param>
    private readonly record struct IndexLayout(int Width, ulong Partition);

    /// <summary>Describes two index planes sharing a single subset.</summary>
    /// <param name="PrimaryWidth">The primary index width.</param>
    /// <param name="SecondaryWidth">The secondary index width.</param>
    /// <param name="Rotation">The channel to swap with alpha.</param>
    /// <param name="SecondaryIsColor">Whether the secondary plane encodes colour rather than alpha.</param>
    private readonly record struct DualIndexLayout(int PrimaryWidth, int SecondaryWidth, int Rotation, int SecondaryIsColor);
}
