// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes native JPEG 2000 tile-component rows from bounded dequantization and synthesis caches.</summary>
internal static class Jpeg2000PlanarRows
{
    /// <summary>Indexes the tile's compressed codewords, then delivers its reconstructed sample rows.</summary>
    /// <typeparam name="TState">The caller's row state.</typeparam>
    /// <param name="packets">The bounded packet stream for this tile.</param>
    /// <param name="input">The validated tile layout and coding defaults.</param>
    /// <param name="handler">The native sample row handler.</param>
    /// <param name="state">The caller's state.</param>
    /// <param name="token">Cancels packet and sample decoding.</param>
    /// <exception cref="InvalidDataException">Packet data remains after indexing the tile.</exception>
    internal static void Decode<TState>(
        scoped Jpeg2000PacketStream packets,
        scoped Jpeg2000PlanarRowsInput input,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken token)
        where TState : allows ref struct
    {
        Span<Jpeg2000SampledTileComponent> storage = stackalloc Jpeg2000SampledTileComponent[Jpeg2000Header.MaximumNativeComponents];
        using var componentStorage = new Jpeg2000LayerBuffer<Jpeg2000SampledTileComponent>(storage);
        var components = componentStorage.Scratch(input.Plan.Components);
        var extent = Jpeg2000SampledTile.Prepare(input.Source, input.Settings, input.Plan, input.Planes, components, packets.HasProgressionChanges, contiguous: false);
        var plan = input.Plan with { Coding = input.Plan.Coding with { Levels = extent.Levels } };
        var stride = Jpeg2000Subbands.FirstBand(extent.Levels + 1);
        var count = stride * components.Length;
        var rented = ArrayPool<Jpeg2000RowBlockIndexBand>.Shared.Rent(count);
        scoped Jpeg2000PacketWorkspace workspace = default;
        try
        {
            var bands = rented.AsSpan(0, count);
            Jpeg2000LayeredTile.Index(ref packets, new(input.Source, input.Settings), plan, components, new(default, bands, input.Coded), ref workspace, token);
            if (!packets.IsComplete)
            {
                throw new InvalidDataException("Unexpected data after the last JPEG 2000 tile packet.");
            }

            if (plan.DecodedBounds.HasSamples)
            {
                workspace.Storage.ReleaseHeaderState();
                var codewords = workspace.Storage.Borrow(input.Source, workspace.Catalog.SegmentScratch);
                var geometry = new TileGeometry(input, components, stride, bands);
                Deliver(geometry, codewords, workspace.Catalog.Entries, handler, ref state, token);
            }
        }
        finally
        {
            workspace.Dispose();
            ArrayPool<Jpeg2000RowBlockIndexBand>.Shared.Return(rented);
        }
    }

    /// <summary>Delivers neutral component rows for a tile whose declared data was cut off.</summary>
    /// <typeparam name="TState">The caller's row state.</typeparam>
    /// <param name="input">The missing tile's component grids and output selection.</param>
    /// <param name="handler">The native sample row handler.</param>
    /// <param name="state">The caller's state.</param>
    /// <param name="token">Cancels delivery.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DeliverMissing<TState>(
        scoped Jpeg2000PlanarRowsInput input,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken token)
        where TState : allows ref struct => DeliverEmpty(new(input, default, 0, default), handler, ref state, token);

    /// <summary>Bounds the aggregate workspace before narrowing its sample count.</summary>
    /// <param name="capacity">The number of requested slots.</param>
    /// <returns>The validated count.</returns>
    /// <exception cref="InvalidDataException">The requested workspace cannot fit in a managed array.</exception>
    internal static int CheckedSize(long capacity) => capacity <= Array.MaxLength
        ? (int)capacity
        : throw new InvalidDataException("The JPEG 2000 row workspace is too large.");

    /// <summary>Rents reusable coefficient and wavelet caches and delivers the rows in reference-grid order.</summary>
    /// <typeparam name="TState">The caller's row context.</typeparam>
    /// <param name="geometry">The component and band layout.</param>
    /// <param name="codewords">The source holding the indexed compressed data.</param>
    /// <param name="entries">The nonempty code-block locations.</param>
    /// <param name="handler">The callback receiving reconstructed native rows.</param>
    /// <param name="state">The caller-owned state.</param>
    /// <param name="token">Cancels synthesis and delivery.</param>
    private static void Deliver<TState>(
        scoped TileGeometry geometry,
        scoped Jpeg2000LayerStorageCodewords codewords,
        scoped ReadOnlySpan<Jpeg2000RowBlockIndexEntry> entries,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken token)
        where TState : allows ref struct
    {
        if (entries.IsEmpty)
        {
            DeliverEmpty(geometry, handler, ref state, token);
            return;
        }

        var map = ArrayPool<Jpeg2000BandRowCache>.Shared.Rent(geometry.Bands.Length);
        var samplePool = geometry.Input.SampleWorkspacePool ?? ArrayPool<int>.Shared;
        Jpeg2000WaveletRowsResolution[]? layouts = null;
        int[]? rental = null;
        try
        {
            var cache = map.AsSpan(0, geometry.Bands.Length);
            var coefficientCount = Jpeg2000BandRows.Prepare(geometry.Bands, entries, cache);
            var count = ResolutionCount(geometry);
            layouts = ArrayPool<Jpeg2000WaveletRowsResolution>.Shared.Rent(count);
            var wavelets = layouts.AsSpan(0, count);
            Span<Channel> channels = stackalloc Channel[Jpeg2000Header.MaximumNativeComponents];
            using var channelStorage = new Jpeg2000LayerBuffer<Channel>(channels);
            var active = channelStorage.Scratch(geometry.Components.Length);
            var capacity = Prepare(geometry, wavelets, active, coefficientCount);
            rental = samplePool.Rent(capacity.Total);
            var samples = rental.AsSpan(0, capacity.Total);
            var tags = MemoryMarshal.Cast<int, uint>(samples.Slice(capacity.TagsOffset, capacity.Tags));
            tags.Fill(uint.MaxValue);
            var store = new Jpeg2000BandRowsTile(geometry.Bands, entries, codewords, cache, samples[..coefficientCount]);
            var working = new Synthesis(geometry, store, new(wavelets, active, samples, tags, capacity));
            EmitRows(working, handler, ref state, token);
        }
        finally
        {
            if (rental is not null)
            {
                samplePool.Return(rental);
            }

            if (layouts is not null)
            {
                ArrayPool<Jpeg2000WaveletRowsResolution>.Shared.Return(layouts);
            }

            ArrayPool<Jpeg2000BandRowCache>.Shared.Return(map);
        }
    }

    /// <summary>Builds one constant row per component and reuses it for every empty sample row.</summary>
    /// <typeparam name="TState">The caller's row context.</typeparam>
    /// <param name="geometry">The empty tile's component grids.</param>
    /// <param name="handler">The decoded row callback.</param>
    /// <param name="state">The caller's callback state.</param>
    /// <param name="token">Cancels row delivery.</param>
    private static void DeliverEmpty<TState>(scoped TileGeometry geometry, Jpeg2000PlanarRowHandler<TState> handler, scoped ref TState state, CancellationToken token)
        where TState : allows ref struct
    {
        Span<Channel> partitions = stackalloc Channel[Jpeg2000Header.MaximumNativeComponents];
        var planes = geometry.Input.Planes;
        using var partitionsStorage = new Jpeg2000LayerBuffer<Channel>(partitions);
        var channels = partitionsStorage.Scratch(planes.Length);
        var total = 0;
        for (var selected = geometry.Input.OutputComponents(afterColor: false).GetEnumerator(); selected.MoveNext();)
        {
            var channel = selected.Current;
            channels[channel] = new(0, 0, total, 0, 0, 0);
            total = CheckedSize((long)total + planes[channel].Size.Width);
        }

        var samplePool = geometry.Input.SampleWorkspacePool ?? ArrayPool<int>.Shared;
        var rented = samplePool.Rent(total);
        try
        {
            var samples = rented.AsSpan(0, total);
            for (var selected = geometry.Input.OutputComponents(afterColor: false).GetEnumerator(); selected.MoveNext();)
            {
                var channel = selected.Current;
                var plane = planes[channel];
                var width = plane.Size.Width;
                var row = samples.Slice(channels[channel].SampleOffset, width);
                Jpeg2000ComponentPixels.FillPlane(new(width, 1), plane.Precision, row, width, token);
                _ = geometry.Input.Nonlinearity.Apply(channel, plane, row, token);
            }

            var working = new Synthesis(geometry, default, new(default, channels, samples, default, default));
            EmitRows(working, handler, ref state, token);
        }
        finally
        {
            samplePool.Return(rented);
        }
    }

    /// <summary>Counts the retained resolution descriptors across the components.</summary>
    /// <param name="geometry">The component layouts and requested reduction.</param>
    /// <returns>The wavelet table length.</returns>
    private static int ResolutionCount(scoped TileGeometry geometry)
    {
        var count = 0;
        for (var selected = geometry.Input.CodedComponents.GetEnumerator(); selected.MoveNext();)
        {
            ref readonly var component = ref geometry.Components[selected.Current];
            count += component.Coding.Levels - geometry.Input.Plan.Reduction + 1;
        }

        return count;
    }

    /// <summary>Partitions the shared workspace into nonoverlapping per-component areas.</summary>
    /// <param name="geometry">The band and sample grids.</param>
    /// <param name="layouts">The wavelet resolution table to fill.</param>
    /// <param name="channels">The cache ranges for the decoded components.</param>
    /// <param name="coefficientCount">The reserved dequantized coefficient storage.</param>
    /// <returns>The required workspace size and positions.</returns>
    private static Capacity Prepare(scoped TileGeometry geometry, Span<Jpeg2000WaveletRowsResolution> layouts, Span<Channel> channels, int coefficientCount)
    {
        var samples = coefficientCount;
        var tags = 0;
        var layoutOffset = 0;
        var lineWidth = 0;
        var outputWidth = 0;
        for (var selected = geometry.Input.CodedComponents.GetEnumerator(); selected.MoveNext();)
        {
            var channel = selected.Current;
            var component = geometry.Components[channel];
            var levels = component.Coding.Levels - geometry.Input.Plan.Reduction + 1;
            var layout = layouts.Slice(layoutOffset, levels);
            var wavelet = Measure(component, layout);
            channels[channel] = new(layoutOffset, levels, samples, wavelet.Samples, tags, wavelet.Tags);
            samples = CheckedSize((long)samples + wavelet.Samples);
            layoutOffset += levels;
            tags += wavelet.Tags;
            lineWidth = Math.Max(lineWidth, wavelet.Line);
            outputWidth = Math.Max(outputWidth, component.ReducedBounds.Size.Width);
        }

        var line = CheckedSize((long)samples + tags);
        var output = CheckedSize((long)line + lineWidth);
        var colorWidth = geometry.Input.Transformed == 0 ? 0 : (long)geometry.Input.Planes[0].Size.Width * Jpeg2000Header.ColorComponents;
        var total = CheckedSize(output + Math.Max(outputWidth, colorWidth));
        return new(samples, tags, line, lineWidth, output, total);
    }

    /// <summary>Measures a component's reversible or irreversible line cache.</summary>
    /// <param name="component">The tile-component bounds and wavelet.</param>
    /// <param name="layout">Its retained resolution descriptors.</param>
    /// <returns>The wavelet sample, tag and line capacity.</returns>
    private static Jpeg2000WaveletRowsCapacity Measure(in Jpeg2000SampledTileComponent component, Span<Jpeg2000WaveletRowsResolution> layout) => component.Coding.Irreversible
        ? Jpeg2000WaveletRows.Prepare<float>(component.ReducedBounds, layout)
        : Jpeg2000WaveletRows.Prepare<int>(component.ReducedBounds, layout);

    /// <summary>Schedules the subsampled rows and emits transformed components in codestream order.</summary>
    /// <typeparam name="TState">The caller's row state.</typeparam>
    /// <param name="working">The tile and its coefficient and line caches.</param>
    /// <param name="handler">The consumer of reconstructed rows.</param>
    /// <param name="state">The caller's state.</param>
    /// <param name="token">Cancels row synthesis.</param>
    private static void EmitRows<TState>(scoped Synthesis working, Jpeg2000PlanarRowHandler<TState> handler, scoped ref TState state, CancellationToken token)
        where TState : allows ref struct
    {
        var source = working.Geometry.Input;
        var transformed = working.Store.Entries.IsEmpty ? 0 : source.Transformed;
        var ordinary = source.OutputComponents(afterColor: transformed != 0);
        var bounds = source.Plan.DecodedBounds;
        for (var reference = bounds.Top; reference < bounds.Bottom; reference++)
        {
            token.ThrowIfCancellationRequested();
            if (transformed != 0 && GetRow(source.Planes[0], reference, out var colorRow))
            {
                EmitColor(working, colorRow, handler, ref state, token);
            }

            for (var selected = ordinary.GetEnumerator(); selected.MoveNext();)
            {
                var channel = selected.Current;
                var plane = source.Planes[channel];
                if (GetRow(plane, reference, out var row))
                {
                    EmitComponent(working, channel, row, handler, ref state, token);
                }
            }
        }
    }

    /// <summary>Finds whether an output row corresponds to a sample row on this component's lattice.</summary>
    /// <param name="plane">The tile-component descriptor.</param>
    /// <param name="reference">The reduced image row.</param>
    /// <param name="row">The native sample row coordinate.</param>
    /// <returns>Whether the row contains samples of the component.</returns>
    private static bool GetRow(in Jpeg2000ComponentPlane plane, uint reference, out uint row)
    {
        var spacing = (uint)plane.VerticalSampling;
        row = reference / spacing;
        return reference == row * spacing && plane.Size.Width != 0 && plane.Size.Height != 0;
    }

    /// <summary>Writes the Annex G range of one component before delivering it to the caller.</summary>
    /// <typeparam name="TState">The row consumer's state.</typeparam>
    /// <param name="working">The reconstruction workspaces.</param>
    /// <param name="channel">The component number.</param>
    /// <param name="row">The native output coordinate.</param>
    /// <param name="handler">The consumer of native samples.</param>
    /// <param name="state">The consumer's state.</param>
    /// <param name="token">Cancels filtering and range conversion.</param>
    private static void EmitComponent<TState>(scoped Synthesis working, int channel, uint row, Jpeg2000PlanarRowHandler<TState> handler, scoped ref TState state, CancellationToken token)
        where TState : allows ref struct
    {
        var input = working.Geometry.Input;
        var plane = input.Planes[channel];
        var size = new ImageSize(plane.Size.Width, 1);
        scoped Span<int> output;
        if (working.Store.Entries.IsEmpty)
        {
            output = working.Cache.Output.Slice(working.Cache.Channels[channel].SampleOffset, size.Width);
        }
        else
        {
            output = working.Cache.Output[..size.Width];
            if (working.Geometry.Components[channel].Coding.Irreversible)
            {
                Jpeg2000ComponentPixels.WritePlane(Read<float>(working, channel, row, token), size, plane.Precision, output, size.Width, token);
            }
            else
            {
                Jpeg2000ComponentPixels.WritePlane(Read<int>(working, channel, row, token), size, plane.Precision, output, size.Width, token);
            }
        }

        var descriptor = input.Nonlinearity.Apply(channel, plane, working.Store.Entries.IsEmpty ? [] : output, token);
        handler(new(input.Tile, channel, row, descriptor, output), ref state, token);
    }

    /// <summary>Inverts the first three components' Annex G colour transform one row at a time.</summary>
    /// <typeparam name="TState">The callback's state.</typeparam>
    /// <param name="working">The tile geometry and reusable workspaces.</param>
    /// <param name="row">The common native output coordinate.</param>
    /// <param name="handler">The consumer of the three native components.</param>
    /// <param name="state">The caller's writable state.</param>
    /// <param name="token">Cancels filtering and conversion.</param>
    private static void EmitColor<TState>(scoped Synthesis working, uint row, Jpeg2000PlanarRowHandler<TState> handler, scoped ref TState state, CancellationToken token)
        where TState : allows ref struct
    {
        const int Components = Jpeg2000Header.ColorComponents;
        var width = working.Geometry.Input.Planes[0].Size.Width;
        var output = working.Cache.Output[..(width * Components)];
        var size = new ImageSize(width, 1);
        Span<Jpeg2000SamplePrecision> precisions = stackalloc Jpeg2000SamplePrecision[Components];
        for (var channel = 0; channel < Components; channel++)
        {
            precisions[channel] = working.Geometry.Input.Planes[channel].Precision;
        }

        if (working.Geometry.Components[0].Coding.Irreversible)
        {
            Restore<float>(working, row, size, new(output, size, precisions, 0), token);
        }
        else
        {
            Restore<int>(working, row, size, new(output, size, precisions, 0), token);
        }

        for (var remaining = working.Geometry.Input.Transformed; remaining != 0; remaining &= remaining - 1)
        {
            var channel = BitOperations.TrailingZeroCount(remaining);
            token.ThrowIfCancellationRequested();
            var input = working.Geometry.Input;
            var samples = output.Slice(channel * width, width);
            var descriptor = input.Nonlinearity.Apply(channel, input.Planes[channel], samples, token);
            handler(new(input.Tile, channel, row, descriptor, samples), ref state, token);
        }
    }

    /// <summary>Restores a transformed native row and shifts its output into the declared sample ranges.</summary>
    /// <typeparam name="T">The reversible or irreversible working sample type.</typeparam>
    /// <param name="working">The tile's reconstruction workspaces.</param>
    /// <param name="row">The common row coordinate.</param>
    /// <param name="size">The size of one row.</param>
    /// <param name="output">The in-place reconstruction and native sample destination.</param>
    /// <param name="token">Cancels sample decoding.</param>
    private static void Restore<T>(scoped Synthesis working, uint row, ImageSize size, scoped Jpeg2000TileOutput output, CancellationToken token)
        where T : unmanaged
    {
        var samples = MemoryMarshal.Cast<int, T>(output.Samples);
        for (var channel = 0; channel < Jpeg2000Header.ColorComponents; channel++)
        {
            Read<T>(working, channel, row, token).CopyTo(samples.Slice(channel * size.Width, size.Width));
        }

        Jpeg2000ComponentPixels.Write(samples, size, true, output, token);
    }

    /// <summary>Pulls one native sample row before level shifting and colour restoration.</summary>
    /// <typeparam name="T">The reversible or irreversible coefficient type.</typeparam>
    /// <param name="working">The indexed bands and all component workspaces.</param>
    /// <param name="channel">The component number.</param>
    /// <param name="row">The native output coordinate.</param>
    /// <param name="token">Cancels coefficient decoding and synthesis.</param>
    /// <returns>The row borrowed from the component's wavelet cache.</returns>
    private static ReadOnlySpan<T> Read<T>(Synthesis working, int channel, uint row, CancellationToken token)
        where T : unmanaged
    {
        var ranges = working.Cache.Channels[channel];
        var samples = MemoryMarshal.Cast<int, T>(working.Cache.Samples.Slice(ranges.SampleOffset, ranges.Samples));
        var layout = working.Cache.Layouts.Slice(ranges.LayoutOffset, ranges.Layouts);
        var tags = working.Cache.Tags.Slice(ranges.TagOffset, ranges.Tags);
        var cache = new Jpeg2000WaveletRowsWorkspace<T>(layout, samples, tags, MemoryMarshal.Cast<int, T>(working.Cache.Line), false);
        var source = new Jpeg2000BandRowsSource<T>(working.Store, channel * working.Geometry.BandStride);
        return Jpeg2000WaveletRows.Read(cache, ref source, row, token);
    }

    /// <summary>The tile's validated component and band geometry.</summary>
    /// <param name="input">The original tile descriptor.</param>
    /// <param name="components">The independent component wavelet layouts.</param>
    /// <param name="bandStride">The number of band indices per component.</param>
    /// <param name="bands">The absolute positions of the indexed subbands.</param>
    private readonly ref struct TileGeometry(Jpeg2000PlanarRowsInput input, ReadOnlySpan<Jpeg2000SampledTileComponent> components, int bandStride, ReadOnlySpan<Jpeg2000RowBlockIndexBand> bands)
    {
        /// <summary>Gets the tile and its presentation descriptors.</summary>
        internal Jpeg2000PlanarRowsInput Input { get; } = input;

        /// <summary>Gets the effective per-component coding.</summary>
        internal ReadOnlySpan<Jpeg2000SampledTileComponent> Components { get; } = components;

        /// <summary>Gets the distance between component band tables.</summary>
        internal int BandStride { get; } = bandStride;

        /// <summary>Gets the geometry of retained subbands.</summary>
        internal ReadOnlySpan<Jpeg2000RowBlockIndexBand> Bands { get; } = bands;
    }

    /// <summary>The per-component partition of the wavelet row workspace.</summary>
    /// <param name="LayoutOffset">The first resolution descriptor.</param>
    /// <param name="Layouts">The number of retained resolutions.</param>
    /// <param name="SampleOffset">The first rolling sample slot.</param>
    /// <param name="Samples">The number of rolling sample slots.</param>
    /// <param name="TagOffset">The first cache tag.</param>
    /// <param name="Tags">The number of cache tags.</param>
    private readonly record struct Channel(int LayoutOffset, int Layouts, int SampleOffset, int Samples, int TagOffset, int Tags);

    /// <summary>Partitions one integer rental into coefficient caches, row caches, tags and output.</summary>
    /// <param name="TagsOffset">The first cache tag.</param>
    /// <param name="Tags">The number of tags.</param>
    /// <param name="LineOffset">The first slot of common horizontal scratch.</param>
    /// <param name="Line">The horizontal scratch length.</param>
    /// <param name="OutputOffset">The first slot of the native row buffer.</param>
    /// <param name="Total">The complete allocated length.</param>
    private readonly record struct Capacity(int TagsOffset, int Tags, int LineOffset, int Line, int OutputOffset, int Total);

    /// <summary>References all rolling wavelet caches and the native row buffer.</summary>
    /// <param name="layouts">The resolution tables.</param>
    /// <param name="channels">The per-component workspace partitions.</param>
    /// <param name="samples">The full workspace rental.</param>
    /// <param name="tags">The persistent cache ownership tags.</param>
    /// <param name="capacity">The workspace partitions.</param>
    private readonly ref struct Cache(ReadOnlySpan<Jpeg2000WaveletRowsResolution> layouts, ReadOnlySpan<Channel> channels, Span<int> samples, Span<uint> tags, Capacity capacity)
    {
        /// <summary>Gets the resolution geometry.</summary>
        internal ReadOnlySpan<Jpeg2000WaveletRowsResolution> Layouts { get; } = layouts;

        /// <summary>Gets all component layouts and cache ranges.</summary>
        internal ReadOnlySpan<Channel> Channels { get; } = channels;

        /// <summary>Gets the common sample workspace.</summary>
        internal Span<int> Samples { get; } = samples;

        /// <summary>Gets the persistent tags for the wavelet caches.</summary>
        internal Span<uint> Tags { get; } = tags;

        /// <summary>Gets horizontal transform scratch shared between components.</summary>
        internal Span<int> Line { get; } = samples.Slice(capacity.LineOffset, capacity.Line);

        /// <summary>Gets the native row buffer.</summary>
        internal Span<int> Output { get; } = samples[capacity.OutputOffset..];
    }

    /// <summary>The data read and written while reconstructing a tile's rows.</summary>
    /// <param name="geometry">The tile-component metadata.</param>
    /// <param name="store">The compressed and dequantized band source.</param>
    /// <param name="cache">The shared wavelet caches.</param>
    private readonly ref struct Synthesis(TileGeometry geometry, Jpeg2000BandRowsTile store, Cache cache)
    {
        /// <summary>Gets the geometry and destination descriptors.</summary>
        internal TileGeometry Geometry { get; } = geometry;

        /// <summary>Gets the coefficient source.</summary>
        internal Jpeg2000BandRowsTile Store { get; } = store;

        /// <summary>Gets the rolling wavelet cache and native row storage.</summary>
        internal Cache Cache { get; } = cache;
    }
}
