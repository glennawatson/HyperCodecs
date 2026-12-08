// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Serializes the staged precincts and their layers in a Part 1 progression (T.800 B.12.1).</summary>
internal static class Jpeg2000EncodedPacketOrder
{
    /// <summary>The resolution-by-component cursor capacity for the stack-backed path.</summary>
    private const int StackGroups = (Jpeg2000Header.MaximumLevels + 1) * Jpeg2000Header.MaximumNativeComponents;

    /// <summary>Writes the tile's packets in the order signalled by COD.</summary>
    /// <param name="plan">The packet progression, quality layers and marker flags.</param>
    /// <param name="tile">The tile bounds on the reference grid.</param>
    /// <param name="storage">The staged precincts and writable packet stream.</param>
    /// <param name="token">Cancels between packets.</param>
    internal static void Write(
        in Jpeg2000EncodeTilePacketsPlan plan,
        Jpeg2000Bounds tile,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        // Empty packets do not identify their addresses in the header; only Nsop depends on their order.
        if (!plan.TracksGroups || storage.Blocks.Count == 0)
        {
            WriteLinear(storage.Packets.Items, plan, ref storage, token);
        }
        else if (plan.Progression == Jpeg2000Progression.ResolutionLayerComponentPosition)
        {
            WriteResolutionFirst(plan, ref storage, token);
        }
        else
        {
            WritePositionFirst(plan, tile, ref storage, token);
        }
    }

    /// <summary>Writes a range of resolution, component and raster positions for each layer.</summary>
    /// <param name="packets">The packet addresses in staging order.</param>
    /// <param name="plan">The layer count and marker flags.</param>
    /// <param name="storage">The staged codewords and writable packet stream.</param>
    /// <param name="token">Cancels between packets.</param>
    private static void WriteLinear(
        scoped ReadOnlySpan<Jpeg2000EncodeTilePacketsPacket> packets,
        in Jpeg2000EncodeTilePacketsPlan plan,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        for (var layer = 0; layer < plan.Layers; layer++)
        {
            var partition = new Jpeg2000EncodeQualityLayersLayer(layer, plan.Layers, plan.Markers, plan.Style);
            foreach (var packet in packets)
            {
                token.ThrowIfCancellationRequested();
                Jpeg2000EncodeQualityLayers.WritePacket(packet, partition, ref storage);
            }
        }
    }

    /// <summary>Writes all layers of one resolution before the next resolution (T.800 B.12.1.2).</summary>
    /// <param name="plan">The component and resolution counts.</param>
    /// <param name="storage">The staged packet addresses and writable stream.</param>
    /// <param name="token">Cancels between packets.</param>
    private static void WriteResolutionFirst(
        in Jpeg2000EncodeTilePacketsPlan plan,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        var groups = storage.Groups;
        var packets = storage.Packets.Items;
        for (var index = 0; index < groups.Length; index += plan.Components)
        {
            var next = index + plan.Components;
            var end = next == groups.Length ? packets.Length : groups[next].FirstPacket;
            WriteLinear(packets[groups[index].FirstPacket..end], plan, ref storage, token);
        }
    }

    /// <summary>Merges the active precinct grids without storing an order key per packet (T.800 B.12.1.3–5).</summary>
    /// <param name="plan">The position-based order and component count.</param>
    /// <param name="tile">The tile bounds in the reference grid.</param>
    /// <param name="storage">The staged packet addresses and writable stream.</param>
    /// <param name="token">Cancels between packets.</param>
    [SkipLocalsInit]
    private static void WritePositionFirst(
        in Jpeg2000EncodeTilePacketsPlan plan,
        Jpeg2000Bounds tile,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        var count = storage.Groups.Length;
        Jpeg2000PositionOrderCursor[]? rented = null;
        try
        {
            Span<Jpeg2000PositionOrderCursor> heads = count <= StackGroups
                ? stackalloc Jpeg2000PositionOrderCursor[StackGroups]
                : (rented = ArrayPool<Jpeg2000PositionOrderCursor>.Shared.Rent(count));
            WritePositionGroups(plan, tile, heads[..count], ref storage, token);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<Jpeg2000PositionOrderCursor>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Advances one cursor per resolution and component while writing packets.</summary>
    /// <param name="plan">The position-based order and component count.</param>
    /// <param name="tile">The tile bounds in the reference grid.</param>
    /// <param name="heads">The reusable precinct cursors.</param>
    /// <param name="storage">The staged packet addresses and writable stream.</param>
    /// <param name="token">Cancels between packets.</param>
    private static void WritePositionGroups(
        in Jpeg2000EncodeTilePacketsPlan plan,
        Jpeg2000Bounds tile,
        scoped Span<Jpeg2000PositionOrderCursor> heads,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        var groups = storage.Groups;
        var order = new Jpeg2000PositionSequence(tile, plan.Components, plan.Progression);
        for (var index = 0; index < heads.Length; index++)
        {
            var level = Math.DivRem(index, plan.Components, out var component);
            ref readonly var group = ref groups[index];
            heads[index] = Jpeg2000PositionOrder.StartSampled(group.Grid, Project(tile, group.Spacing, plan.Levels - level), component);
        }

        var packets = storage.Packets.Items;
        for (var index = Jpeg2000PositionOrder.NextSampled(heads, order); index >= 0; index = Jpeg2000PositionOrder.NextSampled(heads, order))
        {
            ref readonly var group = ref groups[index];
            ref var cursor = ref heads[index];
            var packet = packets[group.FirstPacket + (cursor.Row * group.Grid.Count.Width) + cursor.Column];
            WritePositionLayers(packet, plan, ref storage, token);
            var projection = Project(tile, group.Spacing, plan.Levels - (index / plan.Components));
            cursor = Jpeg2000PositionOrder.AdvanceSampled(cursor, group.Grid, projection);
        }
    }

    /// <summary>Writes the layers of a single precinct in increasing quality order.</summary>
    /// <param name="packet">The staged precinct address.</param>
    /// <param name="plan">The layer count and packet markers.</param>
    /// <param name="storage">The writable output and persistent code-block state.</param>
    /// <param name="token">Cancels between packets.</param>
    private static void WritePositionLayers(
        Jpeg2000EncodeTilePacketsPacket packet,
        in Jpeg2000EncodeTilePacketsPlan plan,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage,
        CancellationToken token)
    {
        for (var layer = 0; layer < plan.Layers; layer++)
        {
            token.ThrowIfCancellationRequested();
            Jpeg2000EncodeQualityLayers.WritePacket(packet, new(layer, plan.Layers, plan.Markers, plan.Style), ref storage);
        }
    }

    /// <summary>Projects a reduced component grid into the full tile's reference coordinates.</summary>
    /// <param name="tile">The tile on the reference grid.</param>
    /// <param name="spacing">The component sampling factors before reduction.</param>
    /// <param name="reduction">The number of dyadic reductions at this resolution.</param>
    /// <returns>The tile and scaled sample spacings.</returns>
    private static Jpeg2000PositionOrderProjection Project(Jpeg2000Bounds tile, ImageSize spacing, int reduction) =>
        new(tile, (ulong)spacing.Width << reduction, (ulong)spacing.Height << reduction);
}
