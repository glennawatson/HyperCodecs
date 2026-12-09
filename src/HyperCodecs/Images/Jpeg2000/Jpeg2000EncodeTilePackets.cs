// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Stages each active code-block once in resolution, component and raster precinct order.</summary>
internal static class Jpeg2000EncodeTilePackets
{
    /// <summary>Bounds the worst-case MQ payload per coefficient over all significant planes.</summary>
    private const int BytesPerSample = 64;

    /// <summary>Bounds the scratch dummy and termination bytes for one segment.</summary>
    private const int TerminationBytes = 4;

    /// <summary>Stages the packets for independently sampled and quantized component tiles.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="planes">The packed quantized coefficient planes.</param>
    /// <param name="components">The component tile geometries and quantizer offsets.</param>
    /// <param name="plan">The common decomposition and packet layout.</param>
    /// <param name="quantization">The consecutive component quantization tables.</param>
    /// <param name="storage">Reusable packet storage.</param>
    /// <param name="token">Cancels between resolutions and code-blocks.</param>
    internal static void PreparePlanar<T>(
        scoped ReadOnlySpan<T> planes,
        scoped ReadOnlySpan<Jpeg2000EncodeTilePacketsComponentTile> components,
        in Jpeg2000EncodeTilePacketsPlan plan,
        scoped ReadOnlySpan<byte> quantization,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Span<Jpeg2000TileBand> bands = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        var tracksGroups = plan.TracksGroups;
        for (var level = 0; level <= plan.Levels; level++)
        {
            token.ThrowIfCancellationRequested();
            foreach (ref readonly Jpeg2000EncodeTilePacketsComponentTile component in components)
            {
                var resolution = component.Bounds.Reduce(plan.Levels - level);
                var layout = GetPartition(resolution, level, component.Bounds.Size.Width, plan);
                if (tracksGroups)
                {
                    storage.AddGroup(layout.Grid, component.Spacing);
                }

                if (layout.Grid.Count.Width == 0)
                {
                    continue;
                }

                if (component.IsZero)
                {
                    // Zero remains zero under either wavelet and quantizer, but each precinct still has a packet.
                    _ = storage.Packets.ReserveCleared(layout.Grid.Count.Width * layout.Grid.Count.Height);
                    continue;
                }

                var count = Jpeg2000Subbands.Prepare(resolution, level, quantization[component.Quantizer..], layout.BlockSize, bands);
                PrepareComponent(planes[component.Offset..], bands[..count], layout, ref storage, token);
            }
        }
    }

    /// <summary>Prepares a tile's codewords and their packet addresses in Annex B.12.1 order.</summary>
    /// <param name="planes">The packed quantized coefficient planes in component order.</param>
    /// <param name="bounds">The absolute tile rectangle.</param>
    /// <param name="plan">The wavelet, precinct and quality-layer settings.</param>
    /// <param name="quantization">The QCD payload.</param>
    /// <param name="storage">The reusable tile packet workspace.</param>
    /// <param name="token">Cancels traversing resolutions and code-blocks.</param>
    internal static void Prepare(
        scoped ReadOnlySpan<short> planes,
        Jpeg2000Bounds bounds,
        in Jpeg2000EncodeTilePacketsPlan plan,
        scoped ReadOnlySpan<byte> quantization,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        var stride = bounds.Size.Width;
        var area = stride * bounds.Size.Height;
        var tracksGroups = plan.TracksGroups;
        Span<Jpeg2000TileBand> bands = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        for (var level = 0; level <= plan.Levels; level++)
        {
            token.ThrowIfCancellationRequested();
            var resolution = bounds.Reduce(plan.Levels - level);
            var layout = GetPartition(resolution, level, stride, plan);
            var count = resolution.HasSamples ? Jpeg2000Subbands.Prepare(resolution, level, quantization, layout.BlockSize, bands) : 0;
            for (var component = 0; component < plan.Components; component++)
            {
                if (tracksGroups)
                {
                    storage.AddGroup(layout.Grid, new(1, 1));
                }

                if (count != 0)
                {
                    PrepareComponent(planes.Slice(component * area, area), bands[..count], layout, ref storage, token);
                }
            }
        }
    }

    /// <summary>Derives the precinct and code-block grids for one resolution.</summary>
    /// <param name="resolution">The absolute bounds of the component resolution.</param>
    /// <param name="level">The resolution index starting at the coarsest.</param>
    /// <param name="stride">The coefficient plane row stride.</param>
    /// <param name="plan">The precinct dimensions and layer count.</param>
    /// <returns>The grids and coefficient layout for this resolution.</returns>
    private static Partition GetPartition(Jpeg2000Bounds resolution, int level, int stride, in Jpeg2000EncodeTilePacketsPlan plan)
    {
        if (!resolution.HasSamples)
        {
            return default;
        }

        var grid = Jpeg2000PrecinctGrid.Create(resolution, plan.Precincts.Get(level));
        var trackPrefixes = plan.Layers > 1 && (plan.Style & Jpeg2000BlockStyle.TerminateEachPass) == 0;
        return new(grid, grid.LimitBlocks(plan.BlockSize, level), stride, new(plan.Style, trackPrefixes));
    }

    /// <summary>Stages all precincts in one tile-component resolution.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="bands">The full subbands at this resolution.</param>
    /// <param name="layout">The precinct grid and effective code-block dimensions.</param>
    /// <param name="storage">The tile-level state and staged codewords.</param>
    /// <param name="token">Cancels between code-blocks.</param>
    private static void PrepareComponent<T>(
        scoped ReadOnlySpan<T> plane,
        scoped ReadOnlySpan<Jpeg2000TileBand> bands,
        in Partition layout,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Span<Jpeg2000TileBand> clipped = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        var grid = layout.Grid;
        for (var row = 0; row < grid.Count.Height; row++)
        {
            for (var column = 0; column < grid.Count.Width; column++)
            {
                Jpeg2000PrecinctBands.Clip(grid.Bounds, grid.Get(column, row), bands, layout.BlockSize, clipped);
                PreparePacket(plane, clipped[..bands.Length], layout, ref storage, token);
            }
        }
    }

    /// <summary>Stages the code-blocks and tag trees for one precinct packet address.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="bands">The clipped precinct subbands.</param>
    /// <param name="layout">The resolution grid and effective block dimensions.</param>
    /// <param name="storage">The tile-level state and staged codewords.</param>
    /// <param name="token">Cancels between code-blocks.</param>
    private static void PreparePacket<T>(
        scoped ReadOnlySpan<T> plane,
        scoped ReadOnlySpan<Jpeg2000TileBand> bands,
        in Partition layout,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var firstBand = storage.Bands.Count;
        var firstBlock = storage.Blocks.Count;
        foreach (ref readonly Jpeg2000TileBand band in bands)
        {
            if (band.Width == 0 || band.Height == 0)
            {
                continue;
            }

            PrepareBand(plane, band, layout, ref storage, token);
        }

        _ = storage.Packets.Append(new(firstBand, storage.Bands.Count - firstBand, firstBlock, storage.Blocks.Count - firstBlock));
    }

    /// <summary>Encodes one clipped code-block grid and initializes that band's two tag trees.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="band">The clipped precinct subband.</param>
    /// <param name="layout">The block dimensions and coding style.</param>
    /// <param name="storage">The tile-level state and staged codewords.</param>
    /// <param name="token">Cancels between code-blocks.</param>
    private static void PrepareBand<T>(
        scoped ReadOnlySpan<T> plane,
        in Jpeg2000TileBand band,
        in Partition layout,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var grid = Jpeg2000Subbands.Grid(band, layout.BlockSize);
        var first = storage.Blocks.Count;
        for (var y = 0; y < grid.Height; y++)
        {
            var row = Jpeg2000Subbands.Row(band, y, layout.BlockSize.Height);
            for (var x = 0; x < grid.Width; x++)
            {
                token.ThrowIfCancellationRequested();
                var block = Jpeg2000Subbands.Block(band, x, row, layout.BlockSize.Width);
                PrepareBlock(plane, block, layout, ref storage, token);
            }
        }

        var nodes = Jpeg2000TagTree.Count(grid);
        var length = nodes + nodes;
        var startNode = storage.Trees.Count;
        var trees = storage.Trees.Tail(length);
        BuildTrees(trees[..nodes], trees[nodes..], storage.Blocks.Items[first..], grid, band.Quantization.BitPlanes);
        storage.Trees.Advance(length);
        _ = storage.Bands.Append(new(grid, first, startNode, nodes, band.Quantization.BitPlanes));
    }

    /// <summary>Stages a code-block and records its initial packet state.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="block">The clipped code-block rectangle.</param>
    /// <param name="layout">The row stride and codeword termination style.</param>
    /// <param name="storage">The tile-level state and staged codewords.</param>
    /// <param name="token">Cancels between planes.</param>
    private static void PrepareBlock<T>(
        scoped ReadOnlySpan<T> plane,
        in Jpeg2000TileBand block,
        in Partition layout,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var start = storage.Segments.Count;
        var planes = (layout.Coding.Style & Jpeg2000HighThroughputCoding.Style) != 0
            ? WriteHighThroughput(plane, layout.Stride, block, ref storage, token)
            : WritePartOne(plane, layout, block, ref storage, token);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(planes, block.Quantization.BitPlanes);
        _ = storage.Blocks.Append(new(start, planes, Jpeg2000Packet.InitialLengthBits));
    }

    /// <summary>Stages codeword fragments indexed by coding pass, excluding the scratch byte at each segment start.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="layout">The source stride and code-block flags.</param>
    /// <param name="block">The clipped code-block geometry and coding parameters.</param>
    /// <param name="storage">The staged codewords and their offsets.</param>
    /// <param name="token">Cancels between bit planes.</param>
    /// <returns>The number of significant magnitude planes.</returns>
    private static int WriteCodewords<T>(
        scoped ReadOnlySpan<T> plane,
        in Partition layout,
        in Jpeg2000TileBand block,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Span<int> lengths = stackalloc int[Jpeg2000EncodeBlock.MaximumPasses];
        var start = storage.Codewords.Count;
        var available = (block.Width * block.Height * BytesPerSample) + (lengths.Length * TerminationBytes);
        var planes = Jpeg2000EncodeCodewords.WriteCodewords(plane, layout.Stride, block, storage.Codewords.Tail(available), lengths, layout.Coding, token);
        var passes = Jpeg2000CodingPasses.Count(planes);
        var offset = start;
        for (var first = 0; first < passes;)
        {
            var count = Jpeg2000CodingPasses.SegmentPasses(layout.Coding.Style, first, passes - first);
            offset++;
            foreach (var length in lengths.Slice(first, count))
            {
                _ = storage.Segments.Append(new(offset, length));
                offset += length;
            }

            first += count;
        }

        storage.Codewords.Advance(offset - start);
        return planes;
    }

    /// <summary>Writes an uninterrupted MQ segment when a stream has only one quality layer.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="stride">The row distance in that plane.</param>
    /// <param name="block">The clipped code-block geometry and coding parameters.</param>
    /// <param name="storage">The staged codewords and their offsets.</param>
    /// <param name="token">Cancels between bit planes.</param>
    /// <returns>The number of significant magnitude planes.</returns>
    private static int WriteSingleSegment<T>(
        scoped ReadOnlySpan<T> plane,
        int stride,
        in Jpeg2000TileBand block,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var start = storage.Codewords.Count;
        var available = (block.Width * block.Height * BytesPerSample) + TerminationBytes;
        var result = Jpeg2000EncodeBlock.WriteBand(plane, stride, block, storage.Codewords.Tail(available), token);
        if (result.Length != 0)
        {
            storage.Codewords.Advance(result.Length + 1);
            _ = storage.Segments.Append(new(start + 1, result.Length));
        }

        return result.Planes;
    }

    /// <summary>Writes the T.800 Annex D codewords as one segment or as the segments the block style requires.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="layout">The source stride and code-block flags.</param>
    /// <param name="block">The clipped code-block geometry and coding parameters.</param>
    /// <param name="storage">The staged codewords and their offsets.</param>
    /// <param name="token">Cancels between bit planes.</param>
    /// <returns>The number of significant magnitude planes.</returns>
    private static int WritePartOne<T>(
        scoped ReadOnlySpan<T> plane,
        in Partition layout,
        in Jpeg2000TileBand block,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T> =>
        layout.Coding == default
            ? WriteSingleSegment(plane, layout.Stride, block, ref storage, token)
            : WriteCodewords(plane, layout, block, ref storage, token);

    /// <summary>Writes one high throughput cleanup segment, which every quality layer after the first leaves empty.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The quantized coefficient plane.</param>
    /// <param name="stride">The row distance in that plane.</param>
    /// <param name="block">The clipped code-block geometry and coding parameters.</param>
    /// <param name="storage">The staged codewords and their offsets.</param>
    /// <param name="token">Cancels between quad rows.</param>
    /// <returns>One when the block has a cleanup pass, otherwise zero.</returns>
    private static int WriteHighThroughput<T>(
        scoped ReadOnlySpan<T> plane,
        int stride,
        in Jpeg2000TileBand block,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var start = storage.Codewords.Count;
        var available = (block.Width * block.Height * BytesPerSample) + TerminationBytes;
        var result = Jpeg2000HighThroughputEncodeBlock.Write(plane, stride, block, storage.Codewords.Tail(available), token);
        if (result.Length != 0)
        {
            storage.Codewords.Advance(result.Length);
            _ = storage.Segments.Append(new(start, result.Length));
        }

        return result.Planes;
    }

    /// <summary>Builds first-layer inclusion and missing magnitude-plane tag trees.</summary>
    /// <param name="inclusion">The inclusion state.</param>
    /// <param name="missing">The missing plane state.</param>
    /// <param name="blocks">The encoded code-block contributions.</param>
    /// <param name="grid">The clipped block grid.</param>
    /// <param name="nominal">The band's nominal magnitude precision.</param>
    private static void BuildTrees(
        Span<Jpeg2000EncodeTagTreeNode> inclusion,
        Span<Jpeg2000EncodeTagTreeNode> missing,
        ReadOnlySpan<Jpeg2000EncodeTilePacketsBlock> blocks,
        ImageSize grid,
        int nominal)
    {
        for (var index = 0; index < blocks.Length; index++)
        {
            var planes = blocks[index].Planes;
            inclusion[index] = new(planes == 0 ? ushort.MaxValue : 0, 0);
            missing[index] = new(nominal - planes, 0);
        }

        Span<Jpeg2000TagTreeLevel> levels = stackalloc Jpeg2000TagTreeLevel[Jpeg2000TagTree.MaximumLevels];
        var used = levels[..Jpeg2000TagTree.Describe(grid, levels)];
        Jpeg2000EncodeTagTree.Build(inclusion, grid, used);
        Jpeg2000EncodeTagTree.Build(missing, grid, used);
    }

    /// <summary>The partition and code-block encoding parameters shared by a resolution.</summary>
    /// <param name="Grid">The precinct grid.</param>
    /// <param name="BlockSize">The effective block size.</param>
    /// <param name="Stride">The tile plane row distance.</param>
    /// <param name="Coding">The codeword segmentation and prefix settings.</param>
    private readonly record struct Partition(Jpeg2000PrecinctGrid Grid, ImageSize BlockSize, int Stride, Jpeg2000EncodeCodewordsCoding Coding);
}
