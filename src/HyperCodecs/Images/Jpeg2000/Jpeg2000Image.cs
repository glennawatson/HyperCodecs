// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes tiled JPEG 2000 Part 1 codestreams and JP2 files.</summary>
internal static class Jpeg2000Image
{
    /// <summary>Gets the Annex A SOC and SIZ markers at the start of a codestream.</summary>
    internal static ReadOnlySpan<byte> CodestreamSignature => [0xFF, 0x4F, 0xFF, 0x51];

    /// <summary>Gets the Annex I JP2 signature box.</summary>
    internal static ReadOnlySpan<byte> Jp2Signature => [0, 0, 0, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    /// <summary>Recognizes a JP2 file or raw codestream by its signature.</summary>
    /// <param name="source">The input bytes.</param>
    /// <returns>Whether the source starts with a JPEG 2000 signature.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith(CodestreamSignature) || source.StartsWith(Jp2Signature);

    /// <summary>Reads the packed image dimensions from SIZ and any JPX layer registration.</summary>
    /// <param name="source">The input bytes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var file = Jp2Boxes.ReadImageBoxes(source, retainHeaders: true, cancellationToken);
        var layout = ReadLayout(source, in file, cancellationToken);
        return GetOutputSize(in file, layout.Size, cancellationToken);
    }

    /// <summary>Decodes a grayscale or RGB image into packed RGBA8.</summary>
    /// <param name="source">The encoded JPEG 2000 image.</param>
    /// <param name="destination">The caller-owned output.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The image dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot fit the image.</exception>
    /// <exception cref="InvalidDataException">The codestream component count contradicts the JP2 color declaration.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var file = Jp2Boxes.ReadImageBoxes(source.Span, retainHeaders: true, cancellationToken);
        var layout = ReadLayout(source.Span, in file, cancellationToken);
        var size = GetOutputSize(in file, layout.Size, cancellationToken);
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        var raster = destination[..length];
        if (file.Fragments.ByteCount != 0)
        {
            DecodeScattered(source.Span, file, layout, raster, cancellationToken);
        }
        else if (file.IsJpx)
        {
            DecodeJpxFile(in file, layout, raster, cancellationToken);
        }
        else
        {
            DecodeJp2(in file, layout, raster, cancellationToken);
        }

        return size;
    }

    /// <summary>Reconstructs component planes without palette, ICC or alpha interpretation.</summary>
    /// <param name="codestream">The raw Part 1 codestream.</param>
    /// <param name="layout">The validated image bounds and component count.</param>
    /// <param name="output">The caller's component planes and the requested reduction.</param>
    /// <param name="token">Cancels decoding and planar output.</param>
    internal static void DecodeComponents(ReadOnlySpan<byte> codestream, in Jpeg2000HeaderLayout layout, scoped Jpeg2000TileOutput output, CancellationToken token)
    {
        using var componentTables = new Jpeg2000ComponentTables(layout.Components);
        var main = Jpeg2000Header.ReadMainHeader(codestream, layout, validatedPrecision: true, componentTables, token);
        DecodeTiles(codestream, new(layout, main, default, default) { ComponentTables = componentTables }, output, token);
    }

    /// <summary>Reads the raw SIZ geometry even when the marker crosses a fragment boundary.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="file">The codestream location or fragment list.</param>
    /// <param name="token">Cancels reading the codestream prefix.</param>
    /// <returns>The native image layout.</returns>
    private static Jpeg2000HeaderLayout ReadLayout(ReadOnlySpan<byte> source, scoped in Jpeg2000FileBoxes file, CancellationToken token) =>
        file.Fragments.ByteCount == 0 ? Jpeg2000Header.ReadSize(file.Codestream) : Jpeg2000Fragments.ReadImageLayout(source, file.Fragments, token);

    /// <summary>Uses the presentation grid for a registered JPX layer and the native dimensions otherwise.</summary>
    /// <param name="file">The original file and its layer metadata.</param>
    /// <param name="nativeSize">The dimensions from SIZ.</param>
    /// <param name="token">Cancels resolving a layer registration.</param>
    /// <returns>The dimensions of the RGBA raster.</returns>
    private static ImageSize GetOutputSize(scoped in Jpeg2000FileBoxes file, ImageSize nativeSize, CancellationToken token) =>
        Jpeg2000LayerRegistrationBox.ReadFromHeader(in file, token) is { IsIdentity: false } layer
            ? Jpeg2000PresentationGrid.GetLayerSize(nativeSize, layer, 1)
            : nativeSize;

    /// <summary>Assembles scattered JPX data only while the packed decoder needs the raw codestream.</summary>
    /// <param name="source">The original JPX file containing the fragment ranges.</param>
    /// <param name="file">The JPX presentation boxes and validated fragment list.</param>
    /// <param name="layout">The native layout read from the assembled size marker.</param>
    /// <param name="raster">The exact output sized on the presentation grid.</param>
    /// <param name="token">Cancels assembly and decoding.</param>
    private static void DecodeScattered(ReadOnlySpan<byte> source, Jpeg2000FileBoxes file, in Jpeg2000HeaderLayout layout, Span<byte> raster, CancellationToken token)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(file.Fragments.ByteCount);
        try
        {
            file = file with { Codestream = Jpeg2000Fragments.Copy(source, file.Fragments, buffer, token) };
            DecodeJpxFile(in file, layout, raster, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Resolves any scattered presentation boxes before rendering the JPX layer.</summary>
    /// <param name="file">The assembled codestream and original wrapper.</param>
    /// <param name="layout">The validated source dimensions and component count.</param>
    /// <param name="raster">The exact packed destination.</param>
    /// <param name="token">Cancels discovery, assembly and decoding.</param>
    private static void DecodeJpxFile(scoped in Jpeg2000FileBoxes file, in Jpeg2000HeaderLayout layout, Span<byte> raster, CancellationToken token)
    {
        var bytes = Jpeg2000MetadataReader.GetPresentationScratchByteCount(in file, token);
        if (bytes == 0)
        {
            DecodeJpx(Jpeg2000MetadataReader.ReadPresentation(in file, token), layout, raster, token);
            return;
        }

        var scratch = ArrayPool<byte>.Shared.Rent(bytes);
        try
        {
            DecodeJpx(Jpeg2000MetadataReader.ReadPresentation(in file, scratch.AsSpan(0, bytes), token), layout, raster, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>Decodes the selected JP2, JPH or bare codestream into packed bytes.</summary>
    /// <param name="file">The borrowed codestream and optional colour header.</param>
    /// <param name="layout">The validated image size and precision.</param>
    /// <param name="raster">The exact output raster.</param>
    /// <param name="token">Cancels decoding and conversion.</param>
    private static void DecodeJp2(scoped in Jpeg2000FileBoxes file, in Jpeg2000HeaderLayout layout, Span<byte> raster, CancellationToken token)
    {
        var channels = Jp2Boxes.ReadRasterChannels(in file, token, out var palette, out var profile);
        var codestream = file.Codestream;
        if (!layout.IsFullPrecision || layout.HasNonlinearity || layout.HasDecorrelation || channels.ColorSpace == Jpeg2000ColorSpace.Sycc)
        {
            var metadata = Jpeg2000MetadataReader.ReadPresentation(in file, token);
            channels = ResolveChannels(channels, metadata.Components);
            Jpeg2000NativeRaster.Decode(metadata, new(channels, profile, raster), Jpeg2000Header.NeedsWideSamples(codestream, layout, token), token);
            return;
        }

        DecodePacked(codestream, layout, ResolveChannels(channels, layout.Components), palette, profile, raster, token);
    }

    /// <summary>Decodes the selected JPX presentation without narrowing the input to an ICC profile.</summary>
    /// <param name="metadata">The codestream and resolved layer metadata.</param>
    /// <param name="layout">The validated image bounds and sampling.</param>
    /// <param name="raster">The exact RGBA destination.</param>
    /// <param name="token">Cancels reading the image or converting its colour.</param>
    private static void DecodeJpx(Jpeg2000FileMetadata metadata, in Jpeg2000HeaderLayout layout, Span<byte> raster, CancellationToken token)
    {
        var specification = Jpeg2000JpxColor.Select(metadata.GetColorSpecifications(token), token, out var matrix, out var lookup);
        var space = (Jpeg2000ColorSpace)specification.EnumeratedColorSpace;
        var colors = Math.Max(matrix.ChannelCount, lookup.ChannelCount);
        if (colors == 0)
        {
            colors = space == Jpeg2000ColorSpace.Grayscale ? 1 : Jpeg2000Header.ColorComponents;
        }

        Span<byte> storage = stackalloc byte[IccLookupColorLookupTable.MaximumChannels];
        var deviceChannels = storage[..colors];
        var channels = ResolveChannels(Jpeg2000JpxColor.Read(in metadata, space, deviceChannels, token), metadata.Components);
        var codestream = metadata.Codestream;
        if (space is Jpeg2000ColorSpace.Srgb or Jpeg2000ColorSpace.Grayscale && CanDecodeDirectJpx(in metadata, layout, token))
        {
            DecodePacked(codestream, layout, channels, metadata.Palette, default, raster, token);
            return;
        }

        var output = new Jpeg2000NativeRasterOutput(channels, matrix, raster)
        {
            Lab = new(channels.Red, channels.Green, channels.Blue, specification.CieLabParameters),
            Lookup = lookup,
            DeviceChannels = deviceChannels,
        };
        Jpeg2000NativeRaster.Decode(metadata, output, Jpeg2000Header.NeedsWideSamples(codestream, layout, token), token);
    }

    /// <summary>Checks whether the tile renderer can write directly into the unregistered RGBA grid.</summary>
    /// <param name="metadata">The resolved file presentation.</param>
    /// <param name="layout">The validated sample depth and geometry.</param>
    /// <param name="token">Cancels reading component offsets.</param>
    /// <returns>Whether separate native planes are unnecessary.</returns>
    private static bool CanDecodeDirectJpx(scoped in Jpeg2000FileMetadata metadata, in Jpeg2000HeaderLayout layout, CancellationToken token)
    {
        if (!layout.IsFullPrecision || layout.HasNonlinearity || layout.HasDecorrelation || layout.Components > Jpeg2000Header.MaximumComponents || metadata.ChromaKeyValues != 0
            || metadata.Registration is { IsIdentity: false })
        {
            return false;
        }

        Span<Jpeg2000ComponentRegistration> offsets = stackalloc Jpeg2000ComponentRegistration[Jpeg2000Header.MaximumComponents];
        return !metadata.CopyComponentRegistrations(offsets, token) || !offsets[..metadata.Components].ContainsAnyExcept(default(Jpeg2000ComponentRegistration));
    }

    /// <summary>Decodes byte-aligned colour directly into the output, with optional restricted JP2 ICC.</summary>
    /// <param name="codestream">The native stream.</param>
    /// <param name="layout">The validated byte-aligned component layout.</param>
    /// <param name="channels">The mapped colour and opacity associations.</param>
    /// <param name="palette">The optional colour palette and routing.</param>
    /// <param name="profile">The optional restricted ICC transform.</param>
    /// <param name="raster">The exact RGBA destination.</param>
    /// <param name="cancellationToken">Cancels entropy decoding and colour conversion.</param>
    private static void DecodePacked(
        ReadOnlySpan<byte> codestream,
        in Jpeg2000HeaderLayout layout,
        Jp2Channels channels,
        Jp2PaletteBoxes palette,
        IccMatrixTransform profile,
        Span<byte> raster,
        CancellationToken cancellationToken)
    {
        var hasProfile = profile.ChannelCount != 0;

        if (palette.EntryCount == 0)
        {
            var main = Jpeg2000Header.ReadMainHeader(codestream, layout, cancellationToken);
            DecodeTiles(codestream, new(layout, main, DeviceColors(channels, hasProfile), default), new(raster, layout.Size.Width), cancellationToken);
        }
        else
        {
            DecodeMapped(codestream, layout, channels, palette, raster, hasProfile, cancellationToken);
        }

        if (hasProfile)
        {
            IccSrgb.Apply(profile, raster, layout.Size.Width, channels.Premultiplied, cancellationToken);
        }
    }

    /// <summary>Leaves associated device samples intact when an ICC profile will convert fractional unassociated input.</summary>
    /// <param name="channels">The colour and opacity associations from CDEF.</param>
    /// <param name="hasProfile">Whether the packed raster is an intermediate device image.</param>
    /// <returns>The channel mapping used when packing the tile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Jp2Channels DeviceColors(Jp2Channels channels, bool hasProfile) =>
        hasProfile ? channels with { Premultiplied = false } : channels;

    /// <summary>Compiles the palette on the stack and reuses it across tiles.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The reference grid and component count.</param>
    /// <param name="channels">The logical colour and opacity associations.</param>
    /// <param name="boxes">The palette and component mapping metadata.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="hasProfile">Whether the palette colours will be converted through an ICC profile.</param>
    /// <param name="token">Cancels decoding.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DecodeMapped(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        Jp2Channels channels,
        Jp2PaletteBoxes boxes,
        Span<byte> destination,
        bool hasProfile,
        CancellationToken token)
    {
        Span<Jpeg2000SamplePrecision> precisionStorage = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumComponents];
        var precisions = precisionStorage[..layout.Components];
        Jpeg2000Header.ReadFullResolutionPrecisions(source, precisions);
        if (hasProfile)
        {
            Jp2Palette.ValidateProfileInputs(boxes, channels, precisions);
            channels = DeviceColors(channels, true);
        }

        Span<Jp2PaletteRoute> routes = stackalloc Jp2PaletteRoute[Jpeg2000Header.MaximumComponents];
        Span<uint> entries = stackalloc uint[Jpeg2000Header.MaximumComponents * Jp2PaletteBoxes.MaximumEntries];
        var palette = Jp2Palette.Compile(boxes, channels, precisions, routes[..layout.Components], entries[..(layout.Components * boxes.EntryCount)], token);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, true, token);
        DecodeTiles(source, new(layout, main, channels, palette), new(destination, layout.Size.Width), token);
    }

    /// <summary>Validates the JP2 component count or selects the implicit opaque order for a raw codestream.</summary>
    /// <param name="channels">The JP2 channel map, or default for a raw codestream.</param>
    /// <param name="components">The codestream's SIZ component count.</param>
    /// <returns>The channel map used to pack the decoded components.</returns>
    /// <exception cref="InvalidDataException">The JPEG 2000 and JP2 component counts disagree.</exception>
    /// <exception cref="NotSupportedException">The raw codestream does not identify its auxiliary components.</exception>
    private static Jp2Channels ResolveChannels(Jp2Channels channels, int components)
    {
        if (channels.Components == components)
        {
            return channels;
        }

        if (channels.Components != 0)
        {
            throw new InvalidDataException("The JPEG 2000 component count does not match the JP2 image header.");
        }

        return components is 1 or Jpeg2000Header.ColorComponents
            ? Jp2Channels.Opaque(components)
            : throw new NotSupportedException("Auxiliary JPEG 2000 components require JP2 channel definitions.");
    }

    /// <summary>Reuses one planar workspace and places tiles in the output using their SOT indices.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="image">The reference grid, channels and main header defaults.</param>
    /// <param name="destination">The packed image destination.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeTiles(ReadOnlySpan<byte> source, in Image image, scoped Jpeg2000TileOutput destination, CancellationToken token)
    {
        var grid = image.Layout.Grid;
        if (grid.Count == 1 && image.Main.PackedPackets == 0 && image.Main.Progression == 0)
        {
            var cursor = image.Main.FirstTile;
            var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, 1, token);
            if (tile.PackedPackets == 0 && tile.Overrides.Progression == 0 && cursor == source.Length - sizeof(ushort))
            {
                Jpeg2000Header.ValidateEnd(source, cursor);
                DecodeSinglePart(source, image, tile, destination, token);
                return;
            }
        }

        var workspace = ArrayPool<int>.Shared.Rent(WorkspaceSize(grid.MaximumTileSize, image.Layout.Components, destination));
        try
        {
            DecodeTileGrid(source, image, workspace, destination, token);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(workspace);
        }
    }

    /// <summary>Decodes a single tile without tracking previously seen tile indices.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="image">The reference grid, component layout and main header defaults.</param>
    /// <param name="tile">The only tile-part.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The only tile-part declares or implies other parts.</exception>
    private static void DecodeSinglePart(
        ReadOnlySpan<byte> source,
        in Image image,
        in Jpeg2000HeaderTile tile,
        scoped Jpeg2000TileOutput destination,
        CancellationToken token)
    {
        if (tile.Number != 0 || tile.DeclaredParts > 1)
        {
            throw new InvalidDataException("Missing JPEG 2000 tile-parts.");
        }

        var size = image.Layout.Grid.Image.Reduce(destination.Reduction).Size;
        var length = destination.Planes.IsEmpty ? size.Width * size.Height * image.Layout.Components : destination.Samples.Length;
        var workspace = ArrayPool<int>.Shared.Rent(length);
        try
        {
            var packets = new Jpeg2000PacketStream(source.Slice(tile.Offset, tile.Length));
            WriteTile(source, image, new(0, tile.Overrides), ref packets, workspace, destination, token);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(workspace);
        }
    }

    /// <summary>Decodes the tiled image with a bounded stack or pooled tile index.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="image">The reference grid and coding defaults.</param>
    /// <param name="workspace">Reusable plane storage for the largest tile.</param>
    /// <param name="destination">The packed output.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeTileGrid(ReadOnlySpan<byte> source, in Image image, Span<int> workspace, scoped Jpeg2000TileOutput destination, CancellationToken token)
    {
        var count = image.Layout.Grid.Count;
        Span<Jpeg2000TilePartsEntry> entries = stackalloc Jpeg2000TilePartsEntry[Math.Min(count, Jpeg2000TileIndex.StackTiles)];
        Span<Jpeg2000TilePartsLink> links = stackalloc Jpeg2000TilePartsLink[Jpeg2000TileIndex.StackLinks];
        Span<Jpeg2000PackedHeadersFragment> fragments = stackalloc Jpeg2000PackedHeadersFragment[Jpeg2000TileIndex.StackHeaderScratch];
        using var tiles = new Jpeg2000TileIndex(source, image.Main, count, new(entries, links, fragments), token);
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var packets = tiles.Open(index, out var overrides);
            WriteTile(source, image, new(index, overrides), ref packets, workspace, destination, token);
        }
    }

    /// <summary>Places a tile at its image-relative offset while retaining its absolute wavelet coordinates.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="image">The reference grid and coding defaults.</param>
    /// <param name="tile">The raster tile index and tile header overrides.</param>
    /// <param name="packets">The complete tile's packet stream.</param>
    /// <param name="workspace">Reusable planar coefficient storage.</param>
    /// <param name="destination">The complete packed image.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The codestream transform does not match the JP2 channel order.</exception>
    private static void WriteTile(
        ReadOnlySpan<byte> source,
        in Image image,
        TileTarget tile,
        scoped ref Jpeg2000PacketStream packets,
        Span<int> workspace,
        scoped Jpeg2000TileOutput destination,
        CancellationToken token)
    {
        var grid = image.Layout.Grid;
        var bounds = grid.Count == 1 ? grid.Image : grid.GetTile(tile.Index);
        var main = tile.Overrides.IsEmpty
            ? image.Main
            : Jpeg2000Header.ResolveTileDefaults(source, image.Main, tile.Overrides, image.Layout.Components, image.ComponentTables, token);
        if (main.Coding.Transform && !destination.IsPlanar && !image.SupportsTransform)
        {
            throw new InvalidDataException("The JPEG 2000 component transform requires RGB in components zero through two.");
        }

        var reduced = bounds.Reduce(destination.Reduction);
        var plan = new Jpeg2000TilePlan(bounds, main.Coding, image.Channels, image.Layout.Components, reduced, destination.Reduction);
        var origin = grid.Image.Reduce(destination.Reduction);
        var offset = reduced.HasSamples ? ((int)(reduced.Top - origin.Top) * destination.Stride) + (int)(reduced.Left - origin.Left) : 0;
        var output = destination.Planes.IsEmpty ? destination.At(offset) : destination;
        if (!destination.Planes.IsEmpty || !main.ComponentCoding.IsEmpty)
        {
            Jpeg2000SampledTile.Decode(ref packets, source, main, plan, workspace, new(output, image.Palette), token);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(destination.Reduction, main.Coding.Levels, "reduction");
        Jpeg2000Tile.Decode(
            ref packets,
            new(source, main),
            plan,
            image.Palette,
            workspace,
            output,
            token);
    }

    /// <summary>Returns the planar workspace size, bounded by the writable image area.</summary>
    /// <param name="size">The largest tile dimensions.</param>
    /// <param name="components">The number of interleaved image components.</param>
    /// <param name="output">The destination layout and wavelet reduction.</param>
    /// <returns>The number of coefficients to rent.</returns>
    private static int WorkspaceSize(ImageSize size, int components, scoped Jpeg2000TileOutput output) => output.Planes.IsEmpty
        ? ((int)((ulong)(size.Width - 1) >> output.Reduction) + 1) * ((int)((ulong)(size.Height - 1) >> output.Reduction) + 1) * components
        : Jpeg2000SampledTile.WorkspaceSize(size, output.Planes, output.Reduction);

    /// <summary>The decoded reference grid, shared main header and colour mapping.</summary>
    /// <param name="layout">The tile grid and image components.</param>
    /// <param name="main">The default coding and quantization parameters.</param>
    /// <param name="channels">The output colour and opacity associations.</param>
    /// <param name="palette">An optional stack-backed component mapping.</param>
    private readonly ref struct Image(Jpeg2000HeaderLayout layout, Jpeg2000HeaderMain main, Jp2Channels channels, Jp2Palette palette)
    {
        /// <summary>Gets the reference grid and component count.</summary>
        internal Jpeg2000HeaderLayout Layout { get; } = layout;

        /// <summary>Gets the default coding and quantization parameters.</summary>
        internal Jpeg2000HeaderMain Main { get; } = main;

        /// <summary>Gets the extended component tables borrowed for this decode.</summary>
        internal Jpeg2000ComponentTables ComponentTables { get; init; }

        /// <summary>Gets the logical channel associations.</summary>
        internal Jp2Channels Channels { get; } = channels;

        /// <summary>Gets the optional palette and its channel routes.</summary>
        internal Jp2Palette Palette { get; } = palette;

        /// <summary>Gets whether the inverse RGB transform is valid for this mapping.</summary>
        internal bool SupportsTransform => Palette.IsEmpty ? Channels.IsRedGreenBlueOrder : Palette.SupportsTransform;
    }

    /// <summary>Locates a tile and its optional header settings.</summary>
    /// <param name="Index">The raster tile index.</param>
    /// <param name="Overrides">The first tile-part's COD and QCD indices.</param>
    private readonly record struct TileTarget(int Index, Jpeg2000HeaderMarkerOffsets Overrides);
}
