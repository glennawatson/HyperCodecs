// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Assembles the codewords of a quality-layered tile in its signalled progression order (T.800 B.9–12).</summary>
internal static class Jpeg2000LayeredTile
{
    /// <summary>The maximum number of resolutions within the supported decomposition count.</summary>
    private const int MaximumResolutions = Jpeg2000Header.MaximumLevels + 1;

    /// <summary>The number of component-resolution grids kept on the stack.</summary>
    private const int StackResolutionGrids = MaximumResolutions * Jpeg2000Header.MaximumComponents;

    /// <summary>The number of band layouts kept on the stack.</summary>
    private const int StackBands = StackResolutionGrids * Jpeg2000Subbands.DetailBands;

    /// <summary>The fixed stride of the full subband table per resolution.</summary>
    private const int DetailBands = Jpeg2000Subbands.DetailBands;

    /// <summary>The number of precinct addresses tracked on the stack before renting a map.</summary>
    private const int StackPrecincts = 128;

    /// <summary>Reads each layer, then decodes every active code-block once using its final quality.</summary>
    /// <param name="packets">The packet stream bounded by the tile-parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The coefficient planes in component order.</param>
    /// <param name="token">Cancels decoding the tile.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Read(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped Span<int> planes,
        CancellationToken token) => _ = Read(ref packets, quantization, plan, planes, [], token);

    /// <summary>Reads each layer using the shared grid or each component's distinct sampling grid.</summary>
    /// <param name="packets">The packet stream bounded by the tile-parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The coefficient planes in component order.</param>
    /// <param name="sampled">The distinct tile-component grids, or empty for shared sampling.</param>
    /// <param name="token">Cancels decoding the tile.</param>
    /// <returns>Whether the coefficient planes require synthesis. A proven empty sampled tile leaves them untouched.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Read(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped Span<int> planes,
        scoped ReadOnlySpan<Jpeg2000SampledTileComponent> sampled,
        CancellationToken token) => ReadCoefficients(ref packets, quantization, plan, new(planes, []), sampled, token);

    /// <summary>Reads all applicable packets into wide coefficient planes.</summary>
    /// <param name="packets">The packet stream bounded by each tile-part.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The 64-bit coefficient planes.</param>
    /// <param name="sampled">The distinct tile-component grids.</param>
    /// <param name="token">Cancels decoding the tile.</param>
    /// <returns>Whether any coefficients require synthesis.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool ReadWide(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped Span<long> planes,
        scoped ReadOnlySpan<Jpeg2000SampledTileComponent> sampled,
        CancellationToken token) => ReadCoefficients(ref packets, quantization, plan, new([], planes), sampled, token);

    /// <summary>Retains the codeword ranges needed to synthesize rows without decoding a full tile plane.</summary>
    /// <param name="packets">The tile's packet stream.</param>
    /// <param name="quantization">The tile's quantizers.</param>
    /// <param name="plan">The tile layout and requested reduction.</param>
    /// <param name="sampled">The tile-component wavelet layouts.</param>
    /// <param name="target">The subband cache table and components whose compressed codewords can be retained.</param>
    /// <param name="workspace">The retained packet data and sortable block references.</param>
    /// <param name="token">Cancels traversal.</param>
    internal static void Index(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped ReadOnlySpan<Jpeg2000SampledTileComponent> sampled,
        scoped Jpeg2000PacketTarget target,
        scoped ref Jpeg2000PacketWorkspace workspace,
        CancellationToken token) =>
        _ = ReadCore(ref packets, quantization, plan, sampled, target, ref workspace, token);

    /// <summary>Reads packet bodies and synthesizes the coefficients' final quality.</summary>
    /// <param name="packets">The packet stream bounded by each tile-part.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="planes">The tile's coefficient storage.</param>
    /// <param name="sampled">The distinct tile-component grids, or empty for a shared grid.</param>
    /// <param name="token">Cancels decoding the tile.</param>
    /// <returns>Whether any coefficients require synthesis.</returns>
    private static bool ReadCoefficients(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ReadOnlySpan<Jpeg2000SampledTileComponent> sampled,
        CancellationToken token)
    {
        Jpeg2000PacketWorkspace workspace = default;
        try
        {
            return ReadCore(ref packets, quantization, plan, sampled, new(planes, default, 0), ref workspace, token);
        }
        finally
        {
            workspace.Dispose();
        }
    }

    /// <summary>Prepares the precinct and subband geometry used by both coefficient destinations.</summary>
    /// <param name="packets">The remaining packet bytes in this tile.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="sampled">The independent component geometry, if any.</param>
    /// <param name="target">Either coefficient planes or the streamed subband table.</param>
    /// <param name="workspace">The packet header state and codeword indices.</param>
    /// <param name="token">Cancels reading packets.</param>
    /// <returns>Whether coefficient samples were decoded and need synthesis.</returns>
    private static bool ReadCore(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped ReadOnlySpan<Jpeg2000SampledTileComponent> sampled,
        scoped Jpeg2000PacketTarget target,
        scoped ref Jpeg2000PacketWorkspace workspace,
        CancellationToken token)
    {
        var sharedGrid = sampled.IsEmpty;
        var levelCount = plan.Coding.Levels + 1;
        var gridLength = levelCount * (sharedGrid ? 1 : plan.Components);
        var bandLength = levelCount * (sharedGrid && quantization.IsShared ? 1 : plan.Components) * DetailBands;
        Resolution[]? gridStorage = null;
        Jpeg2000TileBand[]? bandStorage = null;
        try
        {
            Span<Resolution> resolutions = gridLength <= StackResolutionGrids
                ? stackalloc Resolution[gridLength]
                : (gridStorage = ArrayPool<Resolution>.Shared.Rent(gridLength)).AsSpan(0, gridLength);
            Span<Jpeg2000TileBand> bands = bandLength <= StackBands
                ? stackalloc Jpeg2000TileBand[bandLength]
                : (bandStorage = ArrayPool<Jpeg2000TileBand>.Shared.Rent(bandLength)).AsSpan(0, bandLength);
            return ReadWithLayout(ref packets, quantization, plan, new(target, sampled, resolutions, bands), ref workspace, token);
        }
        finally
        {
            if (bandStorage is not null)
            {
                ArrayPool<Jpeg2000TileBand>.Shared.Return(bandStorage);
            }

            if (gridStorage is not null)
            {
                ArrayPool<Resolution>.Shared.Return(gridStorage);
            }
        }
    }

    /// <summary>Prepares tile grids and bands in the supplied stack or pooled workspace.</summary>
    /// <param name="packets">The bounded packet stream across the tile-parts.</param>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile geometry and coding parameters.</param>
    /// <param name="geometry">The sampling, coefficient destination and writable layout tables.</param>
    /// <param name="workspace">The packet state and optional retained block index.</param>
    /// <param name="token">Cancels decoding the tile.</param>
    /// <returns>Whether coefficient synthesis is necessary.</returns>
    private static bool ReadWithLayout(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped LayoutScratch geometry,
        scoped ref Jpeg2000PacketWorkspace workspace,
        CancellationToken token)
    {
        var resolutions = geometry.Resolutions;
        var bands = geometry.Bands;
        var sampled = geometry.Sampled;
        var target = geometry.Target;
        var maximumSlots = packets.RemainingBytes() / plan.Coding.Layers;
        var availableSlots = packets.CanRecover ? int.MaxValue : maximumSlots;
        var slots = sampled.IsEmpty
            ? PrepareLayout(quantization, plan, resolutions, bands, availableSlots)
            : PrepareSampledLayout(quantization, plan, resolutions, bands, sampled, availableSlots);

        if (!sampled.IsEmpty && PrepareSampledPackets(ref packets, plan.Coding, slots, maximumSlots, target.Planes))
        {
            return false;
        }

        // With only one precinct address, all five progressions put its layers together.
        var groupsLayers = !packets.HasProgressionChanges && (slots == 1 || plan.Coding.Progression > Jpeg2000Progression.ResolutionLayerComponentPosition);
        var retain = !target.Bands.IsEmpty;
        var order = new Jpeg2000PositionSequence(plan.Bounds, plan.Components, plan.Coding.Progression);
        var layout = new TileLayout(order, plan, resolutions, bands, sampled) { Retain = retain, ComponentMask = target.ComponentMask, Sparse = slots > maximumSlots ? new() : null };
        if (CanReadDirect(ref packets, layout, quantization.NeedsWideTrees, target.Planes.IsWide))
        {
            var sequence = new Jpeg2000PacketSequence(layout.Markers);
            ReadDirectLinear(ref packets, layout, target.Planes, ref sequence, token);
            return true;
        }

        ReadPrepared(ref packets, layout, target.Planes, slots, groupsLayers, ref workspace.Storage, token);
        if (retain)
        {
            IndexBlocks(layout, target.Bands, ref workspace.Storage, ref workspace.Catalog, token);
        }

        return true;
    }

    /// <summary>Consumes a verified blank sampled tile or clears its coefficient destination before decoding.</summary>
    /// <param name="packets">The tile-part packet stream.</param>
    /// <param name="coding">The layer count and packet marker options.</param>
    /// <param name="slots">The expected precinct addresses.</param>
    /// <param name="maximumSlots">The maximum addresses that the packet bytes can hold.</param>
    /// <param name="planes">The coefficient storage, when writing complete planes.</param>
    /// <returns>Whether a complete empty run was consumed.</returns>
    private static bool PrepareSampledPackets(scoped ref Jpeg2000PacketStream packets, in Jpeg2000HeaderCoding coding, int slots, int maximumSlots, scoped Jpeg2000TileCoefficientBuffer planes)
    {
        if (slots <= maximumSlots && SkipEmptyTile(ref packets, coding.Markers, slots * coding.Layers))
        {
            return true;
        }

        planes.Clear();
        return false;
    }

    /// <summary>Recognizes a complete tile with one empty byte per packet (T.800 B.10.1).</summary>
    /// <param name="packets">The tile's bounded packet stream.</param>
    /// <param name="markers">The configured SOP and EPH framing.</param>
    /// <param name="count">The exact packet count implied by geometry and quality layers.</param>
    /// <returns>Whether the entire tile was verified and consumed as an empty packet run.</returns>
    private static bool SkipEmptyTile(scoped ref Jpeg2000PacketStream packets, Jpeg2000PacketMarkers markers, int count)
    {
        var source = packets.Available;
        if (source.Length != count || markers != Jpeg2000PacketMarkers.None || packets.UsesPackedHeaders
            || packets.HasProgressionChanges || !packets.AtLastPart || source.IndexOfAnyInRange(Jpeg2000Packet.Present, byte.MaxValue) >= 0)
        {
            return false;
        }

        packets.Advance(count);
        return true;
    }

    /// <summary>Checks whether the packets can be read without persistent code-block state.</summary>
    /// <param name="packets">The packet header and body stream.</param>
    /// <param name="layout">The tile geometry and coding parameters.</param>
    /// <param name="wideTrees">Whether ROI needs persistent state.</param>
    /// <param name="wideSamples">Whether the coefficients need 64-bit storage.</param>
    /// <returns>Whether the inline single-layer reader can handle the tile.</returns>
    private static bool CanReadDirect(scoped ref Jpeg2000PacketStream packets, scoped TileLayout layout, bool wideTrees, bool wideSamples) =>
        !layout.Retain && !packets.UsesPackedHeaders && !packets.HasProgressionChanges && !wideTrees && !wideSamples
        && layout.Layers == 1 && layout.Order.Progression <= Jpeg2000Progression.ResolutionLayerComponentPosition && layout.UsesDefaultBlockCoding;

    /// <summary>Decodes layers with only the required number of active precinct addresses.</summary>
    /// <param name="packets">The tile's packet stream.</param>
    /// <param name="layout">The precomputed tile layout.</param>
    /// <param name="planes">The tile coefficient planes.</param>
    /// <param name="slots">The expected precinct addresses in the tile.</param>
    /// <param name="groupsLayers">Whether all layers of each precinct arrive together.</param>
    /// <param name="storage">The precinct header and codeword data.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadPrepared(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        int slots,
        bool groupsLayers,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var sequence = new Jpeg2000PacketSequence(layout.Markers);
        int[]? rented = null;
        try
        {
            var mapLength = layout.Sparse is not null ? 0 : MapLength(layout, slots, groupsLayers);
            Span<int> map = mapLength <= StackPrecincts ? stackalloc int[mapLength] : (rented = ArrayPool<int>.Shared.Rent(mapLength)).AsSpan(0, mapLength);
            map.Clear();
            var working = layout with { Map = map };
            if (packets.HasProgressionChanges)
            {
                ReadProgressions(ref packets, working, planes, ref sequence, ref storage, token);
            }
            else if (!groupsLayers)
            {
                ReadLinear(ref packets, working, planes, ref sequence, ref storage, token);
            }
            else if (layout.HasSharedGrid)
            {
                ReadByPosition(ref packets, working, planes, ref sequence, ref storage, token);
            }
            else
            {
                ReadSampledPositions(ref packets, working, planes, ref sequence, ref storage, token);
            }
        }
        catch (EndOfStreamException) when (packets.CanRecover)
        {
            packets.FinishAbbreviated();
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Bounds the dense map to one entry when each precinct is decoded before the next starts.</summary>
    /// <param name="layout">The packet geometry and output mode.</param>
    /// <param name="slots">The expected precinct addresses in the tile.</param>
    /// <param name="groupsLayers">Whether each precinct's layers are contiguous.</param>
    /// <returns>The number of simultaneous dense entries.</returns>
    private static int MapLength(scoped TileLayout layout, int slots, bool groupsLayers) => groupsLayers && !layout.Retain ? 1 : slots;

    /// <summary>Applies POC volumes in marker order and keeps each precinct's codewords until all its layers arrive (T.800 B.12.2).</summary>
    /// <param name="packets">The tile's bodies and packet headers.</param>
    /// <param name="layout">The complete tile layout and precinct map.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="sequence">The tile-wide packet marker state.</param>
    /// <param name="storage">The retained precinct states and codeword fragments.</param>
    /// <param name="token">Cancels packet decoding and rendering.</param>
    /// <exception cref="InvalidDataException">A progression is read before its POC or leaves packets undeclared.</exception>
    private static void ReadProgressions(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        const int Groups = (Jpeg2000Header.MaximumDecodedLevels + 1) * Jpeg2000Header.MaximumNativeComponents;
        var components = layout.Order.Components;
        Span<ushort> working = stackalloc ushort[Groups];
        using var layerStorage = new Jpeg2000LayerBuffer<ushort>(working);
        var priorLayers = layerStorage.Scratch(layout.Levels * components);
        priorLayers.Clear();
        var progressions = packets.Progressions();
        var limits = new Jpeg2000ProgressionVolumesLimits(layout.Levels, components, layout.Layers);
        while (!packets.RecoveredEnd && progressions.TryRead(limits, out var volume))
        {
            token.ThrowIfCancellationRequested();
            if (progressions.Part > packets.Part)
            {
                throw new InvalidDataException("JPEG 2000 progression volumes are not declared before their packets.");
            }

            var window = new Window(volume, priorLayers, components);
            var firstLayer = window.EarliestLayer();
            if (firstLayer >= volume.EndLayer)
            {
                continue;
            }

            if (volume.Order <= Jpeg2000Progression.ResolutionLayerComponentPosition)
            {
                ReadLinearWindow(ref packets, layout, window, firstLayer, ref sequence, ref storage, token);
            }
            else
            {
                ReadPositionWindow(ref packets, layout, window, ref sequence, ref storage, token);
            }

            window.Complete();
        }

        if (!packets.CanRecover || !packets.IsComplete)
        {
            ValidateProgressionCoverage(layout, priorLayers);
        }

        Render(packets.Source, layout, planes, ref storage, token);
    }

    /// <summary>Requires a declaration for every layer of each nonempty tile-component resolution.</summary>
    /// <param name="layout">The tile's actual packet geometry.</param>
    /// <param name="priorLayers">The layer count reached by all preceding volumes.</param>
    /// <exception cref="InvalidDataException">The POC bounds leave a packet outside every progression volume.</exception>
    private static void ValidateProgressionCoverage(scoped TileLayout layout, scoped ReadOnlySpan<ushort> priorLayers)
    {
        var components = layout.Order.Components;
        for (var resolution = 0; resolution < layout.Levels; resolution++)
        {
            for (var component = 0; component < components; component++)
            {
                if (priorLayers[(resolution * components) + component] != layout.Layers && layout.GetResolution(resolution, component).Cells != 0)
                {
                    throw new InvalidDataException("JPEG 2000 progression volumes do not cover all tile packets.");
                }
            }
        }
    }

    /// <summary>Walks one bounded LRCP or RLCP volume, skipping layers sent by earlier volumes.</summary>
    /// <param name="packets">The remaining packet bytes.</param>
    /// <param name="layout">The tile geometry and precinct map.</param>
    /// <param name="window">The POC bounds and previously consumed layers.</param>
    /// <param name="firstLayer">The earliest layer any selected group still needs.</param>
    /// <param name="sequence">The tile-wide SOP sequence.</param>
    /// <param name="storage">The persistent precinct state.</param>
    /// <param name="token">Cancels packet traversal.</param>
    private static void ReadLinearWindow(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Window window,
        int firstLayer,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var volume = window.Volume;
        var resolutionFirst = volume.Order == Jpeg2000Progression.ResolutionLayerComponentPosition;
        var first = resolutionFirst ? volume.FirstResolution : firstLayer;
        var end = resolutionFirst ? volume.EndResolution : volume.EndLayer;
        var minorFirst = resolutionFirst ? firstLayer : volume.FirstResolution;
        var minorEnd = resolutionFirst ? volume.EndLayer : volume.EndResolution;
        for (var major = first; major < end; major++)
        {
            for (var minor = minorFirst; minor < minorEnd; minor++)
            {
                var address = resolutionFirst ? new ResolutionLayer(major, minor) : new(minor, major);
                ReadWindowLayer(ref packets, layout, window, address, ref sequence, ref storage, token);
                if (packets.RecoveredEnd)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Reads a layer in each component whose corresponding packets were not sent earlier.</summary>
    /// <param name="packets">The remaining packet bytes.</param>
    /// <param name="layout">The tile geometry and precinct map.</param>
    /// <param name="window">The component bounds and previously consumed layers.</param>
    /// <param name="address">The selected resolution and layer.</param>
    /// <param name="sequence">The tile-wide SOP sequence.</param>
    /// <param name="storage">The persistent precinct state.</param>
    /// <param name="token">Cancels traversal.</param>
    private static void ReadWindowLayer(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Window window,
        ResolutionLayer address,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        for (var component = window.Volume.FirstComponent; component < window.Volume.EndComponent && !packets.RecoveredEnd; component++)
        {
            if (address.Layer >= window.FirstLayer(address.Resolution, component))
            {
                ReadComponentLayer(ref packets, layout, new(address.Resolution, component, 0, 0), address.Layer, ref sequence, ref storage, token);
            }
        }
    }

    /// <summary>Allocates one reusable cursor per component-resolution group for a spatial POC volume.</summary>
    /// <param name="packets">The remaining packet bytes.</param>
    /// <param name="layout">The tile geometry and precinct map.</param>
    /// <param name="window">The progression bounds and previously consumed layers.</param>
    /// <param name="sequence">The tile-wide SOP sequence.</param>
    /// <param name="storage">Persistent precinct state.</param>
    /// <param name="token">Cancels traversal.</param>
    private static void ReadPositionWindow(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Window window,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var count = (window.Volume.EndResolution - window.Volume.FirstResolution) * window.ComponentCount;
        Jpeg2000PositionOrderCursor[]? rented = null;
        try
        {
            Span<Jpeg2000PositionOrderCursor> cursors = count <= StackResolutionGrids
                ? stackalloc Jpeg2000PositionOrderCursor[count]
                : (rented = ArrayPool<Jpeg2000PositionOrderCursor>.Shared.Rent(count)).AsSpan(0, count);
            ReadWindowCursors(ref packets, layout, window, cursors, ref sequence, ref storage, token);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<Jpeg2000PositionOrderCursor>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Merges eligible precincts in a spatial volume without visiting vacant reference-grid positions.</summary>
    /// <param name="packets">The remaining packet bytes.</param>
    /// <param name="layout">The actual tile geometry and precinct map.</param>
    /// <param name="window">The progression bounds and previously consumed layers.</param>
    /// <param name="cursors">The raster cursors in resolution-major order.</param>
    /// <param name="sequence">The tile-wide SOP sequence.</param>
    /// <param name="storage">Persistent precinct state.</param>
    /// <param name="token">Cancels traversal.</param>
    private static void ReadWindowCursors(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Window window,
        scoped Span<Jpeg2000PositionOrderCursor> cursors,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var order = layout.Order with { Components = window.ComponentCount, Progression = window.Volume.Order };
        layout.ValidateSpatialSampling();
        InitializeWindowCursors(layout, window, cursors);
        for (var index = Jpeg2000PositionOrder.NextSampled(cursors, order); index >= 0; index = Jpeg2000PositionOrder.NextSampled(cursors, order))
        {
            ref var cursor = ref cursors[index];
            var resolution = window.Volume.FirstResolution + (index / order.Components);
            var component = window.Volume.FirstComponent + cursor.Component;
            var address = new Jpeg2000LayerStorageAddress(resolution, component, cursor.Column, cursor.Row);
            for (var layer = window.FirstLayer(resolution, component); layer < window.Volume.EndLayer; layer++)
            {
                ReadOne(ref packets, layout, address, layer, ref sequence, ref storage, token);
                if (packets.RecoveredEnd)
                {
                    return;
                }
            }

            var grid = layout.GetResolution(resolution, component).Grid;
            cursor = Jpeg2000PositionOrder.AdvanceSampled(cursor, grid, layout.Project(resolution, component));
        }
    }

    /// <summary>Starts the raster cursors only for groups with packets inside the current POC volume.</summary>
    /// <param name="layout">The tile's actual component grids.</param>
    /// <param name="window">The progression range and already sent layer counts.</param>
    /// <param name="cursors">The writable cursor table.</param>
    private static void InitializeWindowCursors(scoped TileLayout layout, scoped Window window, Span<Jpeg2000PositionOrderCursor> cursors)
    {
        var components = window.ComponentCount;
        var volume = window.Volume;
        for (var index = 0; index < cursors.Length; index++)
        {
            var resolution = Math.DivRem(index, components, out var relative) + volume.FirstResolution;
            var component = volume.FirstComponent + relative;
            var grid = window.FirstLayer(resolution, component) < volume.EndLayer
                ? layout.GetResolution(resolution, component).Grid
                : default;
            cursors[index] = Jpeg2000PositionOrder.StartSampled(grid, layout.Project(resolution, component), relative);
        }
    }

    /// <summary>Decodes linear single-layer packets without storing tag trees or codeword positions across packets.</summary>
    /// <param name="packets">The tile's packet stream.</param>
    /// <param name="layout">The precomputed tile layout.</param>
    /// <param name="planes">The tile coefficient planes.</param>
    /// <param name="sequence">The tile packet marker state.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadDirectLinear(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        CancellationToken token)
    {
        for (var level = 0; level < layout.Levels; level++)
        {
            for (var component = 0; component < layout.Order.Components; component++)
            {
                ref readonly var resolution = ref layout.GetResolution(level, component);
                if (resolution.Cells == 0)
                {
                    continue;
                }

                var plane = layout.KeepResolution(level, component) ? layout.GetPlane(planes, component) : default;
                var bands = layout.GetBands(level, component);
                Jpeg2000Tile.ReadPrecinctGrid(ref packets, bands, resolution.Grid, resolution.BlockSize, plane, ref sequence, token);
            }
        }
    }

    /// <summary>Precomputes the band and precinct layout and checks the minimum packet-byte budget.</summary>
    /// <param name="quantization">The effective quantization settings.</param>
    /// <param name="plan">The tile bounds and coding parameters.</param>
    /// <param name="resolutions">The per-resolution layouts to fill.</param>
    /// <param name="bands">The full subband rectangles to fill.</param>
    /// <param name="maximumSlots">The maximum possible number of packet addresses from the available bytes and layer count.</param>
    /// <returns>The number of precinct addresses across all components and resolutions.</returns>
    /// <exception cref="InvalidDataException">There are too few packet bytes for the declared layout.</exception>
    private static int PrepareLayout(
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        Span<Resolution> resolutions,
        Span<Jpeg2000TileBand> bands,
        int maximumSlots)
    {
        var slots = 0;
        var groupLength = bands.Length / resolutions.Length;
        for (var level = 0; level < resolutions.Length; level++)
        {
            var current = plan.Bounds.Reduce(plan.Coding.Levels - level);
            if (!current.HasSamples)
            {
                resolutions[level] = default;
                continue;
            }

            var resolution = PrepareResolution(current, plan.Coding, level, slots, plan.Components, maximumSlots);
            resolutions[level] = resolution;
            Jpeg2000Subbands.PrepareComponents(current, level, quantization, resolution.BlockSize, bands.Slice(level * groupLength, groupLength));
            slots += resolution.Cells * plan.Components;
        }

        return slots;
    }

    /// <summary>Prepares one precinct grid and subband group for every component at each resolution.</summary>
    /// <param name="quantization">The effective quantizers.</param>
    /// <param name="plan">The tile's coding parameters.</param>
    /// <param name="resolutions">The component grids in resolution-major order.</param>
    /// <param name="bands">The subband groups in the same order.</param>
    /// <param name="sampled">The full-resolution component geometry.</param>
    /// <param name="maximumSlots">The largest possible number of packet addresses.</param>
    /// <returns>The number of precinct addresses across all components and resolutions.</returns>
    private static int PrepareSampledLayout(
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        Span<Resolution> resolutions,
        Span<Jpeg2000TileBand> bands,
        ReadOnlySpan<Jpeg2000SampledTileComponent> sampled,
        int maximumSlots)
    {
        var slots = 0;
        for (var level = 0; level <= plan.Coding.Levels; level++)
        {
            for (var component = 0; component < sampled.Length; component++)
            {
                var index = (level * sampled.Length) + component;
                ref readonly var channel = ref sampled[component];
                var bounds = level <= channel.Coding.Levels ? channel.Bounds.Reduce(channel.Coding.Levels - level) : default;
                if (!bounds.HasSamples)
                {
                    resolutions[index] = default;
                    continue;
                }

                var resolution = PrepareResolution(bounds, channel.Coding, level, slots, 1, maximumSlots);
                resolutions[index] = resolution;
                _ = Jpeg2000Subbands.PrepareComponent(bounds, level, quantization, component, resolution.BlockSize, bands.Slice(index * DetailBands, DetailBands));
                slots += resolution.Cells;
            }
        }

        return slots;
    }

    /// <summary>Builds a grid and verifies its packet count before multiplying its dimensions in 32 bits.</summary>
    /// <param name="bounds">The nonempty resolution bounds.</param>
    /// <param name="coding">The effective precinct and block partition.</param>
    /// <param name="level">The zero-based resolution index.</param>
    /// <param name="start">The first entry in the address map.</param>
    /// <param name="gridUsers">The number of components sharing the grid.</param>
    /// <param name="maximumSlots">The largest possible number of packet addresses.</param>
    /// <returns>The verified precinct and code-block geometry.</returns>
    /// <exception cref="InvalidDataException">There are too few packet bytes for the precincts.</exception>
    private static Resolution PrepareResolution(Jpeg2000Bounds bounds, in Jpeg2000HeaderCoding coding, int level, int start, int gridUsers, int maximumSlots)
    {
        var grid = Jpeg2000PrecinctGrid.Create(bounds, coding.Precincts.Get(level));
        var cells = (long)grid.Count.Width * grid.Count.Height;
        if (cells > (maximumSlots - start) / gridUsers)
        {
            throw new InvalidDataException("Not enough JPEG 2000 packet headers for the declared quality layers.");
        }

        return new(grid, grid.LimitBlocks(coding.BlockSize, level), start, (int)cells, gridUsers == 1 ? 0 : (int)cells, coding.BlockStyle);
    }

    /// <summary>Traverses LRCP or RLCP in layer-first or resolution-first order (T.800 B.12.1.1–2).</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The resolution bounds and persistent address map.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="sequence">The SOP sequence shared by every part of the tile.</param>
    /// <param name="storage">The persistent precinct and code-block state.</param>
    /// <param name="token">Cancels packet traversal.</param>
    private static void ReadLinear(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        if (layout.Layers == 1 || layout.Order.Progression == Jpeg2000Progression.ResolutionLayerComponentPosition)
        {
            ReadResolutionFirst(ref packets, layout, planes, ref sequence, ref storage, token);
            return;
        }

        for (var layer = 0; layer < layout.Layers && !packets.RecoveredEnd; layer++)
        {
            for (var resolution = 0; resolution < layout.Levels && !packets.RecoveredEnd; resolution++)
            {
                ReadResolutionLayer(ref packets, layout, resolution, layer, ref sequence, ref storage, token);
            }
        }

        Render(packets.Source, layout, planes, ref storage, token);
    }

    /// <summary>Reads one full resolution at a time, releasing its packet state for whole-plane decoding.</summary>
    /// <param name="packets">The bounded packet stream.</param>
    /// <param name="layout">The tile geometry.</param>
    /// <param name="planes">The full-plane destination, or empty for a row consumer.</param>
    /// <param name="sequence">The SOP marker state.</param>
    /// <param name="storage">The persistent block state.</param>
    /// <param name="token">Cancels traversal.</param>
    private static void ReadResolutionFirst(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        for (var resolution = 0; resolution < layout.Levels && !packets.RecoveredEnd; resolution++)
        {
            for (var layer = 0; layer < layout.Layers && !packets.RecoveredEnd; layer++)
            {
                ReadResolutionLayer(ref packets, layout, resolution, layer, ref sequence, ref storage, token);
            }

            if (layout.Retain)
            {
                continue;
            }

            Render(packets.Source, layout, planes, ref storage, token);
            storage.Reset();
        }
    }

    /// <summary>Reads all components' packets in raster precinct order for one resolution and layer.</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The shared tile layout.</param>
    /// <param name="resolution">The resolution index.</param>
    /// <param name="layer">The quality layer index.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">The persistent packet state.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadResolutionLayer(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        int resolution,
        int layer,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        for (var component = 0; component < layout.Order.Components && !packets.RecoveredEnd; component++)
        {
            ReadComponentLayer(ref packets, layout, new(resolution, component, 0, 0), layer, ref sequence, ref storage, token);
        }
    }

    /// <summary>Reads a single component-resolution layer in precinct raster order.</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The shared tile layout.</param>
    /// <param name="address">The selected component and resolution.</param>
    /// <param name="layer">The quality layer index.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">The persistent packet state.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadComponentLayer(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        Jpeg2000LayerStorageAddress address,
        int layer,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var grid = layout.GetResolution(address.Resolution, address.Component).Grid.Count;
        for (var row = 0; row < grid.Height; row++)
        {
            for (var column = 0; column < grid.Width; column++)
            {
                ReadOne(ref packets, layout, address with { Column = column, Row = row }, layer, ref sequence, ref storage, token);
                if (packets.RecoveredEnd)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Traverses RPCL, PCRL or CPRL, completing the layers at each position before advancing (T.800 B.12.1.3–5).</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The tile bounds and precinct map.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">The persistent packet state.</param>
    /// <param name="token">Cancels packet traversal.</param>
    private static void ReadByPosition(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        Span<Jpeg2000PositionOrderCursor> cursorStorage = stackalloc Jpeg2000PositionOrderCursor[Jpeg2000Header.MaximumDecodedLevels + 1];
        var cursors = cursorStorage[..layout.Levels];
        var levels = cursors.Length - 1;
        for (var level = 0; level < cursors.Length; level++)
        {
            cursors[level] = Jpeg2000PositionOrder.Start(layout.GetResolution(level, 0).Grid, layout.Order.Tile, levels - level);
        }

        for (var resolution = Jpeg2000PositionOrder.Next(cursors, layout.Order.Progression);
            resolution >= 0 && !packets.RecoveredEnd;
            resolution = Jpeg2000PositionOrder.Next(cursors, layout.Order.Progression))
        {
            ref var cursor = ref cursors[resolution];
            var address = new Jpeg2000LayerStorageAddress(resolution, cursor.Component, cursor.Column, cursor.Row);
            ReadPositionLayers(ref packets, layout, address, planes, ref sequence, ref storage, token);
            cursor = Jpeg2000PositionOrder.Advance(cursor, layout.GetResolution(resolution, 0).Grid, levels - resolution, layout.Order);
        }
    }

    /// <summary>Merges the independently sampled component grids without walking vacant reference-grid positions.</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The tile with distinct resolution grids.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="sequence">The SOP sequence shared by the tile.</param>
    /// <param name="storage">The reusable state for the active precinct.</param>
    /// <param name="token">Cancels packet traversal.</param>
    private static void ReadSampledPositions(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var length = layout.Levels * layout.Order.Components;
        Jpeg2000PositionOrderCursor[]? rented = null;
        try
        {
            Span<Jpeg2000PositionOrderCursor> cursors = length <= StackResolutionGrids
                ? stackalloc Jpeg2000PositionOrderCursor[length]
                : (rented = ArrayPool<Jpeg2000PositionOrderCursor>.Shared.Rent(length)).AsSpan(0, length);
            ReadSampledCursors(ref packets, layout, planes, cursors, ref sequence, ref storage, token);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<Jpeg2000PositionOrderCursor>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Traverses position-ordered packets on independent component lattices (T.800 B.12.1.3–5).</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The tile layout.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="cursors">One cursor for each component and resolution.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">Reusable code-block and precinct state.</param>
    /// <param name="token">Cancels packet traversal.</param>
    private static void ReadSampledCursors(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped Span<Jpeg2000PositionOrderCursor> cursors,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var count = layout.Order.Components;
        for (var index = 0; index < cursors.Length; index++)
        {
            var level = Math.DivRem(index, count, out var component);
            cursors[index] = Jpeg2000PositionOrder.StartSampled(layout.GetResolution(level, component).Grid, layout.Project(level, component), component);
        }

        for (var index = Jpeg2000PositionOrder.NextSampled(cursors, layout.Order);
            index >= 0 && !packets.RecoveredEnd;
            index = Jpeg2000PositionOrder.NextSampled(cursors, layout.Order))
        {
            ref var cursor = ref cursors[index];
            var resolution = index / count;
            var address = new Jpeg2000LayerStorageAddress(resolution, cursor.Component, cursor.Column, cursor.Row);
            ReadPositionLayers(ref packets, layout, address, planes, ref sequence, ref storage, token);
            var grid = layout.GetResolution(resolution, cursor.Component).Grid;
            cursor = Jpeg2000PositionOrder.AdvanceSampled(cursor, grid, layout.Project(resolution, cursor.Component));
        }
    }

    /// <summary>Decodes all layers of one spatial address and releases its precinct state before advancing.</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The tile layout.</param>
    /// <param name="address">The active precinct.</param>
    /// <param name="planes">The destination coefficient planes.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">The reusable precinct state.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadPositionLayers(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        Jpeg2000LayerStorageAddress address,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        ReadAddressLayers(ref packets, layout, address, ref sequence, ref storage, token);
        if (layout.Retain || storage.Precincts.IsEmpty)
        {
            return;
        }

        if (layout.KeepResolution(address.Resolution, address.Component))
        {
            Render(packets.Source, layout, planes, ref storage, token);
        }

        storage.Reset();
        layout.Map[0] = 0;
    }

    /// <summary>Reads the contiguous layers at one address, scanning runs of unmarked empty headers together.</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The precinct layout and number of layers.</param>
    /// <param name="address">The precinct and component whose layers are grouped together.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">Reusable state for the active precinct.</param>
    /// <param name="token">Cancels packet traversal.</param>
    private static void ReadAddressLayers(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        Jpeg2000LayerStorageAddress address,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var layer = 0;
        while (layer < layout.Layers && !packets.RecoveredEnd)
        {
            var source = packets.Available;
            if (!packets.UsesPackedHeaders && sequence.Markers == Jpeg2000PacketMarkers.None && !source.IsEmpty && source[0] < Jpeg2000Packet.Present)
            {
                token.ThrowIfCancellationRequested();
                var skipped = Jpeg2000Packet.CountEmptyPackets(source, layout.Layers - layer);
                packets.Advance(skipped);
                layer += skipped;
                continue;
            }

            ReadOne(ref packets, layout, address, layer, ref sequence, ref storage, token);
            layer++;
        }
    }

    /// <summary>Reads one packet; empty packets leave their precinct's persistent state untouched.</summary>
    /// <param name="packets">The remaining tile packets.</param>
    /// <param name="layout">The shared tile layout.</param>
    /// <param name="address">The precinct's component, resolution and location.</param>
    /// <param name="layer">The quality layer index.</param>
    /// <param name="sequence">The tile's SOP sequence.</param>
    /// <param name="storage">The persistent packet state.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadOne(
        scoped ref Jpeg2000PacketStream packets,
        scoped TileLayout layout,
        Jpeg2000LayerStorageAddress address,
        int layer,
        scoped ref Jpeg2000PacketSequence sequence,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (packets.CanRecover && packets.IsComplete)
        {
            packets.FinishAbbreviated();
            return;
        }

        var packet = packets.Open(ref sequence);
        var empty = Jpeg2000Packet.EmptyHeaderLength(packet.Header, sequence.RequiresEndOfPacketHeader, packet.Abbreviated);
        if (empty != 0)
        {
            packets.AdvancePacket(packet, new(empty, 0));
            return;
        }

        Span<Jpeg2000TileBand> bandStorage = stackalloc Jpeg2000TileBand[DetailBands];
        Span<ImageSize> gridStorage = stackalloc ImageSize[DetailBands];
        ref readonly var resolution = ref layout.GetResolution(address.Resolution, address.Component);
        var bands = ClipBands(layout, address, resolution, bandStorage);
        var grids = gridStorage[..bands.Length];
        for (var band = 0; band < bands.Length; band++)
        {
            grids[band] = Jpeg2000Subbands.Grid(bands[band], resolution.BlockSize);
        }

        var entry = FindPrecinct(layout, address, resolution, grids, ref storage);
        var work = new Jpeg2000LayerPacketLayout(bands, grids, storage.Precincts[entry - 1], layer, resolution.Style, layout.KeepResolution(address.Resolution, address.Component));
        var used = Jpeg2000LayerPacket.Read(packet, work, sequence.RequiresEndOfPacketHeader, ref storage, token);
        packets.AdvancePacket(packet, used);
    }

    /// <summary>Finds or initializes the precinct state for a nonempty packet.</summary>
    /// <param name="layout">The tile's dense or recovery-only sparse map.</param>
    /// <param name="address">The packet's precinct address.</param>
    /// <param name="resolution">The component resolution and precinct strides.</param>
    /// <param name="grids">The active band block grids.</param>
    /// <param name="storage">The mutable precinct state.</param>
    /// <returns>The one-based precinct entry.</returns>
    private static int FindPrecinct(
        scoped TileLayout layout,
        Jpeg2000LayerStorageAddress address,
        in Resolution resolution,
        scoped ReadOnlySpan<ImageSize> grids,
        scoped ref Jpeg2000LayerStorage storage)
    {
        if (layout.Sparse is { } sparse)
        {
            ref var active = ref CollectionsMarshal.GetValueRefOrAddDefault(sparse, address, out _);
            if (active == 0)
            {
                active = storage.AddPrecinct(address, grids);
            }

            return active;
        }

        var index = layout.Map.Length == 1
            ? 0
            : resolution.Start + (address.Component * resolution.ComponentStride) + (address.Row * resolution.Grid.Count.Width) + address.Column;
        ref var entry = ref layout.Map[index];
        if (entry == 0)
        {
            entry = storage.AddPrecinct(address, grids);
        }

        return entry;
    }

    /// <summary>Clips the full subbands of a resolution to an active precinct.</summary>
    /// <param name="layout">The full subband table in resolution order.</param>
    /// <param name="address">The precinct address.</param>
    /// <param name="resolution">The precinct and block layout of the resolution.</param>
    /// <param name="scratch">The caller's storage for clipped bands.</param>
    /// <returns>The populated clip records in packet order.</returns>
    private static Span<Jpeg2000TileBand> ClipBands(
        scoped TileLayout layout,
        Jpeg2000LayerStorageAddress address,
        in Resolution resolution,
        Span<Jpeg2000TileBand> scratch)
    {
        var bands = layout.GetBands(address.Resolution, address.Component);
        var clipped = scratch[..bands.Length];
        var precinct = resolution.Grid.Get(address.Column, address.Row);
        Jpeg2000PrecinctBands.Clip(resolution.Grid.Bounds, precinct, bands, resolution.BlockSize, clipped);
        return clipped;
    }

    /// <summary>Decodes the active precincts into their component planes after all quality layers have been parsed.</summary>
    /// <param name="source">The original packet bytes.</param>
    /// <param name="layout">The subband and precinct layout.</param>
    /// <param name="planes">The writable planes in component order.</param>
    /// <param name="storage">The stored codewords and reusable scratch.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void Render(
        ReadOnlySpan<byte> source,
        scoped TileLayout layout,
        scoped Jpeg2000TileCoefficientBuffer planes,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        if (planes.IsEmpty)
        {
            return;
        }

        Span<Jpeg2000TileBand> bandStorage = stackalloc Jpeg2000TileBand[DetailBands];
        foreach (ref readonly var active in storage.Precincts)
        {
            token.ThrowIfCancellationRequested();
            var address = active.Address;
            if (!layout.KeepResolution(address.Resolution, address.Component))
            {
                continue;
            }

            ref readonly var resolution = ref layout.GetResolution(address.Resolution, address.Component);
            var bands = ClipBands(layout, address, resolution, bandStorage);
            var plane = layout.GetPlane(planes, address.Component);
            var start = active.FirstBlock;
            foreach (ref readonly var band in bands)
            {
                var grid = Jpeg2000Subbands.Grid(band, resolution.BlockSize);
                var target = new BandTarget(grid, resolution.BlockSize, start, resolution.Style);
                DecodeBand(source, band, target, plane, ref storage, token);
                start += grid.Width * grid.Height;
            }
        }
    }

    /// <summary>Places each included code-block into its coefficient plane using all contributed coding passes.</summary>
    /// <param name="source">The original packet bytes.</param>
    /// <param name="band">The clipped subband in the output plane.</param>
    /// <param name="target">The block grid and offset into persistent state.</param>
    /// <param name="plane">The destination component plane.</param>
    /// <param name="storage">The stored codewords and reusable scratch.</param>
    /// <param name="token">Cancels code-block decoding.</param>
    private static void DecodeBand(
        ReadOnlySpan<byte> source,
        in Jpeg2000TileBand band,
        in BandTarget target,
        scoped Jpeg2000TileComponentPlane plane,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var index = target.Start;
        for (var y = 0; y < target.Grid.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = Jpeg2000Subbands.Row(band, y, target.BlockSize.Height);
            for (var x = 0; x < target.Grid.Width; x++)
            {
                ref readonly var block = ref storage.Blocks[index];
                index++;
                if (block.Passes == 0)
                {
                    continue;
                }

                var bounds = Jpeg2000Subbands.Block(band, x, row, target.BlockSize.Width);
                var segments = storage.OpenSegments(source, block);
                var packet = new Jpeg2000Packet(0, 0, block.Passes, block.Planes);
                var style = Jpeg2000HighThroughputCoding.ForBlock(target.Style, block.HighThroughputCleanup);
                if (plane.WideSamples.IsEmpty)
                {
                    Jpeg2000Block.Decode(ref segments, packet, bounds, plane.Samples, plane.Width, style, token);
                }
                else
                {
                    Jpeg2000Block.DecodeWide(ref segments, packet, bounds, plane.WideSamples, plane.Width, style, token);
                }
            }
        }
    }

    /// <summary>Locates each coded block in its subband instead of reconstructing a whole coefficient plane.</summary>
    /// <param name="layout">The precinct and subband geometry.</param>
    /// <param name="metadata">The band positions used by the row cache.</param>
    /// <param name="storage">The packet state with all block contributions.</param>
    /// <param name="catalog">The index to populate.</param>
    /// <param name="token">Cancels cataloguing.</param>
    private static void IndexBlocks(
        scoped TileLayout layout,
        scoped Span<Jpeg2000RowBlockIndexBand> metadata,
        scoped ref Jpeg2000LayerStorage storage,
        scoped ref Jpeg2000RowBlockIndex catalog,
        CancellationToken token)
    {
        var stride = metadata.Length / layout.Order.Components;
        Span<Jpeg2000TileBand> bandStorage = stackalloc Jpeg2000TileBand[DetailBands];
        foreach (ref readonly var active in storage.Precincts)
        {
            token.ThrowIfCancellationRequested();
            var address = active.Address;
            if (!layout.KeepResolution(address.Resolution, address.Component))
            {
                continue;
            }

            ref readonly var resolution = ref layout.GetResolution(address.Resolution, address.Component);
            var bands = ClipBands(layout, address, resolution, bandStorage);
            var full = layout.GetBands(address.Resolution, address.Component);
            var bandIndex = (address.Component * stride) + Jpeg2000Subbands.FirstBand(address.Resolution);
            var start = active.FirstBlock;
            for (var index = 0; index < bands.Length; index++)
            {
                var grid = Jpeg2000Subbands.Grid(bands[index], resolution.BlockSize);
                var target = new BandTarget(grid, resolution.BlockSize, start, resolution.Style);
                var identifier = bandIndex + index;
                var top = GetBandTop(resolution.Grid.Bounds, bands[index].Kind);
                metadata[identifier] = new(top, full[index].Width, full[index].Height, resolution.BlockSize.Height, full[index].Inset.Height);
                IndexBand(bands[index], full[index], target, identifier, storage.Blocks, ref catalog);
                start += grid.Width * grid.Height;
            }
        }

        catalog.Sort();
    }

    /// <summary>Translates code-block coordinates from the packed plane to their native subband stripe.</summary>
    /// <param name="band">The precinct-clipped subband.</param>
    /// <param name="full">The complete subband within the tile.</param>
    /// <param name="target">The clipped grid and coding settings used for these blocks.</param>
    /// <param name="identifier">The component-major subband index.</param>
    /// <param name="blocks">The retained packet block states.</param>
    /// <param name="catalog">The catalog receiving nonempty blocks.</param>
    private static void IndexBand(
        in Jpeg2000TileBand band,
        in Jpeg2000TileBand full,
        in BandTarget target,
        int identifier,
        scoped ReadOnlySpan<Jpeg2000LayerStorageBlock> blocks,
        scoped ref Jpeg2000RowBlockIndex catalog)
    {
        var entry = target.Start;
        var height = target.BlockSize.Height;
        for (var y = 0; y < target.Grid.Height; y++)
        {
            var row = Jpeg2000Subbands.Row(band, y, height);
            var group = Jpeg2000RowBlockIndex.GroupOf(row.Top - full.Top, full.Inset.Height, height, out var offset);
            for (var x = 0; x < target.Grid.Width; x++, entry++)
            {
                ref readonly var block = ref blocks[entry];
                if (block.Passes == 0)
                {
                    continue;
                }

                var bounds = Jpeg2000Subbands.Block(band, x, row, target.BlockSize.Width);
                var style = Jpeg2000HighThroughputCoding.ForBlock(target.Style, block.HighThroughputCleanup);
                catalog.Add(identifier, group, bounds with { Left = bounds.Left - full.Left, Top = offset }, entry, style, block.Scratch);
            }
        }
    }

    /// <summary>Finds a band's first absolute vertical coordinate (T.800 B.5).</summary>
    /// <param name="bounds">The band's resolution rectangle.</param>
    /// <param name="kind">The orientation of the band.</param>
    /// <returns>The band's first native row coordinate.</returns>
    private static uint GetBandTop(Jpeg2000Bounds bounds, Jpeg2000Tile.BandKind kind) => kind switch
    {
        Jpeg2000Tile.BandKind.Low => bounds.Top,
        Jpeg2000Tile.BandKind.Horizontal => (bounds.Top >> 1) + (bounds.Top & 1),
        _ => bounds.Top >> 1,
    };

    /// <summary>The writable layout tables for a quality-layered tile.</summary>
    /// <param name="target">The whole-plane destination or row band metadata.</param>
    /// <param name="sampled">The independent component grids.</param>
    /// <param name="resolutions">Scratch space for resolution grids.</param>
    /// <param name="bands">Scratch space for subband geometries.</param>
    private readonly ref struct LayoutScratch(Jpeg2000PacketTarget target, ReadOnlySpan<Jpeg2000SampledTileComponent> sampled, Span<Resolution> resolutions, Span<Jpeg2000TileBand> bands)
    {
        /// <summary>Gets the coefficient destination for the packet reader.</summary>
        internal Jpeg2000PacketTarget Target { get; } = target;

        /// <summary>Gets the independent component sampling geometries.</summary>
        internal ReadOnlySpan<Jpeg2000SampledTileComponent> Sampled { get; } = sampled;

        /// <summary>Gets the resolution grid table.</summary>
        internal Span<Resolution> Resolutions { get; } = resolutions;

        /// <summary>Gets the subband geometry table.</summary>
        internal Span<Jpeg2000TileBand> Bands { get; } = bands;
    }

    /// <summary>The layout and precinct address map for a quality-layered tile.</summary>
    /// <param name="order">The tile bounds and progression order.</param>
    /// <param name="plan">The tile coding and reduced output geometry.</param>
    /// <param name="resolutions">The per-resolution layouts.</param>
    /// <param name="bands">The full subband geometries.</param>
    /// <param name="sampled">The distinct component grids, or empty when the components share their grid.</param>
    private readonly ref struct TileLayout(
        Jpeg2000PositionSequence order,
        in Jpeg2000TilePlan plan,
        ReadOnlySpan<Resolution> resolutions,
        ReadOnlySpan<Jpeg2000TileBand> bands,
        ReadOnlySpan<Jpeg2000SampledTileComponent> sampled)
    {
        /// <summary>The precomputed precinct geometry.</summary>
        private readonly ReadOnlySpan<Resolution> _resolutions = resolutions;

        /// <summary>The independently sampled planes, or none for a shared sample grid.</summary>
        private readonly ReadOnlySpan<Jpeg2000SampledTileComponent> _sampled = sampled;

        /// <summary>The dimensions of equally sampled coefficient planes.</summary>
        private readonly ImageSize _decodedSize = plan.DecodedBounds.Size;

        /// <summary>Gets the progression and shared bounds.</summary>
        internal Jpeg2000PositionSequence Order { get; } = order;

        /// <summary>Gets the number of quality layers.</summary>
        internal int Layers { get; } = plan.Coding.Layers;

        /// <summary>Gets whether the single-layer decoder can read each block immediately.</summary>
        internal bool UsesDefaultBlockCoding => _sampled.IsEmpty ? DefaultStyle == Jpeg2000BlockStyle.None : UsesDefaultComponentStyles();

        /// <summary>Gets which delimiter markers are present in the tile's packets.</summary>
        internal Jpeg2000PacketMarkers Markers { get; } = plan.Coding.Markers;

        /// <summary>Gets the total number of wavelet resolutions.</summary>
        internal int Levels { get; } = plan.Coding.Levels + 1;

        /// <summary>Gets the full subband geometries.</summary>
        internal ReadOnlySpan<Jpeg2000TileBand> Bands { get; } = bands;

        /// <summary>Gets the size of one resolution group in the subband table.</summary>
        internal int BandsPerResolution { get; } = bands.Length / (plan.Coding.Levels + 1);

        /// <summary>Gets the persistent address map.</summary>
        internal Span<int> Map { get; init; }

        /// <summary>Gets the actual received precincts when truncated input cannot bound the dense map.</summary>
        internal Dictionary<Jpeg2000LayerStorageAddress, int>? Sparse { get; init; }

        /// <summary>Gets whether codeword ranges must outlive packet traversal.</summary>
        internal bool Retain { get; init; }

        /// <summary>Gets the components whose coefficients must be kept.</summary>
        internal uint ComponentMask { get; init; }

        /// <summary>Gets whether all components share the same sample grid.</summary>
        internal bool HasSharedGrid => _sampled.IsEmpty;

        /// <summary>Gets the number of finest resolutions omitted from every component.</summary>
        private int Reduction { get; } = plan.Reduction;

        /// <summary>Gets the tile's default code-block coding options.</summary>
        private Jpeg2000BlockStyle DefaultStyle { get; } = plan.Coding.BlockStyle;

        /// <summary>Checks whether the packet's coefficients are needed at the requested output resolution.</summary>
        /// <param name="resolution">The resolution from coarsest to finest.</param>
        /// <param name="component">The component in packet order.</param>
        /// <returns>Whether the packet belongs to a retained resolution.</returns>
        internal bool KeepResolution(int resolution, int component) =>
            (ComponentMask == 0 || (component < Jpeg2000Header.MaximumNativeComponents && (ComponentMask & (1U << component)) != 0))
            && resolution <= (_sampled.IsEmpty ? Levels - 1 : _sampled[component].Coding.Levels) - Reduction;

        /// <summary>Finds the shared or component-specific geometry of one resolution.</summary>
        /// <param name="resolution">The resolution from coarsest to finest.</param>
        /// <param name="component">The component in packet order.</param>
        /// <returns>The precinct and code-block grid.</returns>
        internal ref readonly Resolution GetResolution(int resolution, int component) => ref _resolutions[_sampled.IsEmpty ? resolution : (resolution * _sampled.Length) + component];

        /// <summary>Finds the active band rectangles for one component and resolution.</summary>
        /// <param name="resolution">The resolution from coarsest to finest.</param>
        /// <param name="component">The component in packet order.</param>
        /// <returns>The one low band or the three detail bands.</returns>
        internal ReadOnlySpan<Jpeg2000TileBand> GetBands(int resolution, int component)
        {
            var group = Bands.Slice(resolution * BandsPerResolution, BandsPerResolution);
            return Jpeg2000Subbands.SelectComponent(group, resolution, component);
        }

        /// <summary>Finds the window of retained coefficients for one component.</summary>
        /// <param name="planes">The tile's complete coefficient storage.</param>
        /// <param name="component">The component in packet order.</param>
        /// <returns>The component's plane and row stride.</returns>
        internal Jpeg2000TileComponentPlane GetPlane(Jpeg2000TileCoefficientBuffer planes, int component)
        {
            if (!_sampled.IsEmpty)
            {
                ref readonly var channel = ref _sampled[component];
                return planes.GetPlane(channel.Offset, channel.Length, channel.ReducedBounds.Size.Width);
            }

            var area = _decodedSize.Width * _decodedSize.Height;
            return planes.GetPlane(component * area, area, _decodedSize.Width);
        }

        /// <summary>Computes the spacing of one component-resolution lattice in the tile reference grid.</summary>
        /// <param name="resolution">The resolution from coarsest to finest.</param>
        /// <param name="component">The component in packet order.</param>
        /// <returns>The tile origin and scaled spacing on both axes.</returns>
        internal Jpeg2000PositionOrderProjection Project(int resolution, int component)
        {
            if (_sampled.IsEmpty)
            {
                var spacing = 1UL << (Levels - 1 - resolution);
                return new(Order.Tile, spacing, spacing);
            }

            ref readonly var channel = ref _sampled[component];
            var shift = Math.Max(0, channel.Coding.Levels - resolution);
            return new(Order.Tile, (ulong)channel.Horizontal << shift, (ulong)channel.Vertical << shift);
        }

        /// <summary>Checks the sampling restriction of position-based progressions (T.800 B.12.1.3–5).</summary>
        /// <exception cref="InvalidDataException">A sampled component uses non-power-of-two spacing.</exception>
        internal void ValidateSpatialSampling()
        {
            foreach (ref readonly var channel in _sampled)
            {
                if (!BitOperations.IsPow2(channel.Horizontal) || !BitOperations.IsPow2(channel.Vertical))
                {
                    throw new InvalidDataException("Position-based JPEG 2000 packet order requires power-of-two sampling.");
                }
            }
        }

        /// <summary>Checks block styles on independent component grids.</summary>
        /// <returns>Whether every tile-component uses the default style.</returns>
        private bool UsesDefaultComponentStyles()
        {
            foreach (ref readonly var component in _sampled)
            {
                if (component.Coding.BlockStyle != Jpeg2000BlockStyle.None)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>A POC volume and the earlier high-water marks of its component-resolution groups.</summary>
    /// <param name="volume">The progression record's bounds and order.</param>
    /// <param name="priorLayers">The count of layers already sent for each group.</param>
    /// <param name="components">The component stride of each resolution.</param>
    private readonly ref struct Window(Jpeg2000ProgressionVolumesVolume volume, Span<ushort> priorLayers, int components)
    {
        /// <summary>The count of layers already present for each group.</summary>
        private readonly Span<ushort> _priorLayers = priorLayers;

        /// <summary>The number of component slots per resolution.</summary>
        private readonly int _components = components;

        /// <summary>Gets the packet bounds and order defined by POC.</summary>
        internal Jpeg2000ProgressionVolumesVolume Volume { get; } = volume;

        /// <summary>Gets the stride of the volume's position cursor table.</summary>
        internal int ComponentCount => Volume.EndComponent - Volume.FirstComponent;

        /// <summary>Finds the first layer still missing for all precincts in one group.</summary>
        /// <param name="resolution">The group's resolution.</param>
        /// <param name="component">The group's component.</param>
        /// <returns>The first unconsumed layer index.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int FirstLayer(int resolution, int component) => _priorLayers[(resolution * _components) + component];

        /// <summary>Finds the earliest pending layer across all the groups of the volume.</summary>
        /// <returns>The earliest layer to consider, or the layer limit when the entire volume was sent previously.</returns>
        internal int EarliestLayer()
        {
            var earliest = Volume.EndLayer;
            for (var resolution = Volume.FirstResolution; resolution < Volume.EndResolution; resolution++)
            {
                foreach (var layer in LayersAt(resolution))
                {
                    earliest = Math.Min(earliest, layer);
                }
            }

            return earliest;
        }

        /// <summary>Advances each group's layer count only after all its precincts in this volume have been processed.</summary>
        internal void Complete()
        {
            var end = (ushort)Volume.EndLayer;
            for (var resolution = Volume.FirstResolution; resolution < Volume.EndResolution; resolution++)
            {
                foreach (ref var group in LayersAt(resolution))
                {
                    group = Math.Max(group, end);
                }
            }
        }

        /// <summary>Gets the layer counts of the selected component range.</summary>
        /// <param name="resolution">The resolution index.</param>
        /// <returns>The selected group's layer counts.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private Span<ushort> LayersAt(int resolution) => _priorLayers.Slice((resolution * _components) + Volume.FirstComponent, ComponentCount);
    }

    /// <summary>Identifies one resolution and quality layer in a linear progression.</summary>
    /// <param name="Resolution">The resolution from coarsest to finest.</param>
    /// <param name="Layer">The quality layer index.</param>
    private readonly record struct ResolutionLayer(int Resolution, int Layer);

    /// <summary>The geometry and address range of a resolution.</summary>
    /// <param name="Grid">The clipped precinct grid.</param>
    /// <param name="BlockSize">The effective code-block dimensions.</param>
    /// <param name="Start">The resolution's first slot in the precinct map.</param>
    /// <param name="Cells">The number of precincts per component.</param>
    /// <param name="ComponentStride">The distance to another component's slots when they share a grid.</param>
    /// <param name="Style">The tile-component's code-block options.</param>
    private readonly record struct Resolution(Jpeg2000PrecinctGrid Grid, ImageSize BlockSize, int Start, int Cells, int ComponentStride, Jpeg2000BlockStyle Style);

    /// <summary>The location of a subband's code-blocks.</summary>
    /// <param name="Grid">The clipped block grid.</param>
    /// <param name="BlockSize">The effective block dimensions.</param>
    /// <param name="Start">The first persistent block state.</param>
    /// <param name="Style">The code-block coding options.</param>
    private readonly record struct BandTarget(ImageSize Grid, ImageSize BlockSize, int Start, Jpeg2000BlockStyle Style);
}
