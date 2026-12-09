// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reconstructs JPX Baseline array transforms before clipping to the CBD sample range.</summary>
internal static class Jpeg2000DecorrelationDecoder
{
    /// <summary>Decodes one tile at a time into the reconstructed component planes.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    /// <param name="source">The raw codestream.</param>
    /// <param name="layout">The coded geometry from SIZ.</param>
    /// <param name="planes">The reconstructed image plane descriptors.</param>
    /// <param name="samples">The exact output sample buffer.</param>
    /// <param name="reduction">The number of discarded resolutions.</param>
    /// <param name="token">Cancels parsing, synthesis and the matrix transform.</param>
    internal static void Decode<TSample>(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        Span<TSample> samples,
        int reduction,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var grid = layout.Grid;
        var mainHeader = Jpeg2000DecorrelationMarkers.ReadScope(source, layout.Position, Jpeg2000Header.StartTilePart, token);
        var depths = Jpeg2000DecorrelationMarkers.ReadDepths(mainHeader, token);
        using var componentTables = new Jpeg2000ComponentTables(layout.Components);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, validatedPrecision: true, componentTables, token);
        Span<Jpeg2000TilePartsEntry> entries = stackalloc Jpeg2000TilePartsEntry[Math.Min(grid.Count, Jpeg2000TileIndex.StackTiles)];
        Span<Jpeg2000TilePartsLink> links = stackalloc Jpeg2000TilePartsLink[Jpeg2000TileIndex.StackLinks];
        Span<Jpeg2000PackedHeadersFragment> fragments = stackalloc Jpeg2000PackedHeadersFragment[Jpeg2000TileIndex.StackHeaderScratch];
        using var tiles = new Jpeg2000TileIndex(source, main, grid.Count, new(entries, links, fragments), token);
        Span<Jpeg2000ComponentPlane> codedScratch = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var codedBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(codedScratch);
        var coded = codedBuffer.Scratch(layout.Components);
        _ = Jpeg2000Header.ReadPlanes(source, grid.Image.Reduce(reduction), coded, contiguous: false, wide: true);
        var capacity = Jpeg2000SampledTile.WorkspaceSize(grid.MaximumTileSize, coded, reduction);
        var coefficients = ArrayPool<long>.Shared.Rent(capacity);
        try
        {
            var output = new Destination<TSample>(planes, samples, depths);
            DecodeGrid(new(source, mainHeader, coded, grid, reduction), main, tiles, componentTables, coefficients.AsSpan(0, capacity), output, token);
        }
        finally
        {
            ArrayPool<long>.Shared.Return(coefficients);
        }
    }

    /// <summary>Resolves each first tile-part's overrides and reconstructs its spatial samples.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    /// <param name="source">The codestream, lattices and main marker scope.</param>
    /// <param name="main">The inherited coding defaults.</param>
    /// <param name="tiles">The indexed tile-part ranges.</param>
    /// <param name="tables">Scratch for per-component coding overrides.</param>
    /// <param name="workspace">The reusable tile coefficient buffer.</param>
    /// <param name="output">The final reconstructed component planes.</param>
    /// <param name="token">Cancels tile processing.</param>
    private static void DecodeGrid<TSample>(
        scoped CodedImage source,
        in Jpeg2000HeaderMain main,
        scoped Jpeg2000TileIndex tiles,
        Jpeg2000ComponentTables tables,
        Span<long> workspace,
        scoped Destination<TSample> output,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        Span<Jpeg2000SampledTileComponent> initial = stackalloc Jpeg2000SampledTileComponent[Jpeg2000Header.MaximumNativeComponents];
        using var buffer = new Jpeg2000LayerBuffer<Jpeg2000SampledTileComponent>(initial);
        var components = buffer.Scratch(source.Planes.Length);
        const int StackOffsets = (Jpeg2000Header.MaximumNativeComponents + 1) * 2;
        Span<int> offsets = stackalloc int[StackOffsets];
        using var offsetBuffer = new Jpeg2000LayerBuffer<int>(offsets);
        var layout = Jpeg2000Header.ReadSize(source.Bytes);
        var slots = output.Planes.Length + 1;
        var storage = offsetBuffer.Scratch(layout.HasNonlinearity ? slots + slots : 0);
        var nonlinear = layout.HasNonlinearity ? new Jpeg2000NonlinearityScan(source.Bytes, layout, storage[..slots], storage[slots..], token) : default;
        var reduction = source.Reduction;
        var narrow = FitsNarrowPlanes(source.Planes);
        for (var tile = 0; tile < source.Grid.Count; tile++)
        {
            token.ThrowIfCancellationRequested();
            var packets = tiles.Open(tile, out Jpeg2000HeaderMarkerOffsets overrides);
            var settings = overrides.IsEmpty ? main : Jpeg2000Header.ResolveTileDefaults(source.Bytes, main, overrides, components.Length, tables, token);
            var bounds = source.Grid.GetTile(tile);
            var plan = new Jpeg2000TilePlan(bounds, settings.Coding, default, components.Length, bounds.Reduce(reduction), reduction);
            var extent = Jpeg2000SampledTile.Prepare(source.Bytes, settings, plan, source.Planes, components, packets.HasProgressionChanges, contiguous: true);
            var packetPlan = plan with { Coding = plan.Coding with { Levels = extent.Levels } };
            var tileSamples = new TileWorkspace(workspace, extent.Length, components, source.Planes);
            var real = narrow
                ? ReconstructNarrow(ref packets, new(source.Bytes, settings), packetPlan, tileSamples, token)
                : ReconstructWide(ref packets, new(source.Bytes, settings), packetPlan, tileSamples, token);
            nonlinear.SetTile(overrides.Nonlinearity, token);
            var tileHeader = Jpeg2000DecorrelationMarkers.ReadScope(source.Bytes, overrides.Decorrelation, Jpeg2000Header.StartData, token);
            WriteTile(new(source.Header, tileHeader, settings.Coding.ArrayTransform), new(real, components, source.Planes), output, nonlinear, token);
        }
    }

    /// <summary>Tests whether every coded component fits the 32-bit coefficient path used by ordinary planar decoding.</summary>
    /// <param name="planes">The coded component descriptors from SIZ.</param>
    /// <returns>Whether the narrow reconstruction can be used.</returns>
    private static bool FitsNarrowPlanes(ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        foreach (ref readonly var plane in planes)
        {
            if (plane.Precision.Bits > Jpeg2000SamplePrecision.MaximumNativeBits)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reconstructs a tile with 64-bit coefficients and converts it to centred native units.</summary>
    /// <param name="packets">The tile's packet stream.</param>
    /// <param name="quantization">The tile's quantizers.</param>
    /// <param name="plan">The tile bounds, reduction and decomposition count.</param>
    /// <param name="tile">The reusable workspace and the tile-component layouts.</param>
    /// <param name="token">Cancels decoding and synthesis.</param>
    /// <returns>The centred samples of every component.</returns>
    private static Span<double> ReconstructWide(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        TileWorkspace tile,
        CancellationToken token)
    {
        var coefficients = tile.Storage[..tile.Length];
        Jpeg2000WidePlanes.ReconstructTile(ref packets, quantization, plan, coefficients, tile.Components, token);
        Normalize(coefficients, tile.Components, tile.Planes, token);
        return MemoryMarshal.Cast<long, double>(coefficients);
    }

    /// <summary>Reconstructs a tile with the 32-bit coefficient path, then widens it to centred native units.</summary>
    /// <param name="packets">The tile's packet stream.</param>
    /// <param name="quantization">The tile's quantizers.</param>
    /// <param name="plan">The tile bounds, reduction and decomposition count.</param>
    /// <param name="tile">The reusable workspace and the tile-component layouts.</param>
    /// <param name="token">Cancels decoding and synthesis.</param>
    /// <returns>The centred samples of every component.</returns>
    /// <exception cref="InvalidDataException">There are bytes after the tile's final packet.</exception>
    private static Span<double> ReconstructNarrow(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        TileWorkspace tile,
        CancellationToken token)
    {
        // The 32-bit coefficients occupy the upper half of the 64-bit workspace so that widening in ascending order
        // never overwrites a coefficient before it is read.
        var integers = MemoryMarshal.Cast<long, int>(tile.Storage).Slice(tile.Length, tile.Length);
        var hasCoefficients = Jpeg2000LayeredTile.Read(ref packets, quantization, plan, integers, tile.Components, token);
        if (!packets.IsComplete)
        {
            throw new InvalidDataException("Unexpected data after the last JPEG 2000 tile packet.");
        }

        if (hasCoefficients)
        {
            Jpeg2000SampledTile.Synthesize(integers, tile.Components, plan.Reduction, token);
        }
        else
        {
            integers.Clear();
        }

        var real = MemoryMarshal.Cast<long, double>(tile.Storage[..tile.Length]);
        Widen(integers, real, tile.Components, tile.Planes, token);
        return real;
    }

    /// <summary>Converts 32-bit integer or single-precision samples to centred native double samples in ascending order.</summary>
    /// <param name="source">The synthesized samples, stored after the destination's first element.</param>
    /// <param name="destination">The double samples.</param>
    /// <param name="components">The per-component layout and wavelet.</param>
    /// <param name="planes">The coded precisions in SIZ.</param>
    /// <param name="token">Cancels converting a plane.</param>
    private static void Widen(
        ReadOnlySpan<int> source,
        Span<double> destination,
        ReadOnlySpan<Jpeg2000SampledTileComponent> components,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        CancellationToken token)
    {
        for (var index = 0; index < components.Length; index++)
        {
            ref readonly var component = ref components[index];
            token.ThrowIfCancellationRequested();
            var input = source.Slice(component.Offset, component.Length);
            var output = destination.Slice(component.Offset, component.Length);
            if (component.Coding.Irreversible)
            {
                Jpeg2000DecorrelationRows.WidenSingles(MemoryMarshal.Cast<int, float>(input), output, planes[index].Precision.LossyScale);
            }
            else
            {
                Jpeg2000DecorrelationRows.WidenIntegers(input, output);
            }
        }
    }

    /// <summary>Converts the backing coefficient words to identical native centred units before the matrix.</summary>
    /// <param name="coefficients">The tile workspace holding either signed integers or double samples.</param>
    /// <param name="components">The per-component layout and wavelet.</param>
    /// <param name="planes">The coded precisions in SIZ.</param>
    /// <param name="token">Cancels converting a plane.</param>
    private static void Normalize(Span<long> coefficients, ReadOnlySpan<Jpeg2000SampledTileComponent> components, ReadOnlySpan<Jpeg2000ComponentPlane> planes, CancellationToken token)
    {
        for (var index = 0; index < components.Length; index++)
        {
            ref readonly var component = ref components[index];
            var input = coefficients.Slice(component.Offset, component.Length);
            var real = MemoryMarshal.Cast<long, double>(input);
            var irreversible = component.Coding.Irreversible;
            var scale = planes[index].Precision.LossyScale;
            for (var sample = 0; sample < input.Length; sample++)
            {
                Jpeg2000RowWriter.CheckCancellation(sample, token);
                real[sample] = irreversible ? real[sample] * scale : input[sample];
            }
        }
    }

    /// <summary>Writes one tile after resolving its selected collection and arrays.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    /// <param name="scope">The marker scopes and array usage from COD.</param>
    /// <param name="tile">The reconstructed, unclipped centred tile components.</param>
    /// <param name="destination">The output depths and sample planes.</param>
    /// <param name="nonlinear">The optional point transform in reconstructed component order.</param>
    /// <param name="token">Cancels array parsing and sample output.</param>
    /// <exception cref="InvalidDataException">COD and MCO disagree about transform usage.</exception>
    private static void WriteTile<TSample>(
        scoped MarkerScope scope,
        scoped TileSamples tile,
        scoped Destination<TSample> destination,
        scoped Jpeg2000NonlinearityScan nonlinear,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var stage = Jpeg2000DecorrelationMarkers.ReadOrdering(scope.Main, scope.Tile, token);
        if ((stage >= 0) != scope.ArrayTransform)
        {
            throw new InvalidDataException("JPEG 2000 COD and MCO disagree about array decorrelation.");
        }

        if (stage < 0)
        {
            WriteUntransformed(tile, destination, nonlinear, token);
            return;
        }

        scoped var collectionBuffer = new Jpeg2000LayerBuffer<byte>([]);
        scoped var matrixBuffer = new Jpeg2000LayerBuffer<byte>([]);
        scoped var offsetBuffer = new Jpeg2000LayerBuffer<byte>([]);
        try
        {
            var body = Jpeg2000DecorrelationSeries.Read(scope.Main, scope.Tile, Jpeg2000DecorrelationMarkers.Collection, stage, ref collectionBuffer, out _, token);
            var collection = Jpeg2000DecorrelationMarkers.ReadCollection(body);
            ValidateInputs(collection.Inputs, tile.Components);
            var matrixKey = Jpeg2000DecorrelationMarkers.MatrixKind | collection.Matrix;
            var matrixCount = collection.Inputs.Count * collection.Outputs.Count;
            var matrix = collection.Matrix == 0
                ? default
                : Jpeg2000DecorrelationArrays.Read(scope.Main, scope.Tile, matrixKey, matrixCount, ref matrixBuffer, token);
            var offsetKey = Jpeg2000DecorrelationMarkers.OffsetKind | collection.Offset;
            var offsets = collection.Offset == 0
                ? default
                : Jpeg2000DecorrelationArrays.Read(scope.Main, scope.Tile, offsetKey, collection.Outputs.Count, ref offsetBuffer, token);
            WriteCollection(new(collection, matrix, offsets), tile, destination, nonlinear, token);
        }
        finally
        {
            offsetBuffer.Dispose();
            matrixBuffer.Dispose();
            collectionBuffer.Dispose();
        }
    }

    /// <summary>Checks that the single collection covers every input on a common sample lattice.</summary>
    /// <param name="inputs">The input component list.</param>
    /// <param name="components">The actual coded tile geometries.</param>
    /// <exception cref="InvalidDataException">An input is missing, out of range or not registered on the common lattice.</exception>
    private static void ValidateInputs(Jpeg2000DecorrelationIndices inputs, ReadOnlySpan<Jpeg2000SampledTileComponent> components)
    {
        const int FlagsPerWord = sizeof(uint) * Jpeg2000SamplePrecision.ByteBits;
        const int StackWords = Jpeg2000Header.MaximumNativeComponents / FlagsPerWord;
        Span<uint> initial = stackalloc uint[StackWords];
        using var buffer = new Jpeg2000LayerBuffer<uint>(initial);
        var seen = buffer.Scratch((components.Length + FlagsPerWord - 1) / FlagsPerWord);
        seen.Clear();
        var unique = 0;
        var reference = components[0];
        for (var column = 0; column < inputs.Count; column++)
        {
            var index = inputs.Get(column);
            if ((uint)index >= (uint)components.Length || components[index].Horizontal != reference.Horizontal || components[index].Vertical != reference.Vertical)
            {
                throw new InvalidDataException("The JPEG 2000 transform inputs must refer to a common sample lattice.");
            }

            ref var word = ref seen[index / FlagsPerWord];
            var bit = 1U << (index % FlagsPerWord);
            if ((word & bit) != 0)
            {
                continue;
            }

            word |= bit;
            unique++;
        }

        if (unique != components.Length)
        {
            throw new InvalidDataException("The JPEG 2000 transform collection does not reference all coded components.");
        }
    }

    /// <summary>Writes J-2 matrix rows to their associated image planes, supplying zero for null components.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    /// <param name="transform">The selected collection and matrix arrays.</param>
    /// <param name="tile">The decoded coded-components of the tile.</param>
    /// <param name="destination">The sample destination and CBD precisions.</param>
    /// <param name="nonlinear">The point transform of the reconstructed components.</param>
    /// <param name="token">Cancels writing the transformed samples.</param>
    private static void WriteCollection<TSample>(
        scoped Transform transform,
        scoped TileSamples tile,
        scoped Destination<TSample> destination,
        scoped Jpeg2000NonlinearityScan nonlinear,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        Span<int> mapping = stackalloc int[Jpeg2000Header.MaximumNativeComponents];
        using var mapBuffer = new Jpeg2000LayerBuffer<int>(mapping);
        var outputOrder = mapBuffer.Scratch(destination.Planes.Length);
        MapOutputs(transform.Collection.Outputs, outputOrder);
        var bounds = tile.Components[0].ReducedBounds;
        var (width, height) = bounds.Size;
        if (!bounds.HasSamples)
        {
            return;
        }

        const int StackRow = 256;
        Span<double> rowStorage = stackalloc double[StackRow];
        using var rowBuffer = new Jpeg2000LayerBuffer<double>(rowStorage);
        Span<double> weightStorage = stackalloc double[Jpeg2000Header.MaximumNativeComponents];
        using var weightBuffer = new Jpeg2000LayerBuffer<double>(weightStorage);
        var weights = weightBuffer.Scratch(transform.Matrix.IsEmpty ? 0 : transform.Collection.Inputs.Count);
        var row = rowBuffer.Scratch(width);
        for (var channel = 0; channel < outputOrder.Length; channel++)
        {
            var matrixRow = outputOrder[channel];
            var offset = transform.ReadRow(matrixRow, weights);
            var output = destination.GetChannel(channel, bounds, nonlinear.GetTransform(channel));
            for (var y = 0; y < height; y++)
            {
                token.ThrowIfCancellationRequested();
                transform.AccumulateRow(tile, new(matrixRow, y, offset), weights, row);
                output.Write(row, y, token);
            }
        }
    }

    /// <summary>Maps each final component to its unique matrix row.</summary>
    /// <param name="outputs">The indices in transform row order.</param>
    /// <param name="mapping">One slot per reconstructed component.</param>
    /// <exception cref="InvalidDataException">An output index is outside CBD or repeated.</exception>
    private static void MapOutputs(Jpeg2000DecorrelationIndices outputs, Span<int> mapping)
    {
        mapping.Fill(-1);
        for (var row = 0; row < outputs.Count; row++)
        {
            var output = outputs.Get(row);
            if ((uint)output >= (uint)mapping.Length || mapping[output] >= 0)
            {
                throw new InvalidDataException("A JPEG 2000 transform output index is invalid or repeated.");
            }

            mapping[output] = row;
        }
    }

    /// <summary>Applies the ordinary level shift and keeps the CBD layout for a tile with no MCO stages.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    /// <param name="tile">The decoded coded-components of the tile.</param>
    /// <param name="destination">The declared reconstructed layout.</param>
    /// <param name="nonlinear">The optional inverse point transforms.</param>
    /// <param name="token">Cancels writing rows.</param>
    /// <exception cref="InvalidDataException">The untransformed tile cannot supply the CBD component count.</exception>
    private static void WriteUntransformed<TSample>(scoped TileSamples tile, scoped Destination<TSample> destination, scoped Jpeg2000NonlinearityScan nonlinear, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        if (tile.Components.Length != destination.Planes.Length)
        {
            throw new InvalidDataException("A tile with no array transform must retain the coded component count.");
        }

        for (var channel = 0; channel < tile.Components.Length; channel++)
        {
            var bounds = tile.Components[channel].ReducedBounds;
            if (!bounds.HasSamples)
            {
                continue;
            }

            var output = destination.GetChannel(channel, bounds, nonlinear.GetTransform(channel));
            var precision = tile.Planes[channel].Precision;
            var midpoint = 1L << (precision.Bits - 1);
            for (var y = 0; y < bounds.Size.Height; y++)
            {
                token.ThrowIfCancellationRequested();
                var row = tile.GetRow(channel, y);
                var shift = precision.Signed ? 0 : midpoint;
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = Math.Round(Math.Clamp(row[x], -midpoint, midpoint - 1)) + shift;
                }

                output.Write(row, y, token);
            }
        }
    }

    /// <summary>The coded geometry and main header of a transform image.</summary>
    /// <param name="bytes">The raw codestream.</param>
    /// <param name="header">The main transform marker scope.</param>
    /// <param name="planes">The coded component sample geometries.</param>
    /// <param name="grid">The reference-grid tile partition.</param>
    /// <param name="reduction">The number of finest resolutions omitted from output.</param>
    private readonly ref struct CodedImage(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> header, ReadOnlySpan<Jpeg2000ComponentPlane> planes, Jpeg2000TileGrid grid, int reduction)
    {
        /// <summary>Gets the raw codestream.</summary>
        internal ReadOnlySpan<byte> Bytes { get; } = bytes;

        /// <summary>Gets the main transform marker scope.</summary>
        internal ReadOnlySpan<byte> Header { get; } = header;

        /// <summary>Gets the coded component sample geometries.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;

        /// <summary>Gets the reference-grid tile partition.</summary>
        internal Jpeg2000TileGrid Grid { get; } = grid;

        /// <summary>Gets the number of finest resolutions omitted from output.</summary>
        internal int Reduction { get; } = reduction;
    }

    /// <summary>The reusable coefficient storage and the layouts of the current tile.</summary>
    /// <param name="storage">The 64-bit workspace large enough for any tile.</param>
    /// <param name="length">The number of samples in the current tile.</param>
    /// <param name="components">The tile-component layouts.</param>
    /// <param name="planes">The coded component descriptors from SIZ.</param>
    private readonly ref struct TileWorkspace(Span<long> storage, int length, ReadOnlySpan<Jpeg2000SampledTileComponent> components, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        /// <summary>Gets the 64-bit workspace large enough for any tile.</summary>
        internal Span<long> Storage { get; } = storage;

        /// <summary>Gets the number of samples in the current tile.</summary>
        internal int Length { get; } = length;

        /// <summary>Gets the tile-component layouts.</summary>
        internal ReadOnlySpan<Jpeg2000SampledTileComponent> Components { get; } = components;

        /// <summary>Gets the coded component descriptors from SIZ.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;
    }

    /// <summary>The bounded sources for one tile's effective transform definitions.</summary>
    /// <param name="main">The main header bytes.</param>
    /// <param name="tile">The first tile-part header bytes.</param>
    /// <param name="arrayTransform">Whether the tile's COD selects array decorrelation.</param>
    private readonly ref struct MarkerScope(ReadOnlySpan<byte> main, ReadOnlySpan<byte> tile, bool arrayTransform)
    {
        /// <summary>Gets the main header bytes.</summary>
        internal ReadOnlySpan<byte> Main { get; } = main;

        /// <summary>Gets the first tile-part header bytes.</summary>
        internal ReadOnlySpan<byte> Tile { get; } = tile;

        /// <summary>Gets whether the tile's COD selects array decorrelation.</summary>
        internal bool ArrayTransform { get; } = arrayTransform;
    }

    /// <summary>The reconstructed coded samples and their geometry within the current tile.</summary>
    private readonly ref struct TileSamples
    {
        /// <summary>The unclipped sample workspace of every coded component.</summary>
        private readonly Span<double> _samples;

        /// <summary>Initializes a new instance of the <see cref="TileSamples"/> struct.</summary>
        /// <param name="samples">The unclipped sample workspace of every coded component.</param>
        /// <param name="components">The reconstructed coded-component tile layouts.</param>
        /// <param name="planes">The coded component precision and sampling.</param>
        internal TileSamples(Span<double> samples, ReadOnlySpan<Jpeg2000SampledTileComponent> components, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
        {
            _samples = samples;
            Components = components;
            Planes = planes;
        }

        /// <summary>Gets the reconstructed coded-component tile layouts.</summary>
        internal ReadOnlySpan<Jpeg2000SampledTileComponent> Components { get; }

        /// <summary>Gets the coded component precision and sampling.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; }

        /// <summary>Gets a row of one reconstructed coded component.</summary>
        /// <param name="component">The coded component number.</param>
        /// <param name="row">The tile-local row on the component lattice.</param>
        /// <returns>The row in the unclipped sample workspace.</returns>
        internal Span<double> GetRow(int component, int row)
        {
            var plane = Components[component];
            var width = plane.ReducedBounds.Size.Width;
            return _samples.Slice(plane.Offset + (row * width), width);
        }
    }

    /// <summary>The additive offset and position of one matrix output row.</summary>
    /// <param name="Index">The matrix row, or -1 for a null component.</param>
    /// <param name="ImageRow">The tile-local sample row.</param>
    /// <param name="Offset">The additive offset of the matrix row.</param>
    private readonly record struct MatrixRow(int Index, int ImageRow, double Offset);

    /// <summary>The selected matrix, additive offsets and associated input and output component lists.</summary>
    private readonly ref struct Transform
    {
        /// <summary>The output offsets, or an empty view when none are signalled.</summary>
        private readonly Jpeg2000DecorrelationArray _offsets;

        /// <summary>Initializes a new instance of the <see cref="Transform"/> struct.</summary>
        /// <param name="collection">The component collection.</param>
        /// <param name="matrix">The matrix coefficients, or an empty view for an identity.</param>
        /// <param name="offsets">The output offsets, or an empty view when none are signalled.</param>
        internal Transform(Jpeg2000DecorrelationCollection collection, Jpeg2000DecorrelationArray matrix, Jpeg2000DecorrelationArray offsets)
        {
            Collection = collection;
            Matrix = matrix;
            _offsets = offsets;
        }

        /// <summary>Gets the component collection.</summary>
        internal Jpeg2000DecorrelationCollection Collection { get; }

        /// <summary>Gets the matrix coefficients, or an empty view for an identity.</summary>
        internal Jpeg2000DecorrelationArray Matrix { get; }

        /// <summary>Reads one row of the matrix once for its whole output plane.</summary>
        /// <param name="row">The row, or -1 for a null component.</param>
        /// <param name="weights">The reusable coefficient storage.</param>
        /// <returns>The row's additive offset.</returns>
        internal double ReadRow(int row, Span<double> weights)
        {
            if (row < 0)
            {
                return 0;
            }

            for (var column = 0; column < weights.Length; column++)
            {
                weights[column] = Matrix.Get((row * weights.Length) + column);
            }

            return _offsets.IsEmpty ? 0 : _offsets.Get(row);
        }

        /// <summary>Computes one scanline of J-2 without rounding the inputs.</summary>
        /// <param name="tile">The spatially reconstructed tile.</param>
        /// <param name="position">The matrix row and sample scanline.</param>
        /// <param name="weights">The decoded matrix coefficients of the output.</param>
        /// <param name="destination">The row accumulator.</param>
        internal void AccumulateRow(scoped TileSamples tile, MatrixRow position, ReadOnlySpan<double> weights, Span<double> destination)
        {
            var (row, scanline, offset) = position;
            if (row < 0)
            {
                destination.Clear();
                return;
            }

            if (Matrix.IsEmpty)
            {
                if (row < Collection.Inputs.Count)
                {
                    tile.GetRow(Collection.Inputs.Get(row), scanline).CopyTo(destination);
                    AddOffset(destination, offset);
                }
                else
                {
                    destination.Fill(offset);
                }

                return;
            }

            // 0 + x * w equals x * w exactly, so the first product replaces clearing the row.
            Jpeg2000DecorrelationRows.Multiply(destination, tile.GetRow(Collection.Inputs.Get(0), scanline), weights[0]);
            for (var column = 1; column < weights.Length; column++)
            {
                Jpeg2000DecorrelationRows.MultiplyAdd(destination, tile.GetRow(Collection.Inputs.Get(column), scanline), weights[column]);
            }

            AddOffset(destination, offset);
        }

        /// <summary>Adds the output row's offset after the matrix products.</summary>
        /// <param name="destination">The row accumulator.</param>
        /// <param name="offset">The additive offset.</param>
        private static void AddOffset(Span<double> destination, double offset)
        {
            if (offset != 0)
            {
                Jpeg2000DecorrelationRows.AddScalar(destination, offset);
            }
        }
    }

    /// <summary>The reconstructed image's caller-owned output.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    private readonly ref struct Destination<TSample>
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        /// <summary>The exact caller-owned output samples.</summary>
        private readonly Span<TSample> _samples;

        /// <summary>The CBD precision of each reconstructed component.</summary>
        private readonly Jpeg2000DecorrelationDepths _depths;

        /// <summary>Initializes a new instance of the <see cref="Destination{TSample}"/> struct.</summary>
        /// <param name="planes">The reconstructed planar descriptors.</param>
        /// <param name="samples">The exact caller-owned output samples.</param>
        /// <param name="depths">The CBD precision of each reconstructed component.</param>
        internal Destination(ReadOnlySpan<Jpeg2000ComponentPlane> planes, Span<TSample> samples, Jpeg2000DecorrelationDepths depths)
        {
            Planes = planes;
            _samples = samples;
            _depths = depths;
        }

        /// <summary>Gets the reconstructed planar descriptors.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; }

        /// <summary>Positions the output on the destination plane using the coded tile lattice.</summary>
        /// <param name="channel">The reconstructed component index.</param>
        /// <param name="bounds">The tile extent on its component lattice.</param>
        /// <param name="nonlinearity">The point transform applied after the CBD range.</param>
        /// <returns>The target plane and its clipping range.</returns>
        internal Channel<TSample> GetChannel(int channel, Jpeg2000Bounds bounds, Jpeg2000NonlinearityMarker nonlinearity)
        {
            var plane = Planes[channel];
            var origin = plane.SampleOffset + ((int)(bounds.Top - plane.Top) * plane.Size.Width) + (int)(bounds.Left - plane.Left);
            return new(_samples[origin..], plane.Size.Width, _depths.GetPrecision(channel), nonlinearity);
        }
    }

    /// <summary>One final component's output buffer, CBD precision and reverse point transform.</summary>
    /// <typeparam name="TSample">The final integer sample storage.</typeparam>
    private readonly ref struct Channel<TSample>
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        /// <summary>The destination beginning at the tile's first sample.</summary>
        private readonly Span<TSample> _output;

        /// <summary>The number of samples between destination rows.</summary>
        private readonly int _stride;

        /// <summary>The CBD precision before the reverse point transform.</summary>
        private readonly Jpeg2000SamplePrecision _precision;

        /// <summary>The reverse point transform for this component.</summary>
        private readonly Jpeg2000NonlinearityMarker _nonlinear;

        /// <summary>Initializes a new instance of the <see cref="Channel{TSample}"/> struct.</summary>
        /// <param name="output">The destination beginning at the tile's first sample.</param>
        /// <param name="stride">The number of samples between destination rows.</param>
        /// <param name="precision">The CBD precision before the reverse point transform.</param>
        /// <param name="nonlinear">The reverse point transform for this component.</param>
        /// <exception cref="InvalidDataException">The point transform does not match the CBD precision.</exception>
        internal Channel(Span<TSample> output, int stride, Jpeg2000SamplePrecision precision, Jpeg2000NonlinearityMarker nonlinear)
        {
            _ = nonlinear.GetOutputPrecision(precision);
            _output = output;
            _stride = stride;
            _precision = precision;
            _nonlinear = nonlinear;
        }

        /// <summary>Clips a complete matrix row and applies Annex K before writing the native destination.</summary>
        /// <param name="row">The floating-point result, reused for the final integer codes.</param>
        /// <param name="index">The row number within the tile.</param>
        /// <param name="token">Cancels range conversion.</param>
        /// <exception cref="InvalidDataException">The matrix produces an indeterminate result.</exception>
        internal void Write(Span<double> row, int index, CancellationToken token)
        {
            var maximum = Jpeg2000NonlinearityMarker.MaximumCode(_precision.Bits);
            var bias = Jpeg2000NonlinearityMarker.Bias(_precision);
            var codes = Jpeg2000DecorrelationRows.RoundToCodes(row, -bias, maximum - bias);
            _nonlinear.Apply(codes, _precision, token);
            var target = _output.Slice(index * _stride, row.Length);

            // The plane descriptors were validated against the sample type, so every transformed code fits.
            for (var pixel = 0; pixel < target.Length; pixel++)
            {
                target[pixel] = TSample.CreateTruncating(codes[pixel]);
            }
        }
    }
}
