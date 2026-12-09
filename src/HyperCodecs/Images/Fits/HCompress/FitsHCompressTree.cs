// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Fits;

/// <summary>Reads and writes the raw and quadtree modes of each HCOMPRESS bitplane.</summary>
internal static class FitsHCompressTree
{
    /// <summary>The bitplane indicator for fixed Huffman quadtree coding.</summary>
    private const uint TreeMode = 0xF;

    /// <summary>Gets space for the leaves and all their successive parent levels.</summary>
    /// <param name="leaves">The largest leaf grid.</param>
    /// <returns>The required length in bytes.</returns>
    internal static int Workspace(ImageSize leaves)
    {
        var (width, height) = leaves;
        var length = 1;
        while (width > 1 || height > 1)
        {
            length = checked(length + (width * height));
            width = FitsHCompressGeometry.Half(width);
            height = FitsHCompressGeometry.Half(height);
        }

        return length;
    }

    /// <summary>Decodes a complete leaf mask grid from one bitplane.</summary>
    /// <param name="reader">The tile's bounded input bitstream.</param>
    /// <param name="leaves">The number of leaf groups along each axis.</param>
    /// <param name="target">The leaf workspace, reused for each level.</param>
    /// <param name="token">Cancels between parent levels.</param>
    /// <returns>Whether to apply the result, or false when the tree is completely empty.</returns>
    /// <exception cref="InvalidDataException">The mode or the bitplane stream is invalid.</exception>
    internal static bool Read(ref MostSignificantBitReader reader, ImageSize leaves, Span<byte> target, CancellationToken token)
    {
        var mode = reader.Read(FitsHCompressMasks.Bits);
        var present = true;
        switch (mode)
        {
            case 0:
            {
                if (reader.BitsLeft < (long)target.Length * FitsHCompressMasks.Bits)
                {
                    throw new InvalidDataException("The raw FITS HCOMPRESS bitplane is truncated.");
                }

                foreach (ref var mask in target)
                {
                    mask = (byte)reader.Read(FitsHCompressMasks.Bits);
                }

                break;
            }

            case TreeMode:
            {
                present = Expand(ref reader, leaves, target, token);
                break;
            }

            default:
            {
                throw new InvalidDataException("The FITS HCOMPRESS tile has an invalid bitplane mode.");
            }
        }

        if (reader.IsOverrun)
        {
            throw new InvalidDataException("The FITS HCOMPRESS bitplane is truncated.");
        }

        return present;
    }

    /// <summary>Writes a plane in whichever representation uses fewer bits.</summary>
    /// <param name="writer">The tile's bitstream.</param>
    /// <param name="leaves">The initial mask dimensions.</param>
    /// <param name="levels">The leaf grid followed by the reusable parent workspace.</param>
    internal static void Write(scoped ref MostSignificantBitWriter writer, ImageSize leaves, scoped Span<byte> levels)
    {
        var raw = levels[..(leaves.Width * leaves.Height)];
        if (raw.Length > 1 && !raw.ContainsAnyExcept((byte)0))
        {
            writer.Write(TreeMode, FitsHCompressMasks.Bits);
            FitsHCompressCodes.Write(ref writer, 0);
            return;
        }

        Span<ImageSize> shapes = stackalloc ImageSize[FitsHCompressGeometry.MaximumLevels];
        var count = FitsHCompressGeometry.Levels(leaves, shapes);
        var encoded = BuildTree(shapes[..count], levels, (long)raw.Length * FitsHCompressMasks.Bits);
        if (encoded != 0)
        {
            writer.Write(TreeMode, FitsHCompressMasks.Bits);
            FitsHCompressCodes.Write(ref writer, levels[encoded - 1]);
            for (var index = encoded - sizeof(short); index >= 0; index--)
            {
                var mask = levels[index];
                if (mask != 0)
                {
                    FitsHCompressCodes.Write(ref writer, mask);
                }
            }

            return;
        }

        writer.Write(0, FitsHCompressMasks.Bits);
        foreach (var mask in raw)
        {
            writer.Write(mask, FitsHCompressMasks.Bits);
        }
    }

    /// <summary>Reads the root and expands child levels in reverse raster order.</summary>
    /// <param name="reader">The bounded bitplane stream.</param>
    /// <param name="leaves">The finest mask grid.</param>
    /// <param name="target">The single reusable grid buffer.</param>
    /// <param name="token">Cancels between levels.</param>
    /// <returns>Whether there is anything to expand.</returns>
    private static bool Expand(ref MostSignificantBitReader reader, ImageSize leaves, Span<byte> target, CancellationToken token)
    {
        var root = FitsHCompressCodes.Read(ref reader);
        if (root == 0)
        {
            return false;
        }

        Span<ImageSize> shapes = stackalloc ImageSize[FitsHCompressGeometry.MaximumLevels];
        var count = FitsHCompressGeometry.Levels(leaves, shapes);
        target[0] = root;
        for (var level = count - 1; level >= 0 && !reader.IsOverrun; level--)
        {
            token.ThrowIfCancellationRequested();
            ExpandLevel(ref reader, shapes[level], target);
        }

        return true;
    }

    /// <summary>Expands one level without overwriting an unvisited parent mask.</summary>
    /// <param name="reader">The remaining Huffman stream.</param>
    /// <param name="size">The size of the child level.</param>
    /// <param name="target">The parent grid at entry and the child grid at exit.</param>
    private static void ExpandLevel(ref MostSignificantBitReader reader, ImageSize size, Span<byte> target)
    {
        const int UpperRowShift = 2;
        const int ByteBits = 8;
        var (width, height) = size;
        var parentWidth = FitsHCompressGeometry.Half(width);
        var pairs = width >> 1;
        for (var y = height - 1; y >= 0; y--)
        {
            var parent = (y >> 1) * parentWidth;
            var row = y * width;
            var shift = (y & 1) == 0 ? UpperRowShift : 0;
            if ((width & 1) != 0)
            {
                var last = target[parent + pairs] >> shift;
                target[row + width - 1] = ReadChild(ref reader, last, FitsHCompressMasks.LowerLeft);
            }

            for (var pair = pairs - 1; pair >= 0; pair--)
            {
                var occupied = target[parent + pair] >> shift;
                var right = ReadChild(ref reader, occupied, FitsHCompressMasks.LowerRight);
                var left = ReadChild(ref reader, occupied, FitsHCompressMasks.LowerLeft);
                BinaryPrimitives.WriteUInt16LittleEndian(target[(row + pair + pair)..], (ushort)((right << ByteBits) | left));
            }
        }
    }

    /// <summary>Reads a child code only when its parent marks it present.</summary>
    /// <param name="reader">The Huffman stream.</param>
    /// <param name="parent">The parent's shifted occupancy mask.</param>
    /// <param name="bit">The child's position in that mask.</param>
    /// <returns>The corresponding child mask, or zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ReadChild(ref MostSignificantBitReader reader, int parent, byte bit) =>
        (parent & bit) != 0 ? FitsHCompressCodes.Read(ref reader) : (byte)0;

    /// <summary>Builds ancestors until the tree is complete or costs as much as the uncompressed bitplane.</summary>
    /// <param name="shapes">The list of grids up to, but not including, the root.</param>
    /// <param name="levels">The consecutive grids starting with the packed leaves.</param>
    /// <param name="limit">The space the raw mode would need.</param>
    /// <returns>The occupied tree length, or zero to select raw mode.</returns>
    private static int BuildTree(ReadOnlySpan<ImageSize> shapes, Span<byte> levels, long limit)
    {
        var offset = 0;
        var cost = 0L;
        foreach (var size in shapes)
        {
            var cells = size.Width * size.Height;
            var children = levels.Slice(offset, cells);
            offset += cells;
            var parents = levels[offset..];
            cost += Reduce(children, parents, size);
            if (cost >= limit)
            {
                return 0;
            }
        }

        return cost + FitsHCompressCodes.Length(levels[offset]) < limit ? offset + 1 : 0;
    }

    /// <summary>Summarizes child masks into parents and counts the child codes actually needed.</summary>
    /// <param name="children">The finer grid.</param>
    /// <param name="parents">The reusable space for the coarser grid.</param>
    /// <param name="size">The dimensions of the finer grid.</param>
    /// <returns>The coded bit length of all nonzero child masks.</returns>
    private static long Reduce(ReadOnlySpan<byte> children, Span<byte> parents, ImageSize size)
    {
        var (width, height) = size;
        var parentWidth = FitsHCompressGeometry.Half(width);
        var cost = 0L;
        for (var y = 0; y < height; y += sizeof(short))
        {
            var upper = children.Slice(y * width, width);
            var lower = y + 1 < height ? children.Slice((y + 1) * width, width) : [];
            cost += ReduceRow(upper, lower, parents[..parentWidth]);
            parents = parents[parentWidth..];
        }

        return cost;
    }

    /// <summary>Reduces two child rows including the bottom and right edges.</summary>
    /// <param name="upper">The upper row.</param>
    /// <param name="lower">The lower row, or empty at the edge.</param>
    /// <param name="parents">The resulting parent masks.</param>
    /// <returns>The bit cost of nonzero child values.</returns>
    private static long ReduceRow(ReadOnlySpan<byte> upper, ReadOnlySpan<byte> lower, Span<byte> parents)
    {
        var cost = 0L;
        for (var x = 0; x < upper.Length; x += sizeof(short))
        {
            var next = x + 1;
            var upperLeft = CountMask(upper[x], FitsHCompressMasks.UpperLeft, ref cost);
            var upperRight = next < upper.Length ? CountMask(upper[next], FitsHCompressMasks.UpperRight, ref cost) : 0;
            var lowerLeft = lower.IsEmpty ? 0 : CountMask(lower[x], FitsHCompressMasks.LowerLeft, ref cost);
            var lowerRight = next < lower.Length ? CountMask(lower[next], FitsHCompressMasks.LowerRight, ref cost) : 0;
            parents[x >> 1] = (byte)(upperLeft | upperRight | lowerLeft | lowerRight);
        }

        return cost;
    }

    /// <summary>Adds the encoded cost of a nonzero mask and marks its position in the parent.</summary>
    /// <param name="value">The child mask.</param>
    /// <param name="bit">The child's occupancy bit in the parent.</param>
    /// <param name="cost">The current bit cost.</param>
    /// <returns>The parent's new bit, or zero for an empty child.</returns>
    private static int CountMask(byte value, byte bit, ref long cost)
    {
        if (value == 0)
        {
            return 0;
        }

        cost += FitsHCompressCodes.Length(value);
        return bit;
    }
}
