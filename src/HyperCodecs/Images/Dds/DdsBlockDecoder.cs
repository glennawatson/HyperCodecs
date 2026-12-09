// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Dds;

/// <summary>Expands one block-compressed texture block to packed RGBA8.</summary>
internal static class DdsBlockDecoder
{
    /// <summary>The width and height of one BC block in pixels.</summary>
    internal const int Edge = 4;

    /// <summary>The number of decoded RGBA8 pixels.</summary>
    internal const int Pixels = Edge * Edge;

    /// <summary>The number of bytes in the decoded block.</summary>
    internal const int DecodedLength = Pixels * ImageSize.PixelBytes;

    /// <summary>The number of bytes in a row of four decoded pixels.</summary>
    internal const int RowBytes = Edge * ImageSize.PixelBytes;

    /// <summary>The number of bytes in one BC1 colour block.</summary>
    internal const int ColorBlockLength = 8;

    /// <summary>The shift between consecutive two-bit palette indices.</summary>
    internal const int ColorIndexBits = 2;

    /// <summary>The number of bits in a BC2 alpha sample.</summary>
    internal const int NibbleBits = 4;

    /// <summary>The maximum BC2 alpha sample.</summary>
    internal const int NibbleMaximum = 0xF;

    /// <summary>The mask for one colour palette index.</summary>
    private const uint ColorIndexMask = DdsBlockColor.PaletteLength - 1;

    /// <summary>The offsets inside each selected RGBA word.</summary>
    private const uint ShuffleOffsets = 0x03020100;

    /// <summary>Replicates a byte index across a four-byte lane.</summary>
    private const uint ReplicateIndex = 0x01010101;

    /// <summary>Gets whether byte shuffles can look up a complete row in parallel.</summary>
    private static bool CanShuffle => Vector128.IsHardwareAccelerated;

    /// <summary>Returns the number of encoded bytes in a block.</summary>
    /// <param name="format">The BC format.</param>
    /// <returns>Eight or sixteen bytes, or zero for an uncompressed surface.</returns>
    internal static int GetBlockLength(DdsBlockFormat format) => format switch
    {
        DdsBlockFormat.None => 0,
        DdsBlockFormat.Bc1 or DdsBlockFormat.Bc1RedGreenBlue or DdsBlockFormat.Bc4Unsigned or DdsBlockFormat.Bc4Signed => ColorBlockLength,
        _ => ColorBlockLength + ColorBlockLength,
    };

    /// <summary>Decodes the 4×4 block into 64 consecutive bytes.</summary>
    /// <param name="block">The complete BC block.</param>
    /// <param name="redGreenBlueAlpha">Space for sixteen packed RGBA8 pixels.</param>
    /// <param name="format">The BC format.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Decode(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, DdsBlockFormat format) => Decode(block, redGreenBlueAlpha, RowBytes, format);

    /// <summary>Decodes the 4×4 block with a caller-specified distance between destination rows.</summary>
    /// <param name="block">The complete BC block.</param>
    /// <param name="redGreenBlueAlpha">The destination starting at the upper-left pixel of the block.</param>
    /// <param name="stride">The distance in bytes between destination rows.</param>
    /// <param name="format">The BC format.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Decode(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, int stride, DdsBlockFormat format) => Decode(block, redGreenBlueAlpha, stride, format, CanShuffle);

    /// <summary>Decodes the block, choosing whether byte shuffles may look up a row at a time.</summary>
    /// <param name="block">The compressed block.</param>
    /// <param name="redGreenBlueAlpha">The destination of the first row.</param>
    /// <param name="stride">The destination bytes per row.</param>
    /// <param name="format">The block format.</param>
    /// <param name="shuffle">Whether to use vector shuffles.</param>
    internal static void Decode(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, int stride, DdsBlockFormat format, bool shuffle)
    {
        const uint OpaqueColorSpan = (uint)DdsBlockFormat.Bc1RedGreenBlue - (uint)DdsBlockFormat.Bc1;
        if ((uint)format - (uint)DdsBlockFormat.Bc1 <= OpaqueColorSpan)
        {
            DecodeColors(block, redGreenBlueAlpha, stride, format, shuffle);
        }
        else if (format == DdsBlockFormat.Bc2)
        {
            DecodeColors(block[ColorBlockLength..], redGreenBlueAlpha, stride, format, shuffle);
            ApplyExplicitAlpha(block, redGreenBlueAlpha, stride);
        }
        else if (format == DdsBlockFormat.Bc3)
        {
            DecodeColors(block[ColorBlockLength..], redGreenBlueAlpha, stride, format, shuffle);
            ApplyChannel(block, redGreenBlueAlpha, stride, ImageSize.PixelBytes - 1, signed: false, shuffle);
        }
        else if (format == DdsBlockFormat.Bc7)
        {
            DdsBc7Decoder.Decode(block, redGreenBlueAlpha, stride);
        }
        else
        {
            DecodeChannels(block, redGreenBlueAlpha, stride, format, shuffle);
        }
    }

    /// <summary>Expands the BC1-family colour plane from two RGB565 endpoints and sixteen indices.</summary>
    /// <param name="block">The eight encoded colour bytes.</param>
    /// <param name="redGreenBlueAlpha">The destination positioned at this block.</param>
    /// <param name="stride">The distance between destination rows.</param>
    /// <param name="format">Whether the colour plane permits BC1 transparency.</param>
    /// <param name="shuffle">Whether to use vector shuffles.</param>
    private static void DecodeColors(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, int stride, DdsBlockFormat format, bool shuffle)
    {
        Span<uint> palette = stackalloc uint[DdsBlockColor.PaletteLength];
        DdsBlockColor.BuildPalette(BinaryPrimitives.ReadUInt16LittleEndian(block), BinaryPrimitives.ReadUInt16LittleEndian(block[sizeof(ushort)..]), format, palette);
        var indices = BinaryPrimitives.ReadUInt32LittleEndian(block[sizeof(uint)..]);
        if (shuffle)
        {
            ShuffleColors(indices, palette, redGreenBlueAlpha, stride);
            return;
        }

        for (var row = 0; row < Edge; row++)
        {
            var output = redGreenBlueAlpha.Slice(row * stride, RowBytes);
            for (var column = 0; column < Edge; column++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(output[(column * ImageSize.PixelBytes)..], palette[(int)(indices & ColorIndexMask)]);
                indices >>= ColorIndexBits;
            }
        }
    }

    /// <summary>Uses a byte shuffle to expand the four colour indices of each row at once.</summary>
    /// <param name="indices">The little-endian index bits.</param>
    /// <param name="palette">Four packed RGBA pixels.</param>
    /// <param name="redGreenBlueAlpha">The destination for the four rows.</param>
    /// <param name="stride">The distance between destination rows.</param>
    private static void ShuffleColors(uint indices, ReadOnlySpan<uint> palette, Span<byte> redGreenBlueAlpha, int stride)
    {
        var colors = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(palette)).AsByte();
        var offsets = Vector128.Create(ShuffleOffsets);
        var multiplier = Vector128.Create(ReplicateIndex * ImageSize.PixelBytes);
        var mask = Vector128.Create(ColorIndexMask);
        for (var row = 0; row < Edge; row++)
        {
            var shifts = Vector128.Create(indices, indices >> ColorIndexBits, indices >> (ColorIndexBits + ColorIndexBits), indices >> (DdsBlockColor.ByteBits - ColorIndexBits));
            var lookup = (offsets + ((shifts & mask) * multiplier)).AsByte();
            Vector128.Shuffle(colors, lookup).StoreUnsafe(ref MemoryMarshal.GetReference(redGreenBlueAlpha), (nuint)(row * stride));
            indices >>= DdsBlockColor.ByteBits;
        }
    }

    /// <summary>Expands and applies the sixteen explicit alpha samples specified by BC2.</summary>
    /// <param name="block">The eight encoded alpha bytes.</param>
    /// <param name="redGreenBlueAlpha">The destination with its colour plane filled.</param>
    /// <param name="stride">The distance between destination rows.</param>
    private static void ApplyExplicitAlpha(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, int stride)
    {
        var alpha = BinaryPrimitives.ReadUInt64LittleEndian(block);
        for (var row = 0; row < Edge; row++)
        {
            for (var column = 0; column < Edge; column++)
            {
                var nibble = (byte)(alpha & NibbleMaximum);
                redGreenBlueAlpha[(row * stride) + (column * ImageSize.PixelBytes) + (ImageSize.PixelBytes - 1)] = (byte)((nibble << NibbleBits) | nibble);
                alpha >>= NibbleBits;
            }
        }
    }

    /// <summary>Decodes the BC4 red channel and BC5 red and green channels with opaque alpha.</summary>
    /// <param name="block">The complete BC4 or BC5 block.</param>
    /// <param name="redGreenBlueAlpha">The destination for the decoded block.</param>
    /// <param name="stride">The distance between destination rows.</param>
    /// <param name="format">The channel count and numeric representation.</param>
    /// <param name="shuffle">Whether to use vector shuffles.</param>
    private static void DecodeChannels(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, int stride, DdsBlockFormat format, bool shuffle)
    {
        ReadOnlySpan<byte> opaqueBlack = [0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue];
        for (var row = 0; row < Edge; row++)
        {
            opaqueBlack.CopyTo(redGreenBlueAlpha[(row * stride)..]);
        }

        var signed = format is DdsBlockFormat.Bc4Signed or DdsBlockFormat.Bc5Signed;
        ApplyChannel(block, redGreenBlueAlpha, stride, 0, signed, shuffle);
        if (format is DdsBlockFormat.Bc5Unsigned or DdsBlockFormat.Bc5Signed)
        {
            ApplyChannel(block[DdsBlockChannel.BlockLength..], redGreenBlueAlpha, stride, 1, signed, shuffle);
        }
    }

    /// <summary>Writes the channel selected by the sixteen three-bit indices.</summary>
    /// <param name="block">An encoded channel block.</param>
    /// <param name="redGreenBlueAlpha">The destination for the decoded block.</param>
    /// <param name="stride">The distance between destination rows.</param>
    /// <param name="channel">The byte offset inside an RGBA pixel.</param>
    /// <param name="signed">Whether the encoded channel is signed.</param>
    /// <param name="shuffle">Whether to use vector shuffles.</param>
    private static void ApplyChannel(ReadOnlySpan<byte> block, Span<byte> redGreenBlueAlpha, int stride, int channel, bool signed, bool shuffle)
    {
        Span<byte> palette = stackalloc byte[DdsBlockChannel.PaletteLength];
        DdsBlockChannel.BuildPalette(block, signed, palette);
        var indices = DdsBlockChannel.ReadIndices(block);
        if (shuffle)
        {
            ShuffleChannel(indices, palette, redGreenBlueAlpha, stride, channel);
            return;
        }

        for (var row = 0; row < Edge; row++)
        {
            for (var column = 0; column < Edge; column++)
            {
                redGreenBlueAlpha[(row * stride) + (column * ImageSize.PixelBytes) + channel] = palette[(int)(indices & DdsBlockChannel.IndexMask)];
                indices >>= DdsBlockChannel.IndexBits;
            }
        }
    }

    /// <summary>Looks up and inserts four channel values per destination row.</summary>
    /// <param name="indices">The packed three-bit selectors.</param>
    /// <param name="palette">The eight possible channel values.</param>
    /// <param name="redGreenBlueAlpha">The destination starting at the block's first pixel.</param>
    /// <param name="stride">The distance between destination rows.</param>
    /// <param name="channel">The byte offset within an RGBA pixel.</param>
    private static void ShuffleChannel(ulong indices, ReadOnlySpan<byte> palette, Span<byte> redGreenBlueAlpha, int stride, int channel)
    {
        const int bits = DdsBlockChannel.IndexBits;
        var mask = Vector128.Create((uint)DdsBlockChannel.IndexMask);
        var repeat = Vector128.Create(ReplicateIndex);
        var target = Vector128.Create((uint)byte.MaxValue << (channel * DdsBlockColor.ByteBits)).AsByte();
        var values = Vector128.CreateScalar(BinaryPrimitives.ReadUInt64LittleEndian(palette)).AsByte();
        ref var destination = ref MemoryMarshal.GetReference(redGreenBlueAlpha);
        for (var row = 0; row < Edge; row++)
        {
            var offset = (nuint)(row * stride);
            var lanes = Vector128.Create((uint)indices, (uint)(indices >> bits), (uint)(indices >> (bits + bits)), (uint)(indices >> (bits * (Edge - 1))));
            var samples = Vector128.Shuffle(values, ((lanes & mask) * repeat).AsByte());
            var current = Vector128.LoadUnsafe(ref destination, offset);
            Vector128.ConditionalSelect(target, samples, current).StoreUnsafe(ref destination, offset);
            indices >>= bits * Edge;
        }
    }
}
