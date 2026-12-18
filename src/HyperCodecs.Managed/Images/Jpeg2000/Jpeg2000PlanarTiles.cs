// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes and delivers native tiles without storing the full image (T.800 B.3).</summary>
internal static class Jpeg2000PlanarTiles
{
    /// <summary>Indexes tile-parts and reuses one sample workspace for every tile.</summary>
    /// <typeparam name="TState">The caller's state type.</typeparam>
    /// <param name="codestream">The complete codestream.</param>
    /// <param name="layout">The image's tile grid and component count.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <param name="sink">Receives each decoded tile or its individual rows.</param>
    /// <param name="state">The caller's writable state.</param>
    /// <param name="token">Cancels parsing, decoding or delivery.</param>
    internal static void Decode<TState>(
        ReadOnlySpan<byte> codestream,
        in Jpeg2000HeaderLayout layout,
        int reduction,
        in Jpeg2000PlanarTilesSink<TState> sink,
        scoped ref TState state,
        CancellationToken token)
        where TState : allows ref struct
    {
        using var componentTables = new Jpeg2000ComponentTables(layout.Components);
        var main = Jpeg2000Header.ReadMainHeader(codestream, layout, validatedPrecision: true, componentTables, token);
        var grid = layout.Grid;
        Span<Jpeg2000TilePartsEntry> entries = stackalloc Jpeg2000TilePartsEntry[Math.Min(grid.Count, Jpeg2000TileIndex.StackTiles)];
        Span<Jpeg2000TilePartsLink> links = stackalloc Jpeg2000TilePartsLink[Jpeg2000TileIndex.StackLinks];
        Span<Jpeg2000PackedHeadersFragment> fragments = stackalloc Jpeg2000PackedHeadersFragment[Jpeg2000TileIndex.StackHeaderScratch];
        var recover = sink.Mode == Jpeg2000PdfReadMode.Compatible;
        var scratch = new Jpeg2000TileIndexScratch(entries, links, fragments) { AllowPhysicalEnd = recover };
        using var tiles = new Jpeg2000TileIndex(codestream, main, grid.Count, scratch, token);
        Span<Jpeg2000ComponentPlane> planeStorage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var planeBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(planeStorage);
        var planes = planeBuffer.Scratch(layout.Components);
        const int StackOffsets = (Jpeg2000Header.MaximumNativeComponents + 1) * 2;
        Span<int> initial = stackalloc int[StackOffsets];
        using var offsetBuffer = new Jpeg2000LayerBuffer<int>(initial);
        var slots = layout.Components + 1;
        var offsets = offsetBuffer.Scratch(layout.HasNonlinearity ? slots + slots : 0);
        var nonlinear = layout.HasNonlinearity ? new Jpeg2000NonlinearityScan(codestream, layout, offsets[..slots], offsets[slots..], token) : default;
        var rented = sink.Rows is null ? RentTile(codestream, grid, reduction, planes) : null;
        try
        {
            for (var index = 0; index < grid.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var bounds = grid.GetTile(index);
                var reduced = bounds.Reduce(reduction);
                var length = Jpeg2000Header.ReadPlanes(codestream, reduced, planes, contiguous: sink.Rows is null);
                if (!tiles.HasParts(index) && sink.Rows is { } missingRows)
                {
                    // Only embedded row recovery permits missing tiles in the index.
                    var missing = new Jpeg2000TilePlan(bounds, main.Coding, default, layout.Components, reduced, reduction);
                    nonlinear.SetTile(0, token);
                    var input = new Jpeg2000PlanarRowsInput(codestream, main, missing, planes, index, sink.ComponentMask) { SampleWorkspacePool = sink.SamplePool, Nonlinearity = nonlinear };
                    Jpeg2000PlanarRows.DeliverMissing(input, missingRows, ref state, token);
                    continue;
                }

                var packets = tiles.Open(index, out Jpeg2000HeaderMarkerOffsets overrides);
                var settings = overrides.IsEmpty ? main : Jpeg2000Header.ResolveTileDefaults(codestream, main, overrides, layout.Components, componentTables, token);
                var plan = new Jpeg2000TilePlan(bounds, settings.Coding, default, layout.Components, reduced, reduction);
                nonlinear.SetTile(overrides.Nonlinearity, token);
                var tile = new Jpeg2000PlanarRowsInput(codestream, settings, plan, planes, index, sink.ComponentMask) { SampleWorkspacePool = sink.SamplePool, Nonlinearity = nonlinear };
                DecodeTile(packets, tile, planes, rented.AsSpan(0, length), sink, ref state, token);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Delivers the tile as bounded rows or one contiguous sample buffer.</summary>
    /// <typeparam name="TState">The caller's state type.</typeparam>
    /// <param name="packets">The compressed tile packets.</param>
    /// <param name="input">The tile geometry and marker scopes.</param>
    /// <param name="planes">The writable presentation descriptors for tile output.</param>
    /// <param name="samples">The tile buffer, or empty for row output.</param>
    /// <param name="sink">Receives the tile or its rows.</param>
    /// <param name="state">The caller's writable state.</param>
    /// <param name="token">Cancels reconstruction and delivery.</param>
    private static void DecodeTile<TState>(
        scoped Jpeg2000PacketStream packets,
        scoped Jpeg2000PlanarRowsInput input,
        scoped Span<Jpeg2000ComponentPlane> planes,
        scoped Span<int> samples,
        in Jpeg2000PlanarTilesSink<TState> sink,
        scoped ref TState state,
        CancellationToken token)
        where TState : allows ref struct
    {
        if (sink.Rows is { } rows)
        {
            Jpeg2000PlanarRows.Decode(packets, input, rows, ref state, token);
            return;
        }

        var plan = input.Plan;
        Jpeg2000SampledTile.Decode(ref packets, input.Source, input.Settings, plan, samples, new(new(samples, planes, plan.Reduction), default), token);
        var bounds = plan.DecodedBounds;
        if (!bounds.HasSamples)
        {
            return;
        }

        for (var channel = 0; channel < planes.Length; channel++)
        {
            var plane = planes[channel];
            planes[channel] = input.Nonlinearity.Apply(channel, plane, samples.Slice(plane.SampleOffset, plane.Size.Width * plane.Size.Height), token);
        }

        sink.Tiles?.Invoke(new(input.Tile, new(bounds.Size, planes.Length, samples.Length, bounds.Left, bounds.Top), planes, samples), ref state, token);
    }

    /// <summary>Rents the in-place full-tile storage only for callers requesting whole tiles.</summary>
    /// <param name="codestream">The validated JPEG 2000 source.</param>
    /// <param name="grid">The absolute reference grid and tile partition.</param>
    /// <param name="reduction">The output wavelet reduction.</param>
    /// <param name="planes">Scratch space for computing the tile's plane extents.</param>
    /// <returns>The pooled native sample array.</returns>
    private static int[] RentTile(ReadOnlySpan<byte> codestream, in Jpeg2000TileGrid grid, int reduction, Span<Jpeg2000ComponentPlane> planes)
    {
        var maximum = grid.MaximumTileSize;
        var largest = (grid.Count == 1 ? grid.Image : new Jpeg2000Bounds(0, 0, (uint)maximum.Width, (uint)maximum.Height)).Reduce(reduction);
        return ArrayPool<int>.Shared.Rent(Jpeg2000Header.ReadPlanes(codestream, largest, planes));
    }
}
