// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds a precinct with one original coded block and empty blocks around it.</summary>
internal static class Jpeg2000MultiBlockInput
{
    /// <summary>The Xsiz offset after SOC, SIZ, Lsiz and Rsiz.</summary>
    private const int ImageBounds = sizeof(uint) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The XTsiz offset after the four SIZ image coordinates.</summary>
    private const int TileBounds = ImageBounds + (sizeof(uint) * sizeof(uint));

    /// <summary>The distance from the start of SOT to its packet data.</summary>
    private const int TileHeaderBytes = 14;

    /// <summary>The distance from Psot to the packet data.</summary>
    private const int TileLengthOffset = 8;

    /// <summary>Wraps a zero-decomposition grayscale block at the bottom-right of a larger tile.</summary>
    /// <param name="source">The original single-block reversible codestream.</param>
    /// <param name="grid">The number of code-blocks horizontally and vertically.</param>
    /// <param name="cancellationToken">Cancels constructing the packet.</param>
    /// <returns>The codestream and the location of its only contributing block.</returns>
    internal static Jpeg2000MultiBlockInputSample Build(ReadOnlySpan<byte> source, ImageSize grid, CancellationToken cancellationToken) =>
        Build(source, grid, 0, cancellationToken);

    /// <summary>Wraps the bottom-right block in an image with empty layers before its first inclusion.</summary>
    /// <param name="source">The original single-block reversible codestream.</param>
    /// <param name="grid">The number of code-blocks horizontally and vertically.</param>
    /// <param name="firstLayer">The first layer containing the block.</param>
    /// <param name="cancellationToken">Cancels constructing the packet.</param>
    /// <returns>The codestream and the location of its only contributing block.</returns>
    internal static Jpeg2000MultiBlockInputSample Build(ReadOnlySpan<byte> source, ImageSize grid, int firstLayer, CancellationToken cancellationToken)
    {
        const int LayersIndex = sizeof(ushort);
        var original = Jpeg2000SingleBlockFixture.Read(source, cancellationToken);
        var contribution = original.Contribution;
        var header = WritePacketHeader(grid, original.NominalPlanes, firstLayer, contribution, cancellationToken);
        var x = (grid.Width - 1) * original.BlockSize.Width;
        var y = (grid.Height - 1) * original.BlockSize.Height;
        var size = new ImageSize(x + original.Size.Width, y + original.Size.Height);
        var firstPacket = original.PacketStart + firstLayer;
        var data = new byte[firstPacket + header.Length + contribution.Length + sizeof(ushort)];
        source[..original.PacketStart].CopyTo(data);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(original.Coding + LayersIndex), (ushort)(firstLayer + 1));
        WriteDimensions(data.AsSpan(ImageBounds), size);
        WriteDimensions(data.AsSpan(TileBounds), size);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(original.PacketStart - TileLengthOffset), TileHeaderBytes + firstLayer + header.Length + contribution.Length);
        header.CopyTo(data.AsSpan(firstPacket));
        source.Slice(original.PacketStart + contribution.Offset, contribution.Length).CopyTo(data.AsSpan(firstPacket + header.Length));
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        return new(data, size, x, y, firstPacket);
    }

    /// <summary>Writes the two positive dimensions, keeping both grid origins at zero.</summary>
    /// <param name="fields">The position of the width and height fields.</param>
    /// <param name="size">The size to declare.</param>
    private static void WriteDimensions(Span<byte> fields, ImageSize size)
    {
        BinaryPrimitives.WriteInt32BigEndian(fields, size.Width);
        BinaryPrimitives.WriteInt32BigEndian(fields[sizeof(uint)..], size.Height);
    }

    /// <summary>Writes the Annex B.10 packet header for a precinct that has one included code-block.</summary>
    /// <param name="grid">The block grid.</param>
    /// <param name="nominalPlanes">The QCD depth of the band.</param>
    /// <param name="firstLayer">The first layer containing the block.</param>
    /// <param name="contribution">The already encoded block to put at the end of the grid.</param>
    /// <param name="cancellationToken">Cancels packet construction.</param>
    /// <returns>The packed and stuffed packet header.</returns>
    private static ReadOnlySpan<byte> WritePacketHeader(ImageSize grid, int nominalPlanes, int firstLayer, Jpeg2000Packet contribution, CancellationToken cancellationToken)
    {
        var bits = new Jpeg2000PacketHeaderWriter();
        bits.Write(1, 1);
        var side = Math.Max(grid.Width, grid.Height);
        var root = side == 1 ? 0 : BitOperations.Log2((uint)(side - 1)) + 1;
        bits.Write(0, firstLayer);
        bits.Write(1, 1);
        var visited = new HashSet<Tag> { new(root, 0, 0) };
        var lastX = grid.Width - 1;
        var lastY = grid.Height - 1;
        for (var y = 0; y < grid.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < grid.Width; x++)
            {
                WriteInclusion(bits, visited, root, new(0, x, y), new(0, lastX, lastY));
            }
        }

        bits.Write(0, nominalPlanes - contribution.BitPlanes);
        for (var level = 0; level <= root; level++)
        {
            bits.Write(1, 1);
        }

        var lengthBits = Jpeg2000Packet.InitialLengthBits;
        bits.WriteContribution(contribution.Passes, contribution.Length, ref lengthBits);
        return bits.Complete();
    }

    /// <summary>Writes only new ancestors on the searched leaf's path.</summary>
    /// <param name="bits">The packet header writer.</param>
    /// <param name="visited">The nodes whose truth values were already written.</param>
    /// <param name="root">The depth of the root above the leaf grid.</param>
    /// <param name="leaf">The code-block being queried.</param>
    /// <param name="includedLeaf">The only included code-block.</param>
    private static void WriteInclusion(Jpeg2000PacketHeaderWriter bits, HashSet<Tag> visited, int root, Tag leaf, Tag includedLeaf)
    {
        for (var level = root; level >= 0; level--)
        {
            var tag = new Tag(level, leaf.X >> level, leaf.Y >> level);
            var included = tag.X == includedLeaf.X >> level && tag.Y == includedLeaf.Y >> level;
            if (visited.Add(tag))
            {
                bits.Write(included ? 1 : 0, 1);
            }

            if (!included)
            {
                return;
            }
        }
    }

    /// <summary>Identifies an inclusion tag tree node.</summary>
    /// <param name="Level">The node's depth counted upward from the leaves.</param>
    /// <param name="X">The column within the level.</param>
    /// <param name="Y">The row within the level.</param>
    private readonly record struct Tag(int Level, int X, int Y);
}
