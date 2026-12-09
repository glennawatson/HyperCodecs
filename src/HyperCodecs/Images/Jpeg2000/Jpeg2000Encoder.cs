// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes JPEG 2000 Part 1 codestreams and JP2 files.</summary>
public static class Jpeg2000Encoder
{
    /// <summary>The nominal width and height of a tile and its code-blocks.</summary>
    internal const int TileSide = 64;

    /// <summary>Bounds one coefficient's MQ bytes including stuffing, cleanup runs and sign coding.</summary>
    private const int MaximumBytesPerCoefficient = (Jpeg2000SamplePrecision.ByteBits + 4) * 3;

    /// <summary>Bounds a segment's extra dummy and termination bytes.</summary>
    private const int SegmentOverhead = 3;

    /// <summary>Gets the largest number of wavelet decompositions supported by the writer.</summary>
    public static int MaximumDecompositionLevels => Jpeg2000Header.MaximumDecodedLevels;

    /// <summary>Writes a raw JPEG 2000 codestream from one to 32 native component planes.</summary>
    /// <param name="samples">The original integer samples. Each plane is tightly packed in row order at its sample offset.</param>
    /// <param name="size">The zero-origin reference-grid dimensions before subsampling.</param>
    /// <param name="planes">The zero-origin, unreduced plane descriptors, with signed or unsigned precision from one to 24 bits.</param>
    /// <param name="options">The tile and coding options. A lossy quantizer step is expressed in eight-bit sample units.</param>
    /// <param name="destination">The writer that receives the codestream.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete codestream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePlanarCodestream(
        ReadOnlySpan<int> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.Encode(samples, size, planes, options, null, destination, cancellationToken);

    /// <summary>Writes native component planes into a JPEG 2000 Part 1 JP2 file.</summary>
    /// <param name="samples">The native integer samples, with each plane tightly packed at its sample offset.</param>
    /// <param name="size">The zero-origin reference-grid dimensions before subsampling.</param>
    /// <param name="planes">The unreduced plane descriptors, with precision from one to 24 bits.</param>
    /// <param name="options">The transform, packet and tile layout.</param>
    /// <param name="file">The Part 1 colour declaration and optional final opacity plane.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePlanarJp2(
        ReadOnlySpan<int> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        in Jpeg2000FileOptions file,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.Encode(samples, size, planes, options, new Jpeg2000FileHeaderWrapper(file, false), destination, cancellationToken);

    /// <summary>Writes a single-codestream JPX file, with support for CMYK and general ICC profiles.</summary>
    /// <param name="samples">The native integer samples, with each plane tightly packed at its sample offset.</param>
    /// <param name="size">The zero-origin reference-grid dimensions before subsampling.</param>
    /// <param name="planes">The unreduced plane descriptors, with precision from one to 24 bits.</param>
    /// <param name="options">The Part 1 transform, packet and tile layout.</param>
    /// <param name="file">The Part 2 colour declaration and optional final opacity plane.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePlanarJpx(
        ReadOnlySpan<int> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        in Jpeg2000FileOptions file,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.Encode(samples, size, planes, options, new Jpeg2000FileHeaderWrapper(file, true), destination, cancellationToken);

    /// <summary>Writes a JPEG 2000 codestream from native component samples through 38 bits.</summary>
    /// <param name="samples">The original samples, with each plane tightly packed at its sample offset.</param>
    /// <param name="size">The zero-origin reference-grid dimensions before subsampling.</param>
    /// <param name="planes">The unreduced component layouts and sample precisions.</param>
    /// <param name="options">The tile and coding options. A lossy step is expressed in eight-bit units.</param>
    /// <param name="destination">Receives the codestream. A failure can leave incomplete output.</param>
    /// <param name="cancellationToken">Cancels sample reads, lifting and packet coding.</param>
    /// <exception cref="ArgumentOutOfRangeException">A sample or transformed coefficient exceeds its available range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeWidePlanarCodestream(
        ReadOnlySpan<long> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.Encode(samples, size, planes, options, null, destination, cancellationToken);

    /// <summary>Writes a JP2 file from native component samples through 38 bits.</summary>
    /// <param name="samples">The original samples, with each plane tightly packed at its sample offset.</param>
    /// <param name="size">The zero-origin reference-grid dimensions before subsampling.</param>
    /// <param name="planes">The unreduced component layouts and sample precisions.</param>
    /// <param name="options">The tile and coding options. A lossy step is expressed in eight-bit units.</param>
    /// <param name="file">The Part 1 colour declaration and optional final opacity plane.</param>
    /// <param name="destination">Receives the file. A failure can leave incomplete output.</param>
    /// <param name="cancellationToken">Cancels sample reads, lifting and packet coding.</param>
    /// <exception cref="ArgumentOutOfRangeException">A sample or transformed coefficient exceeds its available range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeWidePlanarJp2(
        ReadOnlySpan<long> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        in Jpeg2000FileOptions file,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.Encode(samples, size, planes, options, new Jpeg2000FileHeaderWrapper(file, false), destination, cancellationToken);

    /// <summary>Writes a single-codestream JPX file from native component samples through 38 bits.</summary>
    /// <param name="samples">The original samples, with each plane tightly packed at its sample offset.</param>
    /// <param name="size">The zero-origin reference-grid dimensions before subsampling.</param>
    /// <param name="planes">The unreduced component layouts and sample precisions.</param>
    /// <param name="options">The tile and coding options. A lossy step is expressed in eight-bit units.</param>
    /// <param name="file">The Part 2 colour declaration and optional final opacity plane.</param>
    /// <param name="destination">Receives the file. A failure can leave incomplete output.</param>
    /// <param name="cancellationToken">Cancels sample reads, lifting and packet coding.</param>
    /// <exception cref="ArgumentOutOfRangeException">A sample or transformed coefficient exceeds its available range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeWidePlanarJpx(
        ReadOnlySpan<long> samples,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000EncodingOptions options,
        in Jpeg2000FileOptions file,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.Encode(samples, size, planes, options, new Jpeg2000FileHeaderWrapper(file, true), destination, cancellationToken);

    /// <summary>Writes interleaved unsigned native samples as a raw JPEG 2000 Part 1 codestream.</summary>
    /// <param name="samples">Unpadded rows in pixel order. Each sample occupies the fewest whole bytes that fit its precision, most significant byte first.</param>
    /// <param name="layout">The image dimensions, channel count and common unsigned precision.</param>
    /// <param name="options">The transform, packet and tile layout.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete codestream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePackedCodestream(
        ReadOnlySpan<byte> samples,
        in Jpeg2000PackedLayout layout,
        in Jpeg2000EncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.EncodePacked(samples, layout, options, null, destination, cancellationToken);

    /// <summary>Writes interleaved unsigned native samples as a JPEG 2000 Part 1 JP2 file.</summary>
    /// <param name="samples">Unpadded rows in pixel order. Each unsigned sample occupies the fewest whole bytes that fit its precision, most significant byte first.</param>
    /// <param name="layout">The image dimensions, channel count and common unsigned precision.</param>
    /// <param name="options">The transform, packet and tile layout.</param>
    /// <param name="file">The Part 1 colour declaration and optional final opacity channel.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePackedJp2(
        ReadOnlySpan<byte> samples,
        in Jpeg2000PackedLayout layout,
        in Jpeg2000EncodingOptions options,
        in Jpeg2000FileOptions file,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.EncodePacked(samples, layout, options, new(file, false), destination, cancellationToken);

    /// <summary>Writes interleaved unsigned native samples as a single-codestream JPX file.</summary>
    /// <param name="samples">Unpadded rows in pixel order. Each unsigned sample occupies the fewest whole bytes that fit its precision, most significant byte first.</param>
    /// <param name="layout">The image dimensions, channel count and common unsigned precision.</param>
    /// <param name="options">The Part 1 transform, packet and tile layout.</param>
    /// <param name="file">The Part 2 colour declaration, optional ICC profile and opacity channel.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePackedJpx(
        ReadOnlySpan<byte> samples,
        in Jpeg2000PackedLayout layout,
        in Jpeg2000EncodingOptions options,
        in Jpeg2000FileOptions file,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        Jpeg2000PlanarEncoder.EncodePacked(samples, layout, options, new(file, true), destination, cancellationToken);

    /// <summary>Writes an RGB J2K codestream. Raw codestreams do not carry a JP2 alpha association.</summary>
    /// <param name="pixels">The packed straight-alpha RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete codestream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeCodestream(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCodestream(pixels, size, 0, destination, cancellationToken);

    /// <summary>Writes RGB to a lossless multiresolution J2K codestream, omitting alpha.</summary>
    /// <param name="pixels">The tightly packed straight-alpha RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="decompositionLevels">The number of dyadic decompositions, from zero through 32.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete codestream.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, source size, tile count or decomposition level is unsupported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeCodestream(ReadOnlySpan<byte> pixels, ImageSize size, int decompositionLevels, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, new(decompositionLevels, false), cancellationToken);

    /// <summary>Writes RGB to a Part 1 codestream with the requested transform and packet layout.</summary>
    /// <param name="pixels">The tightly packed straight-alpha RGBA8 source; alpha is not encoded.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The transform, tile partition, precinct partition and quality layers.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete codestream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeCodestream(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        in Jpeg2000EncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) => EncodeConfigured(pixels, size, in options, false, destination, cancellationToken);

    /// <summary>Writes an sRGB JP2 image with a straight opacity channel.</summary>
    /// <param name="pixels">The packed straight-alpha RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer for one standalone JP2 file.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJp2(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeJp2(pixels, size, 0, destination, cancellationToken);

    /// <summary>Writes a lossless multiresolution sRGB JP2 image with straight alpha.</summary>
    /// <param name="pixels">The tightly packed straight-alpha RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="decompositionLevels">The number of dyadic decompositions, from zero through 32.</param>
    /// <param name="destination">The writer for one standalone JP2 file.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, source size, tile count or decomposition level is unsupported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJp2(ReadOnlySpan<byte> pixels, ImageSize size, int decompositionLevels, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, new(decompositionLevels, true), cancellationToken);

    /// <summary>Writes an sRGB JP2 file with straight alpha and the requested transform and packet layout.</summary>
    /// <param name="pixels">The tightly packed straight-alpha RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The transform, tile partition, precinct partition and quality layers.</param>
    /// <param name="destination">The standalone JP2 writer.</param>
    /// <param name="cancellationToken">Cancels encoding; the output can contain an incomplete file.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJp2(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        in Jpeg2000EncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) => EncodeConfigured(pixels, size, in options, true, destination, cancellationToken);

    /// <summary>Selects the exact default layout or the configurable packet writer.</summary>
    /// <param name="pixels">The tightly packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The requested transform and packet layout.</param>
    /// <param name="jp2">Whether to emit JP2 boxes and alpha.</param>
    /// <param name="destination">The encoded output writer.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void EncodeConfigured(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        in Jpeg2000EncodingOptions options,
        bool jp2,
        IBufferWriter<byte> destination,
        CancellationToken token)
    {
        if (options.ColorTransform || !options.SubbandQuantizationSteps.IsEmpty || !options.NonlinearTransforms.IsEmpty || !options.NonlinearCodedPrecisions.IsEmpty)
        {
            Jpeg2000PlanarEncoder.EncodeRedGreenBlueAlpha(pixels, size, options, jp2, destination, token);
            return;
        }

        if (options == (Jpeg2000EncodingOptions.Default with { DecompositionLevels = options.DecompositionLevels }))
        {
            Encode(pixels, size, destination, new(options.DecompositionLevels, jp2), token);
            return;
        }

        Jpeg2000ConfiguredEncoder.Encode(pixels, size, options, jp2, destination, token);
    }

    /// <summary>Validates the image, frames the codestream, and emits one tile at a time.</summary>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The encoded output writer.</param>
    /// <param name="options">The decomposition levels and file framing.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, Options options, CancellationToken token)
    {
        if ((uint)options.Levels > (uint)Jpeg2000Header.MaximumLevels)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)options.Levels, (uint)MaximumDecompositionLevels, "decompositionLevels");
            Jpeg2000ConfiguredEncoder.Encode(pixels, size, Jpeg2000EncodingOptions.Default with { DecompositionLevels = options.Levels }, options.Jp2, destination, token);
            return;
        }

        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        token.ThrowIfCancellationRequested();

        var columns = ((size.Width - 1) / TileSide) + 1;
        var rows = ((size.Height - 1) / TileSide) + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)columns * rows, (long)ushort.MaxValue, nameof(size));
        var components = options.Jp2 ? ImageSize.PixelBytes : Jpeg2000Header.ColorComponents;
        if (options.Jp2)
        {
            Jpeg2000EncodeHeaders.WriteJp2(destination, size);
        }

        Jpeg2000EncodeHeaders.WriteMain(destination, size, components, options.Levels);
        WriteTiles(pixels, size, destination, new(columns, rows, components, options.Levels), token);
        destination.Write(Jpeg2000EncodeHeaders.EndMarker);
    }

    /// <summary>Reuses a pooled tile-part buffer because SOT carries the tile-part byte count.</summary>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="grid">The tile grid and component count.</param>
    /// <param name="token">Cancels between tiles and packets.</param>
    private static void WriteTiles(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, Grid grid, CancellationToken token)
    {
        var largestArea = Math.Min(TileSide, size.Width) * Math.Min(TileSide, size.Height);
        var components = grid.Components;
        var overhead = ((grid.Levels + 1) * Jpeg2000EncodePacket.MaximumHeaderBytes) + ((1 + (grid.Levels * Jpeg2000Subbands.DetailBands)) * SegmentOverhead);
        var scratch = ArrayPool<byte>.Shared.Rent(components * ((largestArea * MaximumBytesPerCoefficient) + overhead));
        short[]? planes = null;
        try
        {
            if (grid.Levels != 0)
            {
                planes = ArrayPool<short>.Shared.Rent(largestArea * components);
            }

            WriteTiles(pixels, size, destination, grid, scratch, planes, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
            if (planes is not null)
            {
                ArrayPool<short>.Shared.Return(planes);
            }
        }
    }

    /// <summary>Visits tiles in raster order using the same staging and transform buffers.</summary>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="grid">The tile and packet counts.</param>
    /// <param name="scratch">The staged tile payload.</param>
    /// <param name="planes">The reusable plane workspace, empty without a transform.</param>
    /// <param name="token">Cancels between tiles and packets.</param>
    private static void WriteTiles(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        Grid grid,
        Span<byte> scratch,
        Span<short> planes,
        CancellationToken token)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < grid.Rows; row++)
        {
            var top = row * TileSide;
            var height = Math.Min(TileSide, size.Height - top);
            for (var column = 0; column < grid.Columns; column++)
            {
                token.ThrowIfCancellationRequested();
                var left = column * TileSide;
                var tile = new Jpeg2000EncoderTile(Math.Min(TileSide, size.Width - left), height, stride);
                var start = (top * stride) + (left * ImageSize.PixelBytes);
                var count = grid.Levels == 0
                    ? WritePackets(pixels[start..], tile, grid.Components, scratch, token)
                    : Jpeg2000EncodeResolutions.Write(pixels[start..], tile, grid.Components, grid.Levels, planes, scratch, token);
                Jpeg2000EncodeHeaders.WriteTile(destination, (row * grid.Columns) + column, scratch[..count]);
            }
        }
    }

    /// <summary>Writes the component packets for the sole layer and resolution in LRCP order.</summary>
    /// <param name="pixels">The source beginning at this tile's upper-left pixel.</param>
    /// <param name="tile">The dimensions and source stride.</param>
    /// <param name="components">The number of components in the tile.</param>
    /// <param name="destination">The pooled packet buffer.</param>
    /// <param name="token">Cancels coefficient extraction and coding.</param>
    /// <returns>The number of written bytes.</returns>
    private static int WritePackets(ReadOnlySpan<byte> pixels, Jpeg2000EncoderTile tile, int components, Span<byte> destination, CancellationToken token)
    {
        var packetLimit = PacketLimit(tile.Width * tile.Height);
        var offset = 0;
        for (var component = 0; component < components; component++)
        {
            offset += Jpeg2000EncodeBlock.Write(pixels, component, tile, destination.Slice(offset, packetLimit), token);
        }

        return offset;
    }

    /// <summary>Bounds one packet's scratch bytes from its active coefficient count.</summary>
    /// <param name="area">The nonpadded block area.</param>
    /// <returns>The scratch byte limit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PacketLimit(int area) => (area * MaximumBytesPerCoefficient) + Jpeg2000EncodePacket.MaximumHeaderBytes + SegmentOverhead;

    /// <summary>Describes the regular tile grid and source component count.</summary>
    /// <param name="Columns">The number of tile columns.</param>
    /// <param name="Rows">The number of tile rows.</param>
    /// <param name="Components">The source component count.</param>
    /// <param name="Levels">The number of wavelet decompositions.</param>
    private readonly record struct Grid(int Columns, int Rows, int Components, int Levels);

    /// <summary>The encoding parameters common to all tiles in a stream.</summary>
    /// <param name="Levels">The number of reversible wavelet decompositions.</param>
    /// <param name="Jp2">Whether to emit JP2 boxes and preserve opacity.</param>
    private readonly record struct Options(int Levels, bool Jp2);
}
