// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes a tile's packets and reconstructs its coefficient planes.</summary>
internal static class Jpeg2000Tile
{
    /// <summary>The position of the diagonal band after the horizontal and vertical bands.</summary>
    internal const int DiagonalBandIndex = 2;

    /// <summary>The count of detail subbands per decomposition.</summary>
    private const int DetailBands = Jpeg2000Subbands.DetailBands;

    /// <summary>The largest number of resolution records in a tile.</summary>
    private const int MaximumResolutions = Jpeg2000Header.MaximumLevels + 1;

    /// <summary>The number of packet contributions to reserve on the stack.</summary>
    private const int StackContributions = 32;

    /// <summary>The combined inclusion and zero-plane workspace to reserve on the stack.</summary>
    private const int StackTreeBytes = 128;

    /// <summary>The subband orientation used by the Annex D context model.</summary>
    internal enum BandKind
    {
        /// <summary>The low-low band at the coarsest resolution.</summary>
        Low = 0,

        /// <summary>The horizontal high-pass band.</summary>
        Horizontal = 1,

        /// <summary>The vertical high-pass band.</summary>
        Vertical = 2,

        /// <summary>The diagonally high-pass band.</summary>
        Diagonal = 3,
    }

    /// <summary>Reads the bit-plane coded samples and reconstructs one tile into the output.</summary>
    /// <param name="packets">The bounded packet stream across this tile's parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="palette">The optional JP2 component mapping.</param>
    /// <param name="workspace">Coefficient storage reused across tiles.</param>
    /// <param name="output">The packed tile destination and image stride.</param>
    /// <param name="token">Cancels packet decoding and reconstruction.</param>
    internal static void Decode(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped in Jp2Palette palette,
        Span<int> workspace,
        scoped Jpeg2000TileOutput output,
        CancellationToken token)
    {
        var bounds = plan.DecodedBounds;
        var size = bounds.Size;
        if (!packets.UsesPackedHeaders && !packets.HasProgressionChanges && packets.Available.Length == plan.Components
            && packets.AtLastPart && IsEmptyTile(packets.Available, plan))
        {
            packets.Advance(plan.Components);
            FillEmpty(size, plan.Channels, palette, output, token);
            return;
        }

        var area = size.Width * size.Height;
        var planes = workspace[..(area * plan.Components)];
        planes.Clear();
        ReadPackets(ref packets, quantization, plan, planes, token);
        if (!bounds.HasSamples)
        {
            return;
        }

        if (plan.Coding.Irreversible)
        {
            var lossy = MemoryMarshal.Cast<int, float>(planes);
            for (var component = 0; component < plan.Components; component++)
            {
                Jpeg2000Wavelet97.Reconstruct(lossy.Slice(component * area, area), bounds, plan.MaximumResolution, token);
            }

            PackTile(lossy, plan, palette, output, token);
            return;
        }

        for (var component = 0; component < plan.Components; component++)
        {
            Jpeg2000Wavelet.Reconstruct(planes.Slice(component * area, area), bounds, plan.MaximumResolution, token);
        }

        PackTile(planes, plan, palette, output, token);
    }

    /// <summary>Reads the raster order precinct packets in one component resolution (T.800 B.12).</summary>
    /// <param name="packets">The packet stream beginning at the first precinct of this component.</param>
    /// <param name="bands">The full subbands of this resolution.</param>
    /// <param name="partition">The tile resolution's precinct grid.</param>
    /// <param name="blockSize">The effective code-block dimensions.</param>
    /// <param name="plane">The component coefficient plane.</param>
    /// <param name="sequence">The tile's packet sequence and marker flags.</param>
    /// <param name="token">Cancels packet and coefficient decoding.</param>
    /// <exception cref="InvalidDataException">The source ends before the expected precinct count.</exception>
    internal static void ReadPrecinctGrid(
        scoped ref Jpeg2000PacketStream packets,
        scoped ReadOnlySpan<Jpeg2000TileBand> bands,
        in Jpeg2000PrecinctGrid partition,
        ImageSize blockSize,
        scoped Jpeg2000TileComponentPlane plane,
        scoped ref Jpeg2000PacketSequence sequence,
        CancellationToken token)
    {
        Span<Jpeg2000TileBand> bandStorage = stackalloc Jpeg2000TileBand[DetailBands];
        Span<ImageSize> gridStorage = stackalloc ImageSize[DetailBands];
        var clipped = bandStorage[..bands.Length];
        var grids = gridStorage[..bands.Length];
        var count = partition.Count.Width * partition.Count.Height;
        var index = 0;
        while (index < count)
        {
            token.ThrowIfCancellationRequested();
            var source = packets.Available;
            if (source.IsEmpty)
            {
                throw new InvalidDataException("Truncated JPEG 2000 precinct packet grid.");
            }

            if (source[0] < Jpeg2000Packet.Present && sequence.Markers == Jpeg2000PacketMarkers.None)
            {
                var skipped = Jpeg2000Packet.CountEmptyPackets(source, count - index);
                packets.Advance(skipped);
                index += skipped;
                continue;
            }

            if (sequence.Markers == (Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader))
            {
                var skipped = sequence.SkipMarkedEmpty(source, Math.Min(count - index, Jpeg2000Packet.MaximumEmptyRun));
                if (skipped != 0)
                {
                    packets.Advance(skipped * Jpeg2000PacketSequence.MarkedEmptySize);
                    index += skipped;
                    continue;
                }
            }

            var prefix = sequence.ReadStart(source);
            var packet = source[prefix..];
            var requiresEndOfPacketHeader = sequence.RequiresEndOfPacketHeader;
            var empty = Jpeg2000Packet.EmptyHeaderLength(packet, requiresEndOfPacketHeader);
            index++;
            if (empty != 0)
            {
                packets.Advance(prefix + empty);
                continue;
            }

            var row = Math.DivRem(index - 1, partition.Count.Width, out var column);
            Jpeg2000PrecinctBands.Clip(partition.Bounds, partition.Get(column, row), bands, blockSize, clipped);
            var precinct = MeasurePrecinct(clipped, blockSize, grids);
            packets.Advance(prefix + ReadPrecinct(packet, clipped, grids, precinct, plane, requiresEndOfPacketHeader, token));
        }
    }

    /// <summary>Packs either direct or palette-mapped tile colours.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="planes">The reconstructed tile components.</param>
    /// <param name="plan">The coding and colour associations.</param>
    /// <param name="palette">The optional JP2 component mapping.</param>
    /// <param name="destination">The packed or planar destination.</param>
    /// <param name="token">Cancels writing the tile.</param>
    internal static void PackTile<T>(Span<T> planes, in Jpeg2000TilePlan plan, scoped in Jp2Palette palette, scoped Jpeg2000TileOutput destination, CancellationToken token)
        where T : unmanaged
    {
        var size = plan.DecodedBounds.Size;
        if (destination.IsPlanar)
        {
            Jpeg2000ComponentPixels.Write(planes, size, plan.Coding.Transform, destination, token);
        }
        else if (palette.IsEmpty)
        {
            Jpeg2000Pixels.PackTile(planes, size, plan.Coding.Transform, plan.Channels, destination.Pixels, destination.Stride, token);
        }
        else
        {
            Jp2PalettePixels.Pack(planes, size, plan.Coding.Transform, palette, destination.Pixels, destination.Stride, token);
        }
    }

    /// <summary>Writes the colour of an empty tile without clearing or reading coefficient planes.</summary>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="channels">The colour associations for direct output.</param>
    /// <param name="palette">The optional JP2 component mapping.</param>
    /// <param name="destination">The packed or planar destination.</param>
    /// <param name="token">Cancels writing the tile.</param>
    internal static void FillEmpty(ImageSize size, Jp2Channels channels, scoped in Jp2Palette palette, scoped Jpeg2000TileOutput destination, CancellationToken token)
    {
        if (destination.IsPlanar)
        {
            Jpeg2000ComponentPixels.FillEmpty(size, destination, token);
        }
        else if (palette.IsEmpty)
        {
            Jpeg2000Pixels.FillEmptyTile(size, channels, destination.Pixels, destination.Stride, token);
        }
        else
        {
            Jp2PalettePixels.FillEmpty(size, palette, destination.Pixels, destination.Stride, token);
        }
    }

    /// <summary>Recognizes a complete tile consisting of one empty packet per component (T.800 B.6 and B.10).</summary>
    /// <param name="packets">The final packet bytes, one byte per component.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <returns>Whether the tile can be filled directly without coefficient storage or wavelet lifting.</returns>
    private static bool IsEmptyTile(ReadOnlySpan<byte> packets, in Jpeg2000TilePlan plan) =>
        plan.Coding.Levels == 0
        && plan.Coding.Layers == 1
        && plan.Coding.Precincts.IsDefault
        && plan.Coding.Markers == Jpeg2000PacketMarkers.None
        && Jpeg2000PrecinctGrid.FitsDefault(plan.Bounds)
        && packets.IndexOfAnyInRange(Jpeg2000Packet.Present, byte.MaxValue) < 0;

    /// <summary>Reads all the packets of a single-layer tile in its signalled order (T.800 B.12).</summary>
    /// <param name="packets">The bounded packet stream across this tile's parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The coefficient planes in component order.</param>
    /// <param name="token">Cancels packet decoding.</param>
    /// <exception cref="InvalidDataException">Data follows the final expected packet.</exception>
    private static void ReadPackets(scoped ref Jpeg2000PacketStream packets, scoped in Jpeg2000QuantizationSet quantization, in Jpeg2000TilePlan plan, Span<int> planes, CancellationToken token)
    {
        if (packets.UsesPackedHeaders || packets.HasProgressionChanges || plan.Coding.Layers != 1 || plan.Coding.BlockStyle != Jpeg2000BlockStyle.None || quantization.NeedsWideTrees
            || plan.Components > Jpeg2000Header.MaximumComponents)
        {
            Jpeg2000LayeredTile.Read(ref packets, quantization, plan, planes, token);
        }
        else if (plan.Coding.Progression <= Jpeg2000Progression.ResolutionLayerComponentPosition)
        {
            ReadResolutionPackets(ref packets, quantization, plan, planes, token);
        }
        else if (plan.Coding.Levels < MaximumResolutions)
        {
            ReadPositionPackets(ref packets, quantization, plan, planes, token);
        }
        else
        {
            Jpeg2000LayeredTile.Read(ref packets, quantization, plan, planes, token);
        }

        if (!packets.IsComplete)
        {
            throw new InvalidDataException("Unexpected data after the final JPEG 2000 packet.");
        }
    }

    /// <summary>Reads packets in resolution, component and precinct order for single-layer LRCP and RLCP (T.800 B.12.1.1–2).</summary>
    /// <param name="packets">The bounded packet stream across this tile's parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The coefficient planes in component order.</param>
    /// <param name="token">Cancels packet decoding.</param>
    private static void ReadResolutionPackets(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        Span<int> planes,
        CancellationToken token)
    {
        var coding = plan.Coding;
        var sequence = new Jpeg2000PacketSequence(coding.Markers);
        var wholeTilePrecinct = coding.Precincts.IsDefault && Jpeg2000PrecinctGrid.FitsDefault(plan.Bounds);
        var measureBlocks = !wholeTilePrecinct || NeedsBlockGrid(plan.Bounds, coding);
        for (var resolution = 0; resolution <= coding.Levels; resolution++)
        {
            var current = plan.Bounds.Reduce(coding.Levels - resolution);
            if (!current.HasSamples)
            {
                continue;
            }

            var partition = wholeTilePrecinct
                ? default
                : Jpeg2000PrecinctGrid.Create(current, coding.Precincts.Get(resolution));
            var blockSize = wholeTilePrecinct ? coding.BlockSize : partition.LimitBlocks(coding.BlockSize, resolution);
            var layout = new Resolution(current, plan.DecodedBounds.Size, blockSize, resolution, measureBlocks, plan.Components, resolution <= plan.MaximumResolution);
            ReadResolution(ref packets, quantization, layout, partition, planes, ref sequence, token);
        }
    }

    /// <summary>Reads RPCL, PCRL or CPRL packets by merging the active resolution cursors (T.800 B.12.1.3–5).</summary>
    /// <param name="packets">The bounded packet stream across this tile's parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The coefficient planes in component order.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadPositionPackets(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        Span<int> planes,
        CancellationToken token)
    {
        var groupLength = (quantization.IsShared ? 1 : plan.Components) * DetailBands;
        Span<Jpeg2000TileBand> bandStorage = quantization.IsShared
            ? stackalloc Jpeg2000TileBand[MaximumResolutions * DetailBands]
            : stackalloc Jpeg2000TileBand[MaximumResolutions * Jpeg2000Subbands.MaximumBandGroup];
        var bands = bandStorage[..((plan.Coding.Levels + 1) * groupLength)];
        Span<PositionResolution> partitions = stackalloc PositionResolution[MaximumResolutions];
        Span<Jpeg2000PositionOrderCursor> headStorage = stackalloc Jpeg2000PositionOrderCursor[MaximumResolutions];
        var heads = headStorage[..(plan.Coding.Levels + 1)];
        PreparePositionResolutions(plan, quantization, partitions, heads, bands);
        var order = new Jpeg2000PositionSequence(plan.Bounds, plan.Components, plan.Coding.Progression);
        var sequence = new Jpeg2000PacketSequence(plan.Coding.Markers);
        var size = plan.DecodedBounds.Size;
        var area = size.Width * size.Height;
        for (var resolution = Jpeg2000PositionOrder.Next(heads, order.Progression);
            resolution >= 0;
            resolution = Jpeg2000PositionOrder.Next(heads, order.Progression))
        {
            token.ThrowIfCancellationRequested();
            ref readonly var partition = ref partitions[resolution];
            ref Jpeg2000PositionOrderCursor head = ref heads[resolution];
            var plane = resolution <= plan.MaximumResolution ? new Jpeg2000TileComponentPlane(planes.Slice(head.Component * area, area), size.Width) : default;
            var subbands = Jpeg2000Subbands.SelectComponent(bands.Slice(resolution * groupLength, groupLength), resolution, head.Component);
            packets.Advance(ReadPositionPacket(packets.Available, subbands, partition, head, plane, ref sequence, token));
            head = Jpeg2000PositionOrder.Advance(head, partition.Grid, plan.Coding.Levels - resolution, order);
        }
    }

    /// <summary>Builds the position-ordered grids and full subbands before any packet bodies are decoded.</summary>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="partitions">A precinct and code-block partition for each occupied resolution.</param>
    /// <param name="heads">The earliest unconsumed packet of each resolution.</param>
    /// <param name="bands">Fixed-width subband records indexed by resolution.</param>
    private static void PreparePositionResolutions(
        in Jpeg2000TilePlan plan,
        scoped in Jpeg2000QuantizationSet quantization,
        Span<PositionResolution> partitions,
        Span<Jpeg2000PositionOrderCursor> heads,
        Span<Jpeg2000TileBand> bands)
    {
        var groupLength = bands.Length / heads.Length;
        for (var resolution = 0; resolution < heads.Length; resolution++)
        {
            var reduction = plan.Coding.Levels - resolution;
            var current = plan.Bounds.Reduce(reduction);
            var grid = current.HasSamples ? Jpeg2000PrecinctGrid.Create(current, plan.Coding.Precincts.Get(resolution)) : default;
            heads[resolution] = Jpeg2000PositionOrder.Start(grid, plan.Bounds, reduction);
            if (!current.HasSamples)
            {
                continue;
            }

            var blocks = grid.LimitBlocks(plan.Coding.BlockSize, resolution);
            partitions[resolution] = new(grid, blocks);
            Jpeg2000Subbands.PrepareComponents(current, resolution, quantization, blocks, bands.Slice(resolution * groupLength, groupLength));
        }
    }

    /// <summary>Clips and decodes a single position-ordered precinct.</summary>
    /// <param name="source">The packet data from the current position.</param>
    /// <param name="bands">The full subbands of this resolution.</param>
    /// <param name="partition">The precinct and block layout for this resolution.</param>
    /// <param name="position">The current precinct and component.</param>
    /// <param name="plane">The packet's component plane.</param>
    /// <param name="sequence">The tile's packet sequence and marker flags.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The packet size in bytes.</returns>
    private static int ReadPositionPacket(
        ReadOnlySpan<byte> source,
        scoped ReadOnlySpan<Jpeg2000TileBand> bands,
        in PositionResolution partition,
        in Jpeg2000PositionOrderCursor position,
        Jpeg2000TileComponentPlane plane,
        scoped ref Jpeg2000PacketSequence sequence,
        CancellationToken token)
    {
        var prefix = sequence.ReadStart(source);
        var packet = source[prefix..];
        var requiresEndOfPacketHeader = sequence.RequiresEndOfPacketHeader;
        var empty = Jpeg2000Packet.EmptyHeaderLength(packet, requiresEndOfPacketHeader);
        if (empty != 0)
        {
            return prefix + empty;
        }

        Span<Jpeg2000TileBand> bandStorage = stackalloc Jpeg2000TileBand[DetailBands];
        Span<ImageSize> gridStorage = stackalloc ImageSize[DetailBands];
        var selectedBands = bandStorage[..bands.Length];
        var grids = gridStorage[..bands.Length];
        var clipped = partition.Grid.Get(position.Column, position.Row);
        Jpeg2000PrecinctBands.Clip(partition.Grid.Bounds, clipped, bands, partition.BlockSize, selectedBands);
        var precinct = MeasurePrecinct(selectedBands, partition.BlockSize, grids);
        return prefix + ReadPrecinct(packet, selectedBands, grids, precinct, plane, requiresEndOfPacketHeader, token);
    }

    /// <summary>Reads every component at one resolution using a shared subband layout.</summary>
    /// <param name="packets">The packet stream beginning at this resolution.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="layout">The subband and coefficient-plane dimensions.</param>
    /// <param name="partition">The precinct partition, or default for the single-precinct fast path.</param>
    /// <param name="planes">The coefficient planes in component order.</param>
    /// <param name="sequence">The tile's packet sequence and marker flags.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadResolution(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Resolution layout,
        in Jpeg2000PrecinctGrid partition,
        Span<int> planes,
        scoped ref Jpeg2000PacketSequence sequence,
        CancellationToken token)
    {
        var area = layout.Plane.Width * layout.Plane.Height;
        var groupLength = (quantization.IsShared ? 1 : layout.Components) * DetailBands;
        Span<Jpeg2000TileBand> bandStorage = quantization.IsShared ? stackalloc Jpeg2000TileBand[DetailBands] : stackalloc Jpeg2000TileBand[Jpeg2000Subbands.MaximumBandGroup];
        var bands = bandStorage[..groupLength];
        Span<ImageSize> grids = stackalloc ImageSize[DetailBands];
        Jpeg2000Subbands.PrepareComponents(layout.Bounds, layout.Index, quantization, layout.Block, bands);
        var count = layout.Index == 0 ? 1 : DetailBands;
        var multiple = partition.Count.Width > 1 || partition.Count.Height > 1;
        var precinct = layout.MeasureBlocks && !multiple ? MeasurePrecinct(bands[..count], layout.Block, grids) : default;
        for (var component = 0; component < layout.Components; component++)
        {
            token.ThrowIfCancellationRequested();
            var plane = layout.KeepCoefficients ? new Jpeg2000TileComponentPlane(planes.Slice(component * area, area), layout.Plane.Width) : default;
            var selected = Jpeg2000Subbands.SelectComponent(bands, layout.Index, component);
            if (multiple)
            {
                ReadPrecinctGrid(ref packets, selected, partition, layout.Block, plane, ref sequence, token);
                continue;
            }

            packets.Advance(ReadWholePrecinct(packets.Available, selected, grids[..count], precinct, plane, ref sequence, token));
        }
    }

    /// <summary>Reads a precinct that occupies the whole component resolution.</summary>
    /// <param name="source">The packet header and body.</param>
    /// <param name="bands">The clipped subband rectangles.</param>
    /// <param name="grids">The code-block grid of each subband.</param>
    /// <param name="precinct">The block and workspace sizes.</param>
    /// <param name="plane">The coefficient plane for this component.</param>
    /// <param name="sequence">The tile's packet sequence and marker flags.</param>
    /// <param name="token">Cancels packet and coefficient decoding.</param>
    /// <returns>The number of packet bytes consumed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadWholePrecinct(
        ReadOnlySpan<byte> source,
        scoped ReadOnlySpan<Jpeg2000TileBand> bands,
        scoped ReadOnlySpan<ImageSize> grids,
        Precinct precinct,
        Jpeg2000TileComponentPlane plane,
        scoped ref Jpeg2000PacketSequence sequence,
        CancellationToken token)
    {
        var prefix = sequence.ReadStart(source);
        var packet = source[prefix..];
        return prefix + ReadPrecinct(packet, bands, grids, precinct, plane, sequence.RequiresEndOfPacketHeader, token);
    }

    /// <summary>Reads a packet after its SOP using the single-block fast path when no tag tree is needed.</summary>
    /// <param name="source">The packet header and body, excluding any SOP.</param>
    /// <param name="bands">The clipped subband rectangles.</param>
    /// <param name="grids">The code-block grid of each subband.</param>
    /// <param name="precinct">The block and workspace sizes.</param>
    /// <param name="plane">The coefficient plane for this component.</param>
    /// <param name="requiresEndOfPacketHeader">Whether the packet header ends with EPH.</param>
    /// <param name="token">Cancels packet and coefficient decoding.</param>
    /// <returns>The number of packet bytes consumed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadPrecinct(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<Jpeg2000TileBand> bands,
        ReadOnlySpan<ImageSize> grids,
        Precinct precinct,
        Jpeg2000TileComponentPlane plane,
        bool requiresEndOfPacketHeader,
        CancellationToken token) =>
        precinct.TreeNodes == 0
            ? ReadPacket(source, bands, plane, requiresEndOfPacketHeader, token)
            : ReadMultiBlockPacket(source, bands, grids, precinct, plane, requiresEndOfPacketHeader, token);

    /// <summary>Identifies when a band can cross a code-block boundary.</summary>
    /// <param name="bounds">The tile bounds on the reference grid.</param>
    /// <param name="coding">The decomposition and code-block parameters.</param>
    /// <returns>Whether to measure the code-block grid for each band.</returns>
    private static bool NeedsBlockGrid(Jpeg2000Bounds bounds, in Jpeg2000HeaderCoding coding)
    {
        var largest = bounds.Reduce(coding.Levels == 0 ? 0 : 1);
        return bounds.Left != 0 || bounds.Top != 0 || largest.Size.Width > coding.BlockSize.Width || largest.Size.Height > coding.BlockSize.Height;
    }

    /// <summary>Reads one packet header and decodes its included code-blocks.</summary>
    /// <param name="source">The packet header and body.</param>
    /// <param name="bands">The subband geometry and coefficient depths.</param>
    /// <param name="plane">The coefficient plane for this component.</param>
    /// <param name="requiresEndOfPacketHeader">Whether the packet header ends with EPH.</param>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <returns>The number of packet bytes consumed.</returns>
    private static int ReadPacket(ReadOnlySpan<byte> source, ReadOnlySpan<Jpeg2000TileBand> bands, Jpeg2000TileComponentPlane plane, bool requiresEndOfPacketHeader, CancellationToken token)
    {
        Span<Jpeg2000Packet> storage = stackalloc Jpeg2000Packet[DetailBands];
        var contributions = storage[..bands.Length];
        var length = Jpeg2000Packet.Read(source, bands, contributions, requiresEndOfPacketHeader);
        if (plane.Samples.IsEmpty)
        {
            return length;
        }

        for (var index = 0; index < contributions.Length; index++)
        {
            var packet = contributions[index];
            if (packet.Passes != 0)
            {
                Jpeg2000Block.Decode(source.Slice(packet.Offset, packet.Length), packet, bands[index], plane.Samples, plane.Width, token);
            }
        }

        return length;
    }

    /// <summary>Finds a precinct's code-block grids (T.800 B.7).</summary>
    /// <param name="bands">The nonoverlapping subband rectangles.</param>
    /// <param name="blockSize">The code-block dimensions before edge clipping.</param>
    /// <param name="grids">The grid of each subband, in packet order.</param>
    /// <returns>The workspace dimensions for a packet.</returns>
    private static Precinct MeasurePrecinct(ReadOnlySpan<Jpeg2000TileBand> bands, ImageSize blockSize, Span<ImageSize> grids)
    {
        var blocks = 0;
        var treeNodes = 0;
        for (var index = 0; index < bands.Length; index++)
        {
            var grid = Jpeg2000Subbands.Grid(bands[index], blockSize);
            grids[index] = grid;
            var count = grid.Width * grid.Height;
            blocks += count;
            if (count > 1)
            {
                treeNodes = Math.Max(treeNodes, Jpeg2000TagTree.Count(grid));
            }
        }

        return new(blockSize, blocks, treeNodes);
    }

    /// <summary>Decodes one packet with multiple code-blocks per subband using reusable scratch.</summary>
    /// <param name="source">The packet's header and body.</param>
    /// <param name="bands">The subband rectangles in packet order.</param>
    /// <param name="grids">The code-block grid of each subband.</param>
    /// <param name="precinct">The block and workspace sizes.</param>
    /// <param name="plane">The packed coefficient plane.</param>
    /// <param name="requiresEndOfPacketHeader">Whether the packet header ends with EPH.</param>
    /// <param name="token">Cancels packet parsing and bitplane decoding.</param>
    /// <returns>The length of the encoded packet.</returns>
    private static int ReadMultiBlockPacket(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<Jpeg2000TileBand> bands,
        ReadOnlySpan<ImageSize> grids,
        Precinct precinct,
        Jpeg2000TileComponentPlane plane,
        bool requiresEndOfPacketHeader,
        CancellationToken token)
    {
        Jpeg2000Packet[]? rentedBlocks = null;
        byte[]? rentedTrees = null;
        try
        {
            var treeBytes = precinct.TreeNodes + precinct.TreeNodes;
            Span<Jpeg2000Packet> contributions = precinct.Blocks <= StackContributions
                ? stackalloc Jpeg2000Packet[precinct.Blocks]
                : (rentedBlocks = ArrayPool<Jpeg2000Packet>.Shared.Rent(precinct.Blocks)).AsSpan(0, precinct.Blocks);
            Span<byte> trees = treeBytes <= StackTreeBytes
                ? stackalloc byte[treeBytes]
                : (rentedTrees = ArrayPool<byte>.Shared.Rent(treeBytes)).AsSpan(0, treeBytes);
            var consumed = Jpeg2000Packet.Read(source, bands, grids, contributions, trees, requiresEndOfPacketHeader, token);
            if (plane.Samples.IsEmpty)
            {
                return consumed;
            }

            for (var index = 0; index < bands.Length; index++)
            {
                var grid = grids[index];
                var count = grid.Width * grid.Height;
                DecodeSubband(source, contributions[..count], bands[index], grid, precinct.BlockSize, plane, token);
                contributions = contributions[count..];
            }

            return consumed;
        }
        finally
        {
            if (rentedTrees is not null)
            {
                ArrayPool<byte>.Shared.Return(rentedTrees);
            }

            if (rentedBlocks is not null)
            {
                ArrayPool<Jpeg2000Packet>.Shared.Return(rentedBlocks);
            }
        }
    }

    /// <summary>Places each included code-block in its clipped subband rectangle.</summary>
    /// <param name="source">The packet containing each contribution.</param>
    /// <param name="packets">The band's contributions in raster order.</param>
    /// <param name="band">The parent subband's position and orientation.</param>
    /// <param name="grid">The number of blocks on each axis.</param>
    /// <param name="blockSize">The nominal block size.</param>
    /// <param name="plane">The destination component plane.</param>
    /// <param name="token">Cancels block decoding.</param>
    private static void DecodeSubband(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<Jpeg2000Packet> packets,
        in Jpeg2000TileBand band,
        ImageSize grid,
        ImageSize blockSize,
        Jpeg2000TileComponentPlane plane,
        CancellationToken token)
    {
        for (var y = 0; y < grid.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = Jpeg2000Subbands.Row(band, y, blockSize.Height);
            for (var x = 0; x < grid.Width; x++)
            {
                var packet = packets[(y * grid.Width) + x];
                if (packet.Passes == 0)
                {
                    continue;
                }

                var block = Jpeg2000Subbands.Block(band, x, row, blockSize.Width);
                Jpeg2000Block.Decode(source.Slice(packet.Offset, packet.Length), packet, block, plane.Samples, plane.Width, token);
            }
        }
    }

    /// <summary>The geometry shared by every component at one tile resolution.</summary>
    /// <param name="Bounds">The absolute bounds of the resolution.</param>
    /// <param name="Plane">The full tile's component plane dimensions.</param>
    /// <param name="Block">The effective code-block dimensions.</param>
    /// <param name="Index">The zero-based resolution number from coarsest to finest.</param>
    /// <param name="MeasureBlocks">Whether a precinct can include multiple blocks in one band.</param>
    /// <param name="Components">The number of component packets for each precinct.</param>
    /// <param name="KeepCoefficients">Whether to decode this resolution's contributions.</param>
    private readonly record struct Resolution(Jpeg2000Bounds Bounds, ImageSize Plane, ImageSize Block, int Index, bool MeasureBlocks, int Components, bool KeepCoefficients);

    /// <summary>The precinct and block partitions that share a tile resolution's subbands.</summary>
    /// <param name="Grid">The precincts in resolution coordinates.</param>
    /// <param name="BlockSize">The effective code-block dimensions.</param>
    private readonly record struct PositionResolution(Jpeg2000PrecinctGrid Grid, ImageSize BlockSize);

    /// <summary>The scratch needed for one precinct's packet.</summary>
    /// <param name="BlockSize">The effective code-block dimensions.</param>
    /// <param name="Blocks">The maximum number of code-block contributions across its subbands.</param>
    /// <param name="TreeNodes">The widest tag tree, or zero when every subband has at most one block.</param>
    private readonly record struct Precinct(ImageSize BlockSize, int Blocks, int TreeNodes);
}
