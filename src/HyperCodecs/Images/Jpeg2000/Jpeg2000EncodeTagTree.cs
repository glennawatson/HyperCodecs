// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes persistent inclusion and zero-plane tag trees (T.800 B.10.2).</summary>
internal static class Jpeg2000EncodeTagTree
{
    /// <summary>Copies each node's minimum leaf value into the next coarser level.</summary>
    /// <param name="nodes">The leaves followed by rows for their ancestors.</param>
    /// <param name="grid">The full leaf grid.</param>
    /// <param name="levels">The offsets and row strides from leaves to root.</param>
    internal static void Build(Span<Jpeg2000EncodeTagTreeNode> nodes, ImageSize grid, ReadOnlySpan<Jpeg2000TagTreeLevel> levels)
    {
        var height = grid.Height;
        for (var index = 1; index < levels.Length; index++)
        {
            var (start, width) = levels[index - 1];
            var (parent, parentWidth) = levels[index];
            var parentHeight = (height + 1) >> 1;
            nodes.Slice(parent, parentHeight * parentWidth).Fill(new(ushort.MaxValue, 0));
            for (var row = 0; row < height; row++)
            {
                var output = nodes.Slice(parent + ((row >> 1) * parentWidth), parentWidth);
                var input = nodes.Slice(start + (row * width), width);
                MergeRow(input, output);
            }

            height = parentHeight;
        }
    }

    /// <summary>Queries one leaf at a layer threshold, reusing the lower bounds from earlier queries.</summary>
    /// <param name="writer">The packet-header bit writer.</param>
    /// <param name="nodes">The node values and their transmitted lower bounds.</param>
    /// <param name="levels">The offsets and row strides from leaves to root.</param>
    /// <param name="x">The leaf column.</param>
    /// <param name="y">The leaf row.</param>
    /// <param name="limit">The first value excluded from this query.</param>
    internal static void Write(
        scoped ref Jpeg2000EncodePacketHeaderWriter writer,
        scoped Span<Jpeg2000EncodeTagTreeNode> nodes,
        scoped ReadOnlySpan<Jpeg2000TagTreeLevel> levels,
        int x,
        int y,
        int limit)
    {
        var lower = 0;
        for (var shift = levels.Length - 1; shift >= 0; shift--)
        {
            var (offset, width) = levels[shift];
            ref Jpeg2000EncodeTagTreeNode node = ref nodes[offset + ((y >> shift) * width) + (x >> shift)];
            if ((node.State & Jpeg2000TagTree.LayerKnown) != 0)
            {
                lower = node.Value;
                continue;
            }

            lower = Math.Max(lower, node.State);
            var end = Math.Min(limit, node.Value);
            writer.Write(0, end - lower);
            if (end == limit)
            {
                node = node with { State = end };
                return;
            }

            writer.Write(1, 1);
            node = node with { State = Jpeg2000TagTree.LayerKnown | end };
            lower = end;
        }
    }

    /// <summary>Accumulates one row's minimum values in its parent row.</summary>
    /// <param name="input">The child row.</param>
    /// <param name="output">The parent row.</param>
    private static void MergeRow(ReadOnlySpan<Jpeg2000EncodeTagTreeNode> input, Span<Jpeg2000EncodeTagTreeNode> output)
    {
        for (var column = 0; column < input.Length; column++)
        {
            ref Jpeg2000EncodeTagTreeNode parent = ref output[column >> 1];
            parent = parent with { Value = Math.Min(parent.Value, input[column].Value) };
        }
    }
}
