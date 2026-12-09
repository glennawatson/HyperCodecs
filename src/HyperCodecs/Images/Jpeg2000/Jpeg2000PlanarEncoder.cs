// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Encodes JPEG 2000 component planes without reducing their precision to eight bits.</summary>
internal static class Jpeg2000PlanarEncoder
{
    /// <summary>Writes a Part 1 codestream with independently sampled component planes.</summary>
    /// <typeparam name="T">The signed storage type for native samples.</typeparam>
    /// <param name="samples">The native sample buffer.</param>
    /// <param name="size">The zero-origin reference-grid size.</param>
    /// <param name="planes">The sizes, offsets, precision and sampling of the planes.</param>
    /// <param name="options">The transform, tiling and packet settings.</param>
    /// <param name="wrapper">The file wrapper, or null for a raw codestream.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="token">Cancels tile and packet processing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode<T>(
        ReadOnlySpan<T> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        Jpeg2000FileHeaderWrapper? wrapper,
        IBufferWriter<byte> destination,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T> =>
        Encode(new Raster<T>(samples, default, planes, 0), size, options, wrapper, destination, token);

    /// <summary>Writes full-resolution interleaved samples without an image-sized conversion buffer.</summary>
    /// <param name="samples">The native unsigned big-endian samples.</param>
    /// <param name="layout">The packed image shape and precision.</param>
    /// <param name="options">The transform, tiling and packet settings.</param>
    /// <param name="wrapper">The file wrapper and metadata, or null for a raw codestream.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="token">Cancels tile and packet processing.</param>
    [SkipLocalsInit]
    internal static void EncodePacked(
        ReadOnlySpan<byte> samples,
        in Jpeg2000PackedLayout layout,
        in Jpeg2000EncodingOptions options,
        Jpeg2000FileHeaderWrapper? wrapper,
        IBufferWriter<byte> destination,
        CancellationToken token)
    {
        var (size, components, bits) = layout;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(components);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(components, Jpeg2000Header.MaximumCodestreamComponents);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bits, Jpeg2000SamplePrecision.MaximumDeclaredBits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        var bytesPerPixel = components * Jpeg2000PackedSamples.SampleBytes(bits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, (long)(samples.Length / bytesPerPixel), nameof(samples));
        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var componentBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(storage);
        var planes = componentBuffer.Scratch(components);
        planes.Fill(new(size, 0, 0, 0, 1, 1, new(bits, false)));
        if (bits <= Jpeg2000SamplePrecision.MaximumNativeBits && !NeedsWideCoefficients(options.NonlinearCodedPrecisions.Span))
        {
            Encode(new Raster<int>(default, samples, planes, components), size, options, wrapper, destination, token);
        }
        else
        {
            Encode(new Raster<long>(default, samples, planes, components), size, options, wrapper, destination, token);
        }
    }

    /// <summary>Encodes RGBA with colour decorrelation, omitting the source opacity bytes only for a raw codestream.</summary>
    /// <param name="pixels">The packed RGBA8 source.</param>
    /// <param name="size">The full source raster size.</param>
    /// <param name="options">The transform and packet settings.</param>
    /// <param name="jp2">Whether to write a JP2 file with an opacity channel.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="token">Cancels the encoding operation.</param>
    internal static void EncodeRedGreenBlueAlpha(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        in Jpeg2000EncodingOptions options,
        bool jp2,
        IBufferWriter<byte> destination,
        CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        var planes = storage[..(jp2 ? ImageSize.PixelBytes : Jpeg2000Header.ColorComponents)];
        planes.Fill(new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)));
        Jpeg2000FileHeaderWrapper? wrapper = jp2 ? new(new(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.Straight, default), false) : null;
        if (NeedsWideCoefficients(options.NonlinearCodedPrecisions.Span))
        {
            Encode(new Raster<long>(default, pixels, planes, ImageSize.PixelBytes), size, options, wrapper, destination, token);
        }
        else
        {
            Encode(new Raster<int>(default, pixels, planes, ImageSize.PixelBytes), size, options, wrapper, destination, token);
        }
    }

    /// <summary>Writes the shared codestream from either native source layout.</summary>
    /// <typeparam name="T">The signed storage type for native samples and coefficients.</typeparam>
    /// <param name="raster">The validated packed source or caller-supplied plane descriptors.</param>
    /// <param name="size">The zero-origin reference-grid size.</param>
    /// <param name="options">The transform, tiling and packet settings.</param>
    /// <param name="wrapper">The file wrapper, or null for a raw codestream.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="token">Cancels tile and packet processing.</param>
    [SkipLocalsInit]
    private static void Encode<T>(
        scoped Raster<T> raster,
        ImageSize size,
        in Jpeg2000EncodingOptions options,
        Jpeg2000FileHeaderWrapper? wrapper,
        IBufferWriter<byte> destination,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(destination);
        token.ThrowIfCancellationRequested();
        var grid = Jpeg2000ConfiguredEncoder.Validate(size, options);
        var planes = raster.Planes;
        var precisionLimit = typeof(T) == typeof(long) ? Jpeg2000SamplePrecision.MaximumDeclaredBits : Jpeg2000SamplePrecision.MaximumNativeBits;
        var sampleCount = raster.Packed.IsEmpty ? raster.Samples.Length : raster.Packed.Length;
        var storageSize = ValidatePlanes(sampleCount, planes, grid, options, precisionLimit);
        Jpeg2000ComponentRegistrationMarker.ValidateCount(options.ComponentRegistrations.Length, planes.Length);
        var transforms = options.NonlinearTransforms.Span;
        Span<ulong> orderScratch = transforms.IsEmpty ? [] : stackalloc ulong[Jpeg2000Header.MaximumNativeComponents];
        using var orderBuffer = new Jpeg2000LayerBuffer<ulong>(orderScratch);
        var order = orderBuffer.Scratch(transforms.Length);
        Jpeg2000NonlinearEncoding.Index(transforms, order, grid.Count, planes.Length, token);
        var codedPrecisions = options.NonlinearCodedPrecisions.Span;
        Span<Jpeg2000ComponentPlane> codedScratch = codedPrecisions.IsEmpty ? [] : stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var codedBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(codedScratch);
        var coded = GetCodedPlanes(planes, transforms, codedPrecisions, codedBuffer.Scratch(codedPrecisions.IsEmpty ? 0 : planes.Length), precisionLimit);
        if (options.ColorTransform)
        {
            ValidateTransform(coded);
        }

        // Only the bytes written by the precinct and quantization builders are consumed.
        Span<byte> precinctTable = stackalloc byte[Jpeg2000Header.MaximumDecodedLevels + 1];
        var precincts = precinctTable[..Jpeg2000ConfiguredEncoder.WritePrecincts(precinctTable, options)];
        Span<byte> quantizationScratch = stackalloc byte[Jpeg2000Header.MaximumNativeComponents * Jpeg2000EncodeQuantization.MaximumReversibleLength];
        using var quantizationBuffer = new Jpeg2000LayerBuffer<byte>(quantizationScratch);
        var step = options.QuantizationStep;
        var quantization = step == 0
            ? quantizationBuffer.Scratch(planes.Length * Jpeg2000EncodeHeaders.QuantizationFor(options.DecompositionLevels).Length)
            : quantizationScratch;
        var length = WriteQuantization(quantization, coded, options);
        var tables = quantization[..(step == 0 ? planes.Length * length : length)];
        var plan = Jpeg2000EncodeTilePacketsPlan.Create(planes.Length, options, precincts);
        WriteFileHeader(destination, grid, new(planes, coded), wrapper, options, order, token);

        Jpeg2000EncodeHeaders.WritePlanarMain(destination, size, coded, options, precincts, tables, length);
        var mainCount = Jpeg2000NonlinearEncoding.CountScope(order, Jpeg2000NonlinearEncoding.MainHeader);
        Jpeg2000NonlinearEncoding.Write(destination, transforms, order[..mainCount], token);
        var layout = new Layout(grid, plan, storageSize, step != 0, options.ColorTransform, !options.SubbandQuantizationSteps.IsEmpty);
        var source = new Source<T>(raster, coded, tables, step == 0 ? length : 0)
        {
            Transforms = transforms,
            MainTransforms = order[..mainCount],
            TileTransforms = order[mainCount..],
            ForwardTransforms = !codedPrecisions.IsEmpty,
        };
        WriteTiles(source, layout, destination, token);
        destination.Write(Jpeg2000EncodeHeaders.EndMarker);
    }

    /// <summary>Checks whether the nonlinear transform produces wide codes from packed input.</summary>
    /// <param name="precisions">The requested SIZ precisions.</param>
    /// <returns>Whether any coded component needs long coefficients.</returns>
    private static bool NeedsWideCoefficients(ReadOnlySpan<Jpeg2000SamplePrecision> precisions)
    {
        foreach (var precision in precisions)
        {
            if (precision.Bits > Jpeg2000SamplePrecision.MaximumNativeBits)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates SIZ descriptors for forward transforms while retaining the input lattice and offsets.</summary>
    /// <param name="planes">The input plane descriptors.</param>
    /// <param name="transforms">The requested reverse transforms.</param>
    /// <param name="precisions">The desired coded precisions, or empty for already coded samples.</param>
    /// <param name="coded">The scratch storage for coded descriptors.</param>
    /// <param name="precisionLimit">The coefficient path's maximum supported precision.</param>
    /// <returns>The descriptors for writing SIZ and quantizing the coefficients.</returns>
    private static ReadOnlySpan<Jpeg2000ComponentPlane> GetCodedPlanes(
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        scoped ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms,
        scoped ReadOnlySpan<Jpeg2000SamplePrecision> precisions,
        Span<Jpeg2000ComponentPlane> coded,
        int precisionLimit)
    {
        if (precisions.IsEmpty)
        {
            return planes;
        }

        ArgumentOutOfRangeException.ThrowIfZero(transforms.Length, nameof(Jpeg2000EncodingOptions.NonlinearTransforms));
        ArgumentOutOfRangeException.ThrowIfNotEqual(precisions.Length, planes.Length, nameof(Jpeg2000EncodingOptions.NonlinearCodedPrecisions));
        for (var index = 0; index < planes.Length; index++)
        {
            var precision = precisions[index];
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(precision.Bits);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(precision.Bits, precisionLimit);
            coded[index] = planes[index] with { Precision = precision };
        }

        return coded;
    }

    /// <summary>Validates transform precision and writes the optional container metadata.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="grid">The image and tile layout signalled in SIZ.</param>
    /// <param name="components">The input and coded component descriptors.</param>
    /// <param name="wrapper">The requested file format, or null for a raw codestream.</param>
    /// <param name="options">The coding options including any nonlinear transforms.</param>
    /// <param name="order">The sorted transform keys.</param>
    /// <param name="token">Cancels checking the metadata and nonlinear scopes.</param>
    [SkipLocalsInit]
    private static void WriteFileHeader(
        IBufferWriter<byte> destination,
        in Jpeg2000TileGrid grid,
        scoped ComponentLayout components,
        Jpeg2000FileHeaderWrapper? wrapper,
        in Jpeg2000EncodingOptions options,
        ReadOnlySpan<ulong> order,
        CancellationToken token)
    {
        var reversible = options.QuantizationStep == 0;
        var coded = components.Coded;
        if (options.HighThroughput && wrapper is { } highThroughput)
        {
            // T.814 Annex D defines the JPH file for high throughput codestreams; JPX has no reader requirement for them.
            ArgumentOutOfRangeException.ThrowIfEqual(highThroughput.Jpx, true, nameof(options.HighThroughput));
            wrapper = highThroughput with { HighThroughput = true };
        }

        if (order.IsEmpty)
        {
            if (wrapper is { } file)
            {
                Jpeg2000FileHeader.Write(destination, grid.Image.Size, coded, file, reversible, token);
            }

            return;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(wrapper is { Jpx: false }, true, nameof(options.NonlinearTransforms));
        Span<Jpeg2000ComponentPlane> initial = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var planeBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(initial);
        var rendered = planeBuffer.Scratch(coded.Length);
        Jpeg2000NonlinearEncoding.Describe(options.NonlinearTransforms.Span, order, coded, rendered, grid.Count, token);
        if (!options.NonlinearCodedPrecisions.IsEmpty)
        {
            ValidateSourcePrecision(components.Source, rendered);
        }

        if (wrapper is { } jpx)
        {
            Jpeg2000FileHeader.Write(destination, grid.Image.Size, rendered, jpx with { HasNonlinearity = true }, reversible, token);
        }
    }

    /// <summary>Checks that the caller uses the complete rendered range for each source plane.</summary>
    /// <param name="source">The declared input plane descriptors.</param>
    /// <param name="rendered">The ranges of the components after the selected reverse transforms.</param>
    private static void ValidateSourcePrecision(ReadOnlySpan<Jpeg2000ComponentPlane> source, ReadOnlySpan<Jpeg2000ComponentPlane> rendered)
    {
        for (var index = 0; index < source.Length; index++)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(source[index].Precision, rendered[index].Precision, "planes");
        }
    }

    /// <summary>Checks the component lattice and sizes the reusable tile workspace.</summary>
    /// <param name="sampleCount">The length of the caller's sample span.</param>
    /// <param name="planes">The descriptors in codestream order.</param>
    /// <param name="grid">The reference-grid tile partition.</param>
    /// <param name="options">The selected packet progression and component transform.</param>
    /// <param name="precisionLimit">The largest precision supported by the input sample type.</param>
    /// <returns>The largest scratch sizes across the tile grid.</returns>
    private static StorageSize ValidatePlanes(
        int sampleCount,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000TileGrid grid,
        in Jpeg2000EncodingOptions options,
        int precisionLimit)
    {
        ArgumentOutOfRangeException.ThrowIfZero(planes.Length, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(planes.Length, Jpeg2000Header.MaximumCodestreamComponents, nameof(planes));
        var (width, height) = grid.MaximumTileSize;
        var total = 0;
        var side = 0;
        foreach (ref readonly var plane in planes)
        {
            ValidatePlane(sampleCount, plane, grid.Image, options.Progression, precisionLimit);
            var columns = (int)Jpeg2000Bounds.DivideUp((uint)width, (uint)plane.HorizontalSampling);
            var rows = (int)Jpeg2000Bounds.DivideUp((uint)height, (uint)plane.VerticalSampling);
            total = checked(total + (columns * rows));
            side = Math.Max(side, Math.Max(columns, rows));
        }

        return new(total, side);
    }

    /// <summary>Checks the first three component lattices and bit depths required by T.800 G.2 and G.3.</summary>
    /// <param name="planes">The declared component grids and precisions.</param>
    private static void ValidateTransform(ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(planes.Length, Jpeg2000Header.ColorComponents, nameof(planes));
        ref readonly var first = ref planes[0];
        for (var index = 1; index < Jpeg2000Header.ColorComponents; index++)
        {
            ref readonly var plane = ref planes[index];
            ArgumentOutOfRangeException.ThrowIfNotEqual(plane.HorizontalSampling, first.HorizontalSampling, nameof(planes));
            ArgumentOutOfRangeException.ThrowIfNotEqual(plane.VerticalSampling, first.VerticalSampling, nameof(planes));
            ArgumentOutOfRangeException.ThrowIfNotEqual(plane.Precision.Bits, first.Precision.Bits, nameof(planes));
        }
    }

    /// <summary>Validates the native sample range, origin and buffer bounds signalled by SIZ.</summary>
    /// <param name="sampleCount">The length of the sample span.</param>
    /// <param name="plane">The native component descriptor.</param>
    /// <param name="image">The full image bounds.</param>
    /// <param name="progression">The selected packet progression.</param>
    /// <param name="precisionLimit">The largest precision supported by the input sample type.</param>
    private static void ValidatePlane(int sampleCount, in Jpeg2000ComponentPlane plane, Jpeg2000Bounds image, Jpeg2000Progression progression, int precisionLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plane.Precision.Bits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plane.Precision.Bits, precisionLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plane.HorizontalSampling);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plane.HorizontalSampling, (int)byte.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plane.VerticalSampling);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plane.VerticalSampling, (int)byte.MaxValue);
        if (progression > Jpeg2000Progression.ResolutionLayerComponentPosition)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(BitOperations.IsPow2(plane.HorizontalSampling), false, nameof(plane.HorizontalSampling));
            ArgumentOutOfRangeException.ThrowIfEqual(BitOperations.IsPow2(plane.VerticalSampling), false, nameof(plane.VerticalSampling));
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(plane.Size, image.Sample(plane.HorizontalSampling, plane.VerticalSampling).Size);
        ArgumentOutOfRangeException.ThrowIfNotEqual(plane.Left | plane.Top, 0U, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfNegative(plane.SampleOffset);
        var end = plane.SampleOffset + ((long)plane.Size.Width * plane.Size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, (long)sampleCount, nameof(plane));
    }

    /// <summary>Builds per-component reversible tables or a single normalized irreversible table.</summary>
    /// <param name="output">The table storage.</param>
    /// <param name="planes">The native component descriptors.</param>
    /// <param name="options">The filter and quantizer settings.</param>
    /// <returns>The byte length of one table.</returns>
    private static int WriteQuantization(Span<byte> output, ReadOnlySpan<Jpeg2000ComponentPlane> planes, in Jpeg2000EncodingOptions options)
    {
        var levels = options.DecompositionLevels;
        var step = options.QuantizationStep;
        if (step != 0)
        {
            var steps = options.SubbandQuantizationSteps.Span;
            return steps.IsEmpty ? Jpeg2000EncodeQuantization.Write(output, step, levels) : Jpeg2000EncodeQuantization.WriteSubbandSteps(output, steps);
        }

        var length = Jpeg2000EncodeHeaders.QuantizationFor(levels).Length;
        for (var index = 0; index < planes.Length; index++)
        {
            // The reversible differences add one magnitude bit to the two transformed chroma channels (G-4 and G-5).
            var bits = planes[index].Precision.Bits + (options.ColorTransform && index != 0 && index < Jpeg2000Header.ColorComponents ? 1 : 0);
            Jpeg2000EncodeQuantization.WriteReversible(output.Slice(index * length, length), bits, levels);
        }

        return length;
    }

    /// <summary>Rents the coefficients and transform storage once for all tiles.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The native planes and quantizer tables.</param>
    /// <param name="layout">The tile grid and reusable storage sizes.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="token">Cancels encoding between tiles and packets.</param>
    private static void WriteTiles<T>(scoped Source<T> source, in Layout layout, IBufferWriter<byte> destination, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var scratch = layout.Plan.Levels == 0 ? 0 : layout.Storage.Side;
        var integer = ArrayPool<T>.Shared.Rent(checked(layout.Storage.Coefficients + scratch));
        var packets = default(Jpeg2000EncodeTilePacketsStorage);
        try
        {
            var workspace = new Workspace<T>(
                integer.AsSpan(0, layout.Storage.Coefficients),
                integer.AsSpan(layout.Storage.Coefficients, scratch));
            WriteGrid(source, layout, workspace, ref packets, destination, token);
        }
        finally
        {
            packets.Dispose();
            ArrayPool<T>.Shared.Return(integer);
        }
    }

    /// <summary>Writes each tile's packets in the selected progression.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The native planes and quantizer tables.</param>
    /// <param name="layout">The tile grid and packet layout.</param>
    /// <param name="workspace">The coefficient and filter storage.</param>
    /// <param name="packets">The packet and codeword workspace.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="token">Cancels encoding between tiles and code-blocks.</param>
    [SkipLocalsInit]
    private static void WriteGrid<T>(
        scoped Source<T> source,
        in Layout layout,
        scoped Workspace<T> workspace,
        scoped ref Jpeg2000EncodeTilePacketsStorage packets,
        IBufferWriter<byte> destination,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Span<Jpeg2000EncodeTilePacketsComponentTile> componentStorage = stackalloc Jpeg2000EncodeTilePacketsComponentTile[Jpeg2000Header.MaximumNativeComponents];
        using var componentBuffer = new Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsComponentTile>(componentStorage);
        var components = componentBuffer.Scratch(layout.Plan.Components);
        var pending = source.TileTransforms;
        for (var index = 0; index < layout.Grid.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var tile = layout.Grid.GetTile(index);
            var transformCount = Jpeg2000NonlinearEncoding.CountScope(pending, index);
            var tileTransforms = pending[..transformCount];
            var scope = source.ForwardTransforms ? new Jpeg2000NonlinearEncodingScope(source.Transforms, source.MainTransforms, tileTransforms) : default;

            // TransformTile initializes every active component before packet coding reads the descriptors.
            TransformTile(source, tile, layout, workspace, components, ref scope, token);
            packets.Reset();
            Jpeg2000EncodeTilePackets.PreparePlanar(workspace.Coefficients, components, layout.Plan, source.Quantization, ref packets, token);
            Jpeg2000EncodedPacketOrder.Write(layout.Plan, tile, ref packets, token);
            Jpeg2000EncodeHeaders.WriteTile(destination, index, packets.Output.Items, source.Transforms, tileTransforms, token);
            pending = pending[transformCount..];
        }
    }

    /// <summary>Transforms each component on its own sample lattice (T.800 B.3 and F.4).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The native planes and their quantizer tables.</param>
    /// <param name="tile">The tile's bounds on the full reference grid.</param>
    /// <param name="layout">The transform settings.</param>
    /// <param name="workspace">The coefficient and filter storage.</param>
    /// <param name="components">The destination component tile descriptors.</param>
    /// <param name="scope">The effective forward transforms in component order.</param>
    /// <param name="token">Cancels sample copying and lifting.</param>
    private static void TransformTile<T>(
        scoped Source<T> source,
        Jpeg2000Bounds tile,
        in Layout layout,
        scoped Workspace<T> workspace,
        scoped Span<Jpeg2000EncodeTilePacketsComponentTile> components,
        scoped ref Jpeg2000NonlinearEncodingScope scope,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        var firstIndependent = layout.ColorTransform ? Jpeg2000Header.ColorComponents : 0;
        var offset = layout.ColorTransform ? TransformColor(source, tile, layout, workspace, components[..firstIndependent], ref scope, token) : 0;
        for (var index = firstIndependent; index < components.Length; index++)
        {
            ref readonly var plane = ref source.CodedPlanes[index];
            var marker = source.ForwardTransforms ? scope.Take(index) : default;
            var bounds = tile.Sample(plane.HorizontalSampling, plane.VerticalSampling);
            var length = bounds.Size.Width * bounds.Size.Height;
            var isZero = true;
            if (length != 0)
            {
                var coefficients = workspace.Coefficients.Slice(offset, length);
                PrepareComponent(source, index, bounds, coefficients, marker, token);
                isZero = !coefficients.ContainsAnyExcept(T.Zero);
                if (!isZero)
                {
                    TransformPlane(coefficients, bounds, plane.Precision, layout, source.Quantization, workspace, token);
                }
            }

            components[index] = new(bounds, offset, index * source.QuantizerLength, new(plane.HorizontalSampling, plane.VerticalSampling), isZero);
            offset += length;
        }
    }

    /// <summary>Decorrelates the first three components on their common lattice before wavelet analysis.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The native samples and quantization.</param>
    /// <param name="tile">The reference-grid tile.</param>
    /// <param name="layout">The wavelet and component transform settings.</param>
    /// <param name="workspace">The tile planes and reusable line.</param>
    /// <param name="components">The three staged component descriptors.</param>
    /// <param name="scope">The effective forward transforms in component order.</param>
    /// <param name="token">Cancels sample reads and transforms.</param>
    /// <returns>The number of coefficients reserved for the first three components.</returns>
    private static int TransformColor<T>(
        scoped Source<T> source,
        Jpeg2000Bounds tile,
        in Layout layout,
        scoped Workspace<T> workspace,
        scoped Span<Jpeg2000EncodeTilePacketsComponentTile> components,
        scoped ref Jpeg2000NonlinearEncodingScope scope,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        var plane = source.CodedPlanes[0];
        var spacing = new ImageSize(plane.HorizontalSampling, plane.VerticalSampling);
        var bounds = tile.Sample(spacing.Width, spacing.Height);
        var area = bounds.Size.Width * bounds.Size.Height;
        var length = area * Jpeg2000Header.ColorComponents;
        var samples = workspace.Coefficients[..length];
        for (var index = 0; index < components.Length; index++)
        {
            var marker = source.ForwardTransforms ? scope.Take(index) : default;
            if (area != 0)
            {
                PrepareComponent(source, index, bounds, samples.Slice(index * area, area), marker, token);
            }
        }

        if (area != 0)
        {
            if (layout.Irreversible)
            {
                NormalizeColor(samples, area, plane.Precision.LossyScale, token);
            }
            else
            {
                Jpeg2000ForwardComponents.Reversible(samples, area, token);
            }
        }

        for (var index = 0; index < components.Length; index++)
        {
            var offset = index * area;
            var coefficients = samples.Slice(offset, area);
            var isZero = !coefficients.ContainsAnyExcept(T.Zero);
            if (!isZero)
            {
                TransformDecorrelated(coefficients, bounds, layout, source.Quantization, workspace, token);
            }

            components[index] = new(bounds, offset, index * source.QuantizerLength, spacing, isZero);
        }

        return length;
    }

    /// <summary>Reads one tile component and optionally maps it to the coded precision.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The source raster and codestream layout.</param>
    /// <param name="index">The component to read.</param>
    /// <param name="bounds">Its bounds on the component lattice.</param>
    /// <param name="target">The destination tile plane.</param>
    /// <param name="marker">The effective point transform.</param>
    /// <param name="token">Cancels reading and transforming the samples.</param>
    private static void PrepareComponent<T>(scoped Source<T> source, int index, Jpeg2000Bounds bounds, Span<T> target, scoped Jpeg2000NonlinearityMarker marker, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        ReadComponent(source.Raster, index, bounds, target, token);
        if (source.ForwardTransforms)
        {
            marker.ApplyForward(target, source.Raster.Planes[index].Precision, source.CodedPlanes[index].Precision, token);
        }
    }

    /// <summary>Reads and level shifts one component without deinterleaving the full input.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="raster">The source in packed or planar form.</param>
    /// <param name="index">The component to read.</param>
    /// <param name="bounds">Its bounds on the component lattice.</param>
    /// <param name="target">The destination tile plane.</param>
    /// <param name="token">Cancels between rows.</param>
    private static void ReadComponent<T>(scoped Raster<T> raster, int index, Jpeg2000Bounds bounds, Span<T> target, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        ref readonly var plane = ref raster.Planes[index];
        if (!raster.Packed.IsEmpty)
        {
            var packing = new Jpeg2000PackedSamplesChannel(plane.Size.Width, raster.PackedComponents, index, plane.Precision);
            Jpeg2000PackedSamples.ReadTile(raster.Packed, bounds, packing, target, token);
            return;
        }

        if (typeof(T) == typeof(long))
        {
            ReadWideTile(MemoryMarshal.Cast<T, long>(raster.Samples), plane, bounds, MemoryMarshal.Cast<T, long>(target), token);
            return;
        }

        ReadTile(MemoryMarshal.Cast<T, int>(raster.Samples), plane, bounds, MemoryMarshal.Cast<T, int>(target), token);
    }

    /// <summary>Applies reversible lifting or normalized irreversible lifting and quantization.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="coefficients">The level-shifted samples to transform in place.</param>
    /// <param name="bounds">The tile bounds on this component's lattice.</param>
    /// <param name="precision">The native sample precision.</param>
    /// <param name="layout">The transform settings.</param>
    /// <param name="quantization">The normalized irreversible quantizer table.</param>
    /// <param name="workspace">The coefficient and filter storage.</param>
    /// <param name="token">Cancels between filter lines and quantization chunks.</param>
    private static void TransformPlane<T>(
        Span<T> coefficients,
        Jpeg2000Bounds bounds,
        Jpeg2000SamplePrecision precision,
        in Layout layout,
        ReadOnlySpan<byte> quantization,
        scoped Workspace<T> workspace,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (layout.Irreversible)
        {
            NormalizePlane(coefficients, precision.LossyScale, token);
        }

        TransformDecorrelated(coefficients, bounds, layout, quantization, workspace, token);
    }

    /// <summary>Applies the wavelet and quantization to a centered integer or normalized floating-point plane.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="coefficients">The shared storage for samples and coefficients.</param>
    /// <param name="bounds">The component tile lattice.</param>
    /// <param name="layout">The wavelet and decomposition count.</param>
    /// <param name="quantization">The normalized irreversible quantizer table.</param>
    /// <param name="workspace">The reusable line buffer.</param>
    /// <param name="token">Cancels lifting and quantization.</param>
    private static void TransformDecorrelated<T>(
        Span<T> coefficients,
        Jpeg2000Bounds bounds,
        in Layout layout,
        ReadOnlySpan<byte> quantization,
        scoped Workspace<T> workspace,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (!layout.Irreversible)
        {
            Jpeg2000ForwardLines.Decompose(coefficients, bounds, layout.Plan.Levels, workspace.IntScratch, token);
            return;
        }

        // Both passes read each sample before overwriting it, so normalization and quantization can share storage.
        if (typeof(T) == typeof(long))
        {
            var wide = MemoryMarshal.Cast<T, double>(coefficients);
            Jpeg2000ForwardLines.Decompose(wide, bounds, layout.Plan.Levels, MemoryMarshal.Cast<T, double>(workspace.IntScratch), token);
        }
        else
        {
            Jpeg2000ForwardLines.Decompose(MemoryMarshal.Cast<T, float>(coefficients), bounds, layout.Plan.Levels, workspace.FloatScratch, token);
        }

        if (layout.SubbandSteps)
        {
            Jpeg2000EncodeQuantization.ApplyBands(coefficients, bounds, layout.Plan.Levels, quantization, token);
        }
        else if (typeof(T) == typeof(long))
        {
            Jpeg2000EncodeQuantization.Apply(MemoryMarshal.Cast<T, double>(coefficients), MemoryMarshal.Cast<T, long>(coefficients), quantization, token);
        }
        else
        {
            Jpeg2000EncodeQuantization.Apply(MemoryMarshal.Cast<T, float>(coefficients), MemoryMarshal.Cast<T, int>(coefficients), quantization, token);
        }
    }

    /// <summary>Decorrelates and normalizes three component planes in their working precision.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="samples">The three centered integer planes.</param>
    /// <param name="area">The number of samples in each plane.</param>
    /// <param name="scale">The ratio of native to eight-bit units.</param>
    /// <param name="token">Cancels the component transform.</param>
    private static void NormalizeColor<T>(Span<T> samples, int area, float scale, CancellationToken token)
        where T : unmanaged
    {
        if (typeof(T) == typeof(long))
        {
            Jpeg2000ForwardComponents.Irreversible(MemoryMarshal.Cast<T, long>(samples), area, 1D / scale, token);
        }
        else
        {
            Jpeg2000ForwardComponents.Irreversible(MemoryMarshal.Cast<T, int>(samples), area, 1F / scale, token);
        }
    }

    /// <summary>Converts centered integer samples to the corresponding floating-point representation in place.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="samples">The centered integer component plane.</param>
    /// <param name="scale">The ratio of native to eight-bit units.</param>
    /// <param name="token">Cancels between chunks of wide samples.</param>
    private static void NormalizePlane<T>(Span<T> samples, float scale, CancellationToken token)
        where T : unmanaged
    {
        if (typeof(T) != typeof(long))
        {
            Normalize(MemoryMarshal.Cast<T, int>(samples), MemoryMarshal.Cast<T, float>(samples), 1F / scale);
            return;
        }

        const int CancellationMask = 0xFFF;
        var native = MemoryMarshal.Cast<T, long>(samples);
        var floating = MemoryMarshal.Cast<T, double>(samples);
        var multiplier = 1D / scale;
        for (var index = 0; index < native.Length; index++)
        {
            if ((index & CancellationMask) == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            floating[index] = native[index] * multiplier;
        }
    }

    /// <summary>Copies complete rows and subtracts the unsigned midpoint (T.800 G.1).</summary>
    /// <param name="samples">The source image planes.</param>
    /// <param name="plane">The component to read.</param>
    /// <param name="bounds">The tile bounds within the component.</param>
    /// <param name="target">The tightly packed level-shifted tile.</param>
    /// <param name="token">Cancels between rows.</param>
    private static void ReadTile(ReadOnlySpan<int> samples, in Jpeg2000ComponentPlane plane, Jpeg2000Bounds bounds, Span<int> target, CancellationToken token)
    {
        var (width, height) = bounds.Size;
        var stride = plane.Size.Width;
        var offset = plane.SampleOffset + ((int)bounds.Top * stride) + (int)bounds.Left;
        var precision = plane.Precision;
        var minimum = precision.Signed ? -precision.Midpoint : 0;
        var shift = precision.Signed ? 0 : precision.Midpoint;
        for (var row = 0; row < height; row++)
        {
            token.ThrowIfCancellationRequested();
            ShiftRow(samples.Slice(offset, width), target.Slice(row * width, width), new(minimum, shift, (uint)precision.Maximum));
            offset += stride;
        }
    }

    /// <summary>DC-shifts and copies high-precision rows into the tile buffer.</summary>
    /// <param name="samples">The original native samples.</param>
    /// <param name="plane">The component descriptor.</param>
    /// <param name="bounds">The tile bounds within the component.</param>
    /// <param name="target">The tightly packed level-shifted tile.</param>
    /// <param name="token">Cancels between rows.</param>
    private static void ReadWideTile(ReadOnlySpan<long> samples, in Jpeg2000ComponentPlane plane, Jpeg2000Bounds bounds, Span<long> target, CancellationToken token)
    {
        var (width, height) = bounds.Size;
        var stride = plane.Size.Width;
        var offset = plane.SampleOffset + ((int)bounds.Top * stride) + (int)bounds.Left;
        var midpoint = 1L << (plane.Precision.Bits - 1);
        var minimum = plane.Precision.Signed ? -midpoint : 0;
        var shift = plane.Precision.Signed ? 0 : midpoint;
        var range = (1UL << plane.Precision.Bits) - 1;
        for (var row = 0; row < height; row++)
        {
            token.ThrowIfCancellationRequested();
            var source = samples.Slice(offset, width);
            var output = target.Slice(row * width, width);
            for (var column = 0; column < width; column++)
            {
                var value = source[column];
                ArgumentOutOfRangeException.ThrowIfGreaterThan(unchecked((ulong)(value - minimum)), range, nameof(samples));
                output[column] = value - shift;
            }

            offset += stride;
        }
    }

    /// <summary>Checks each native sample and applies its average shift.</summary>
    /// <param name="source">The row's native sample values.</param>
    /// <param name="target">The level-shifted row.</param>
    /// <param name="range">The inclusive valid range and average shift.</param>
    private static void ShiftRow(ReadOnlySpan<int> source, Span<int> target, SampleRange range)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var minimum = Vector128.Create(range.Minimum);
            var shift = Vector128.Create(range.Shift);
            var maximum = Vector128.Create(range.Span);
            for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                var values = Vector128.LoadUnsafe(in source[index]);
                ArgumentOutOfRangeException.ThrowIfEqual(Vector128.GreaterThanAny((values - minimum).AsUInt32(), maximum), true, "samples");
                (values - shift).StoreUnsafe(ref target[index]);
            }
        }

        for (; index < source.Length; index++)
        {
            var value = source[index];
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)(value - range.Minimum), range.Span, "samples");
            target[index] = value - range.Shift;
        }
    }

    /// <summary>Converts to eight-bit units so a step has the same relative strength for every precision.</summary>
    /// <param name="source">The level-shifted native samples.</param>
    /// <param name="target">The normalized floating-point samples.</param>
    /// <param name="scale">The ratio of eight-bit to native sample units.</param>
    private static void Normalize(ReadOnlySpan<int> source, Span<float> target, float scale)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var factors = Vector128.Create(scale);
            for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                (Vector128.ConvertToSingle(Vector128.LoadUnsafe(in source[index])) * factors).StoreUnsafe(ref target[index]);
            }
        }

        for (; index < source.Length; index++)
        {
            target[index] = source[index] * scale;
        }
    }

    /// <summary>The upper bounds for working coefficients and filter scratch.</summary>
    /// <param name="Coefficients">The total coefficient count across all planes of a tile.</param>
    /// <param name="Side">The longest filter line.</param>
    private readonly record struct StorageSize(int Coefficients, int Side);

    /// <summary>The common packet layout and bounded tile workspace sizes.</summary>
    /// <param name="Grid">The reference-grid tile partition.</param>
    /// <param name="Plan">The packet layout.</param>
    /// <param name="Storage">The largest workspace sizes.</param>
    /// <param name="Irreversible">Whether to use floating-point analysis and quantization.</param>
    /// <param name="ColorTransform">Whether to decorrelate components zero through two.</param>
    /// <param name="SubbandSteps">Whether the irreversible quantization step can differ per band.</param>
    private readonly record struct Layout(Jpeg2000TileGrid Grid, Jpeg2000EncodeTilePacketsPlan Plan, StorageSize Storage, bool Irreversible, bool ColorTransform, bool SubbandSteps);

    /// <summary>The inclusive range and average shift for a native plane.</summary>
    /// <param name="Minimum">The smallest allowed sample.</param>
    /// <param name="Shift">The value to subtract from a valid sample.</param>
    /// <param name="Span">The difference from minimum to maximum.</param>
    private readonly record struct SampleRange(int Minimum, int Shift, uint Span);

    /// <summary>Holds the source and coded component ranges of the same lattice.</summary>
    /// <param name="source">The source plane descriptors.</param>
    /// <param name="coded">The plane descriptors used in SIZ.</param>
    private readonly ref struct ComponentLayout(ReadOnlySpan<Jpeg2000ComponentPlane> source, ReadOnlySpan<Jpeg2000ComponentPlane> coded)
    {
        /// <summary>Gets the source plane descriptors.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Source { get; } = source;

        /// <summary>Gets the plane descriptors used in SIZ.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Coded { get; } = coded;
    }

    /// <summary>The native raster and its plane geometry.</summary>
    /// <typeparam name="T">The signed storage type for native samples.</typeparam>
    /// <param name="samples">The native sample buffer.</param>
    /// <param name="packed">The interleaved byte or word buffer, when present.</param>
    /// <param name="planes">The component descriptors.</param>
    /// <param name="packedComponents">The source pixel stride in samples, or zero for planar input.</param>
    private readonly ref struct Raster<T>(ReadOnlySpan<T> samples, ReadOnlySpan<byte> packed, ReadOnlySpan<Jpeg2000ComponentPlane> planes, int packedComponents)
        where T : unmanaged
    {
        /// <summary>Gets the planar integer sample buffer.</summary>
        internal ReadOnlySpan<T> Samples { get; } = samples;

        /// <summary>Gets the interleaved byte or word samples when using packed input.</summary>
        internal ReadOnlySpan<byte> Packed { get; } = packed;

        /// <summary>Gets the native component descriptors.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;

        /// <summary>Gets the physical number of interleaved samples in a source pixel.</summary>
        internal int PackedComponents { get; } = packedComponents;
    }

    /// <summary>The source raster and its consecutive quantizer tables.</summary>
    /// <typeparam name="T">The signed storage type for native samples.</typeparam>
    /// <param name="raster">The samples and component descriptors.</param>
    /// <param name="codedPlanes">The plane descriptors used in SIZ.</param>
    /// <param name="quantization">The packed quantization tables.</param>
    /// <param name="quantizerLength">The distance between tables, or zero for a shared table.</param>
    private readonly ref struct Source<T>(Raster<T> raster, ReadOnlySpan<Jpeg2000ComponentPlane> codedPlanes, ReadOnlySpan<byte> quantization, int quantizerLength)
        where T : unmanaged
    {
        /// <summary>Gets the native raster layout and samples.</summary>
        internal Raster<T> Raster { get; } = raster;

        /// <summary>Gets the coded component descriptors used for wavelet analysis.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> CodedPlanes { get; } = codedPlanes;

        /// <summary>Gets the packed quantization tables.</summary>
        internal ReadOnlySpan<byte> Quantization { get; } = quantization;

        /// <summary>Gets the distance between tables, or zero for a shared table.</summary>
        internal int QuantizerLength { get; } = quantizerLength;

        /// <summary>Gets the transform payloads supplied by the caller.</summary>
        internal ReadOnlySpan<Jpeg2000NonlinearTransformSegment> Transforms { get; init; }

        /// <summary>Gets the ordered transform keys for the main header.</summary>
        internal ReadOnlySpan<ulong> MainTransforms { get; init; }

        /// <summary>Gets the ordered keys for all tile header transforms.</summary>
        internal ReadOnlySpan<ulong> TileTransforms { get; init; }

        /// <summary>Gets whether to transform the original pixels into the SIZ range.</summary>
        internal bool ForwardTransforms { get; init; }
    }

    /// <summary>Holds the reused tile coefficient planes and analysis filter storage.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="coefficients">The packed quantized component planes.</param>
    /// <param name="integerScratch">The filter line, shared by the reversible and irreversible paths.</param>
    private readonly ref struct Workspace<T>(Span<T> coefficients, Span<T> integerScratch)
        where T : unmanaged
    {
        /// <summary>Gets the packed quantized component planes.</summary>
        internal Span<T> Coefficients { get; } = coefficients;

        /// <summary>Gets the reversible filter line.</summary>
        internal Span<T> IntScratch { get; } = integerScratch;

        /// <summary>Gets the irreversible filter line.</summary>
        internal Span<float> FloatScratch => MemoryMarshal.Cast<T, float>(IntScratch);
    }
}
