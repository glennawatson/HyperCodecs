// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes configurable Part 1 tiles, quantizers and quality-layer packets.</summary>
internal static class Jpeg2000ConfiguredEncoder
{
    /// <summary>The exponent width of one precinct dimension in SPcod.</summary>
    private const int PrecinctAxisBits = 4;

    /// <summary>Validates the settings and writes each tile-part using reusable staging.</summary>
    /// <param name="pixels">The tightly packed straight-alpha RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The transform, partition and quality settings.</param>
    /// <param name="jp2">Whether to write JP2 boxes and opacity.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="token">Cancels before writing or between code-blocks.</param>
    internal static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        in Jpeg2000EncodingOptions options,
        bool jp2,
        IBufferWriter<byte> destination,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var grid = Validate(size, options);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        token.ThrowIfCancellationRequested();
        Span<byte> table = stackalloc byte[Jpeg2000Header.MaximumDecodedLevels + 1];
        var precincts = WritePrecincts(table, options);
        var levels = options.DecompositionLevels;
        var components = jp2 ? ImageSize.PixelBytes : Jpeg2000Header.ColorComponents;
        Jpeg2000ComponentRegistrationMarker.ValidateCount(options.ComponentRegistrations.Length, components);
        var plan = Jpeg2000EncodeTilePacketsPlan.Create(components, options, table[..precincts]);
        Span<byte> steps = stackalloc byte[Jpeg2000EncodeQuantization.MaximumLength];
        var step = options.QuantizationStep;
        var quantization = step == 0
            ? Jpeg2000EncodeHeaders.QuantizationFor(levels)
            : steps[..Jpeg2000EncodeQuantization.Write(steps, step, levels)];
        if (jp2)
        {
            Jpeg2000EncodeHeaders.WriteFile(destination, size, options);
        }

        Jpeg2000EncodeHeaders.WriteMain(destination, size, components, options, table[..precincts], quantization);
        WriteTiles(pixels, destination, new(grid, plan, step != 0), quantization, token);
        destination.Write(Jpeg2000EncodeHeaders.EndMarker);
    }

    /// <summary>Checks the source and settings before publishing a header.</summary>
    /// <param name="size">The full image dimensions.</param>
    /// <param name="options">The requested layout and quality.</param>
    /// <returns>The validated tile grid.</returns>
    internal static Jpeg2000TileGrid Validate(ImageSize size, in Jpeg2000EncodingOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)options.DecompositionLevels, (uint)Jpeg2000Header.MaximumDecodedLevels, nameof(options.DecompositionLevels));
        ArgumentOutOfRangeException.ThrowIfZero(options.QualityLayers, nameof(options.QualityLayers));
        ValidatePackets(options);
        var tile = options.TileSize;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tile.Width, nameof(options.TileSize));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tile.Height, nameof(options.TileSize));
        var columns = ((size.Width - 1) / tile.Width) + 1;
        var count = (long)columns * (((size.Height - 1) / tile.Height) + 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, (long)ushort.MaxValue, nameof(options.TileSize));
        var step = options.QuantizationStep;
        Jpeg2000EncodeQuantization.ValidateSubbandSteps(options.SubbandQuantizationSteps.Span, options.DecompositionLevels, step);
        if (step != 0)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(float.IsFinite(step), false, nameof(options.QuantizationStep));
            ArgumentOutOfRangeException.ThrowIfLessThan(step, Jpeg2000EncodeQuantization.MinimumStep, nameof(options.QuantizationStep));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(step, Jpeg2000EncodeQuantization.MaximumStep, nameof(options.QuantizationStep));
        }

        return new(new(0, 0, (uint)size.Width, (uint)size.Height), 0, 0, (uint)tile.Width, (uint)tile.Height, columns, (int)count);
    }

    /// <summary>Encodes the requested uniform or per-resolution precinct dimensions in SPcod order.</summary>
    /// <param name="target">The COD precinct table scratch.</param>
    /// <param name="options">The requested precinct dimensions and decomposition count.</param>
    /// <returns>The number of explicit precinct bytes.</returns>
    internal static int WritePrecincts(Span<byte> target, in Jpeg2000EncodingOptions options)
    {
        var sizes = options.ResolutionPrecinctSizes.Span;
        if (sizes.IsEmpty && options.PrecinctSize == default)
        {
            return 0;
        }

        var resolutions = options.DecompositionLevels + 1;
        if (!sizes.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(sizes.Length, resolutions, nameof(options.ResolutionPrecinctSizes));
        }

        for (var level = 0; level < resolutions; level++)
        {
            var size = sizes.IsEmpty ? options.PrecinctSize : sizes[level];
            const int MinimumDetailSide = 2;
            var minimum = level == 0 ? 1 : MinimumDetailSide;
            var x = PrecinctExponent(size.Width, minimum);
            var y = PrecinctExponent(size.Height, minimum);
            target[level] = (byte)(x | (y << PrecinctAxisBits));
        }

        return resolutions;
    }

    /// <summary>Validates and derives a four-bit precinct exponent.</summary>
    /// <param name="side">The requested side length.</param>
    /// <param name="minimum">The smallest side for this resolution.</param>
    /// <returns>The exponent of the validated power of two.</returns>
    private static int PrecinctExponent(int side, int minimum)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(side, minimum);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(side, Jpeg2000PrecinctSizes.DefaultSide);
        ArgumentOutOfRangeException.ThrowIfNotEqual(BitOperations.IsPow2(side), true, nameof(side));
        return BitOperations.Log2((uint)side);
    }

    /// <summary>Checks the Annex A progression, packet flags and dimensions before writing COD.</summary>
    /// <param name="options">The requested packet and code-block settings.</param>
    private static void ValidatePackets(in Jpeg2000EncodingOptions options)
    {
        const Jpeg2000PacketMarkers SupportedMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)options.Progression, (uint)Jpeg2000Progression.ComponentPositionResolutionLayer, nameof(options.Progression));
        ArgumentOutOfRangeException.ThrowIfNotEqual(options.PacketMarkers & SupportedMarkers, options.PacketMarkers, nameof(options.PacketMarkers));
        var style = options.EffectiveBlockStyle;
        var allowed = options.HighThroughput ? Jpeg2000HighThroughputCoding.Style | Jpeg2000BlockStyle.VerticalCausal : Jpeg2000BlockStyle.All;
        ArgumentOutOfRangeException.ThrowIfNotEqual(style & allowed, style, nameof(options.BlockStyle));
        var block = options.EffectiveBlockSize;
        ValidateBlockSide(block.Width);
        ValidateBlockSide(block.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(block.Width * block.Height, Jpeg2000Header.MaximumBlockArea, nameof(options.CodeBlockSize));
    }

    /// <summary>Checks a single code-block side against T.800 Table A.18.</summary>
    /// <param name="side">The requested dimension in samples.</param>
    private static void ValidateBlockSide(int side)
    {
        const int Minimum = 1 << Jpeg2000Header.MinimumBlockExponent;
        ArgumentOutOfRangeException.ThrowIfLessThan(side, Minimum, nameof(Jpeg2000EncodingOptions.CodeBlockSize));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(side, Jpeg2000Header.MaximumBlockSide, nameof(Jpeg2000EncodingOptions.CodeBlockSize));
        ArgumentOutOfRangeException.ThrowIfEqual(BitOperations.IsPow2(side), false, nameof(Jpeg2000EncodingOptions.CodeBlockSize));
    }

    /// <summary>Rents coefficient and line storage once for all tiles.</summary>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="layout">The transform and tile geometry.</param>
    /// <param name="quantization">The signalled step sizes.</param>
    /// <param name="token">Cancels between tiles and packets.</param>
    private static void WriteTiles(
        ReadOnlySpan<byte> pixels,
        IBufferWriter<byte> destination,
        in Layout layout,
        ReadOnlySpan<byte> quantization,
        CancellationToken token)
    {
        var size = layout.Grid.MaximumTileSize;
        var area = size.Width * size.Height;
        var maximumSide = layout.Plan.Levels == 0 ? 0 : Math.Max(size.Width, size.Height);
        var planeLength = area * layout.Plan.Components;
        var integer = ArrayPool<short>.Shared.Rent(planeLength + maximumSide);
        float[]? irreversible = null;
        var packets = default(Jpeg2000EncodeTilePacketsStorage);
        try
        {
            if (layout.Irreversible)
            {
                irreversible = ArrayPool<float>.Shared.Rent(area + maximumSide);
            }

            var workspace = new Workspace(integer.AsSpan(0, planeLength), integer.AsSpan(planeLength, maximumSide), irreversible, area);
            WriteGrid(pixels, destination, layout, quantization, workspace, ref packets, token);
        }
        finally
        {
            packets.Dispose();
            if (irreversible is not null)
            {
                ArrayPool<float>.Shared.Return(irreversible);
            }

            ArrayPool<short>.Shared.Return(integer);
        }
    }

    /// <summary>Writes one complete LRCP tile-part per grid cell.</summary>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="layout">The transform and tile geometry.</param>
    /// <param name="quantization">The signalled step sizes.</param>
    /// <param name="workspace">Reusable coefficient planes and line scratch.</param>
    /// <param name="packets">Reusable packet state.</param>
    /// <param name="token">Cancels between tiles and packets.</param>
    private static void WriteGrid(
        ReadOnlySpan<byte> pixels,
        IBufferWriter<byte> destination,
        in Layout layout,
        scoped ReadOnlySpan<byte> quantization,
        scoped in Workspace workspace,
        scoped ref Jpeg2000EncodeTilePacketsStorage packets,
        CancellationToken token)
    {
        var grid = layout.Grid;
        var rowBytes = grid.Image.Size.Width * ImageSize.PixelBytes;
        for (var index = 0; index < grid.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var tile = grid.GetTile(index);
            var offset = ((int)tile.Top * rowBytes) + ((int)tile.Left * ImageSize.PixelBytes);
            TransformTile(pixels[offset..], rowBytes, tile, layout, quantization, workspace, token);
            packets.Reset();
            Jpeg2000EncodeTilePackets.Prepare(workspace.Planes, tile, layout.Plan, quantization, ref packets, token);
            Jpeg2000EncodedPacketOrder.Write(layout.Plan, tile, ref packets, token);
            Jpeg2000EncodeHeaders.WriteTile(destination, index, packets.Output.Items);
        }
    }

    /// <summary>Level shifts each component and applies the selected analysis transform and quantization.</summary>
    /// <param name="pixels">The input beginning at the tile's upper-left pixel.</param>
    /// <param name="rowBytes">The input image row distance.</param>
    /// <param name="tile">The clipped tile rectangle.</param>
    /// <param name="layout">The component count and transform.</param>
    /// <param name="quantization">The signalled step sizes.</param>
    /// <param name="workspace">The reusable coefficient storage.</param>
    /// <param name="token">Cancels between components and filter lines.</param>
    private static void TransformTile(
        ReadOnlySpan<byte> pixels,
        int rowBytes,
        Jpeg2000Bounds tile,
        in Layout layout,
        ReadOnlySpan<byte> quantization,
        scoped in Workspace workspace,
        CancellationToken token)
    {
        var (width, height) = tile.Size;
        var area = width * height;
        var raster = new Jpeg2000EncoderTile(width, height, rowBytes);
        for (var component = 0; component < layout.Plan.Components; component++)
        {
            var plane = workspace.Planes.Slice(component * area, area);
            Jpeg2000EncodeSamples.ReadPlane(pixels, component, raster, plane, token);
            if (layout.Irreversible)
            {
                var samples = workspace.Float[..area];
                Widen(plane, samples);
                Jpeg2000ForwardLines.Decompose(samples, tile, layout.Plan.Levels, workspace.FloatScratch, token);
                Jpeg2000EncodeQuantization.Apply(samples, plane, quantization, token);
            }
            else
            {
                Jpeg2000Forward53Grid.Decompose(plane, tile, layout.Plan.Levels, workspace.ShortScratch, token);
            }
        }
    }

    /// <summary>Converts a level-shifted integer plane to floating point without rounding.</summary>
    /// <param name="source">The integer samples.</param>
    /// <param name="target">The floating-point plane.</param>
    private static void Widen(ReadOnlySpan<short> source, Span<float> target)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector128<short>.Count; index += Vector128<short>.Count)
            {
                var samples = Vector128.LoadUnsafe(in source[index]);
                Vector128.ConvertToSingle(Vector128.WidenLower(samples)).StoreUnsafe(ref target[index]);
                Vector128.ConvertToSingle(Vector128.WidenUpper(samples)).StoreUnsafe(ref target[index + Vector128<float>.Count]);
            }
        }

        for (; index < source.Length; index++)
        {
            target[index] = source[index];
        }
    }

    /// <summary>The tile partition and common packet parameters.</summary>
    /// <param name="Grid">The reference-grid tile partition.</param>
    /// <param name="Plan">The component, decomposition and precinct settings.</param>
    /// <param name="Irreversible">Whether to analyze with 9/7 and quantize the coefficients.</param>
    private readonly record struct Layout(Jpeg2000TileGrid Grid, Jpeg2000EncodeTilePacketsPlan Plan, bool Irreversible);

    /// <summary>Holds reusable component planes and one line of transform scratch.</summary>
    /// <param name="planes">The packed integer coefficients.</param>
    /// <param name="shortScratch">The reversible path's line storage.</param>
    /// <param name="floating">The irreversible plane followed by its line storage.</param>
    /// <param name="area">The largest tile area.</param>
    private readonly ref struct Workspace(Span<short> planes, Span<short> shortScratch, Span<float> floating, int area)
    {
        /// <summary>Gets the packed component planes.</summary>
        internal Span<short> Planes { get; } = planes;

        /// <summary>Gets the reversible line scratch.</summary>
        internal Span<short> ShortScratch { get; } = shortScratch;

        /// <summary>Gets the irreversible coefficient plane.</summary>
        internal Span<float> Float { get; } = floating.IsEmpty ? default : floating[..area];

        /// <summary>Gets the irreversible line scratch.</summary>
        internal Span<float> FloatScratch { get; } = floating.IsEmpty ? default : floating[area..];
    }
}
