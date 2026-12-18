// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reconstructs native JPEG 2000 samples before JP2 or JPX channel mapping and colour management.</summary>
public static class Jpeg2000Decoder
{
    /// <summary>Gets the largest number of supported component planes.</summary>
    public static int MaximumComponents => Jpeg2000Header.MaximumNativeComponents;

    /// <summary>Reads palette, colour and channel metadata for raw, JP2 or a supported JPX layer.</summary>
    /// <param name="source">The encoded JPEG 2000 data.</param>
    /// <param name="cancellationToken">Cancels metadata discovery and validation.</param>
    /// <returns>A view of the presentation metadata and codestream that borrows the input bytes.</returns>
    /// <exception cref="InvalidDataException">The wrapper or metadata is malformed.</exception>
    /// <exception cref="NotSupportedException">The JPX file needs scratch space for scattered data, external data, or composition.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000FileMetadata GetFileMetadata(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        Jpeg2000MetadataReader.Read(source, cancellationToken);

    /// <summary>Reads metadata and assembles scattered local JPX fragments into caller-owned scratch space.</summary>
    /// <param name="source">The encoded JPEG 2000 data.</param>
    /// <param name="codestreamBuffer">Separate scratch space sized by <see cref="GetCodestreamScratchByteCount"/>. Unused bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels discovery, assembly and validation.</param>
    /// <returns>Metadata borrowing the input, with a codestream borrowing the input or scratch space.</returns>
    /// <exception cref="InvalidDataException">The wrapper or metadata is malformed.</exception>
    /// <exception cref="ArgumentException">The used part of the buffer overlaps the input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The buffer is too small.</exception>
    /// <exception cref="NotSupportedException">The JPX file needs a presentation workspace, external data, or composition.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000FileMetadata GetFileMetadata(ReadOnlySpan<byte> source, Span<byte> codestreamBuffer, CancellationToken cancellationToken) =>
        Jpeg2000MetadataReader.Read(source, codestreamBuffer, cancellationToken);

    /// <summary>Reads metadata with separate scratch spaces for the codestream and presentation data.</summary>
    /// <param name="source">The encoded JPEG 2000 data.</param>
    /// <param name="codestreamBuffer">Storage sized by <see cref="GetCodestreamScratchByteCount"/>.</param>
    /// <param name="presentationBuffer">Storage sized by <see cref="GetPresentationScratchByteCount"/>.</param>
    /// <param name="cancellationToken">Cancels discovery, assembly and validation.</param>
    /// <returns>Metadata borrowing the input and any used scratch bytes. Unused bytes are unchanged.</returns>
    /// <exception cref="InvalidDataException">The wrapper or metadata is malformed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A workspace is too small.</exception>
    /// <exception cref="ArgumentException">The input and the used regions of the workspaces overlap.</exception>
    /// <exception cref="NotSupportedException">The JPX file needs external data, multiple codestreams or composition.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000FileMetadata GetFileMetadata(
        ReadOnlySpan<byte> source,
        Span<byte> codestreamBuffer,
        Span<byte> presentationBuffer,
        CancellationToken cancellationToken) =>
        Jpeg2000MetadataReader.Read(source, codestreamBuffer, presentationBuffer, cancellationToken);

    /// <summary>Gets the scratch size for assembling scattered local JPX fragments, or zero when the codestream can be borrowed.</summary>
    /// <param name="source">The encoded JPEG 2000 data.</param>
    /// <param name="cancellationToken">Cancels scanning the wrapper and validating fragment ranges.</param>
    /// <returns>The scratch size in bytes.</returns>
    /// <exception cref="InvalidDataException">A wrapper box or fragment range is malformed.</exception>
    /// <exception cref="NotSupportedException">The JPX file needs external data, multiple codestreams or composition.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetCodestreamScratchByteCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        Jp2Boxes.ReadFileBoxes(source, cancellationToken).Fragments.ByteCount;

    /// <summary>Gets the scratch size for assembling scattered cross-referenced JPX presentation data.</summary>
    /// <param name="source">The encoded JPEG 2000 data.</param>
    /// <param name="cancellationToken">Cancels scanning the wrapper and validating fragment ranges.</param>
    /// <returns>Zero when all presentation bytes can be borrowed, or the scratch size in bytes.</returns>
    /// <exception cref="InvalidDataException">A wrapper box or presentation reference is malformed.</exception>
    /// <exception cref="NotSupportedException">The JPX file needs external data, multiple codestreams or composition.</exception>
    public static int GetPresentationScratchByteCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var file = Jp2Boxes.ReadFileBoxes(source, cancellationToken);
        return Jpeg2000MetadataReader.GetPresentationScratchByteCount(in file, cancellationToken);
    }

    /// <summary>Reads the native size, sample spacing and buffer offset of each component plane.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="planes">Space for one descriptor per component, in codestream order.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The full reference-grid dimensions and total sample count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000PlanarInformation GetPlanarInformation(ReadOnlySpan<byte> source, Span<Jpeg2000ComponentPlane> planes, CancellationToken cancellationToken) =>
        GetPlanarInformation(source, planes, 0, cancellationToken);

    /// <summary>Reads the native component layout at a reduced wavelet resolution without decoding the image.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="planes">Space for one descriptor per component, in codestream order.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The reduced reference-grid dimensions and total sample count.</returns>
    /// <exception cref="ArgumentException">The output descriptors overlap the encoded input.</exception>
    public static Jpeg2000PlanarInformation GetPlanarInformation(ReadOnlySpan<byte> source, Span<Jpeg2000ComponentPlane> planes, int reduction, CancellationToken cancellationToken)
    {
        var codestream = Jp2Boxes.GetCodestream(source, cancellationToken);
        var layout = ReadLayout(codestream);
        if (layout.HasDecorrelation)
        {
            return DescribeDecorrelation(source, codestream, layout, planes, reduction, Jpeg2000SamplePrecision.MaximumNativeBits, cancellationToken);
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(planes.Length, layout.Components, nameof(planes));
        if (source.Overlaps(MemoryMarshal.AsBytes(planes[..layout.Components])))
        {
            throw new ArgumentException("The JPEG 2000 plane descriptors overlap the encoded input.", nameof(planes));
        }

        var output = planes[..layout.Components];
        var information = ReadPlanarInformation(codestream, layout, output, reduction);
        Jpeg2000NonlinearPlanes.Describe(codestream, layout, output, Jpeg2000SamplePrecision.MaximumNativeBits, cancellationToken);
        return information;
    }

    /// <summary>Writes native component samples as consecutive row-major planes without upsampling.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="destination">
    /// The sample buffer sized by <see cref="GetPlanarInformation(ReadOnlySpan{byte}, Span{Jpeg2000ComponentPlane}, CancellationToken)"/>.
    /// Extra elements are unchanged.
    /// </param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The full reference-grid dimensions and total sample count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000PlanarInformation DecodePlanar(ReadOnlySpan<byte> source, Span<int> destination, CancellationToken cancellationToken) =>
        DecodePlanar(source, destination, 0, cancellationToken);

    /// <summary>Writes native component planes at the requested resolution without decoding discarded detail bands.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="destination">The sample buffer, separate from the encoded input. Extra elements are unchanged.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit. Each tile-component must provide at least this many decompositions.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The reduced reference-grid dimensions and total sample count.</returns>
    public static Jpeg2000PlanarInformation DecodePlanar(ReadOnlySpan<byte> source, Span<int> destination, int reduction, CancellationToken cancellationToken)
    {
        var codestream = Jp2Boxes.GetCodestream(source, cancellationToken);
        var layout = ReadLayout(codestream);
        if (layout.HasDecorrelation)
        {
            return DecodeDecorrelation(source, codestream, layout, destination, reduction, cancellationToken);
        }

        Span<Jpeg2000ComponentPlane> planeStorage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var componentBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(planeStorage);
        var planes = componentBuffer.Scratch(layout.Components);
        var information = ReadPlanarInformation(codestream, layout, planes, reduction);
        var samples = GetDestination(source, destination, information.SampleCount);
        Span<Jpeg2000SamplePrecision> precisionStorage = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        var unitSampling = planes.Length <= precisionStorage.Length;
        var precisions = precisionStorage[..Math.Min(planes.Length, precisionStorage.Length)];
        for (var component = 0; unitSampling && component < planes.Length; component++)
        {
            var plane = planes[component];
            precisions[component] = plane.Precision;
            unitSampling &= plane.HorizontalSampling == 1 && plane.VerticalSampling == 1;
        }

        var output = unitSampling ? new Jpeg2000TileOutput(samples, information.Size, precisions, reduction) : new(samples, planes, reduction);
        Jpeg2000Image.DecodeComponents(codestream, layout, output, cancellationToken);
        Jpeg2000NonlinearPlanes.Apply(codestream, layout, planes, samples, reduction, Jpeg2000SamplePrecision.MaximumNativeBits, cancellationToken);
        return information;
    }

    /// <summary>Describes the native component planes for 64-bit decoding.</summary>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="planes">Receives one descriptor per component.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The native image layout and sample count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000PlanarInformation GetWidePlanarInformation(ReadOnlySpan<byte> source, Span<Jpeg2000ComponentPlane> planes, CancellationToken cancellationToken) =>
        GetWidePlanarInformation(source, planes, 0, cancellationToken);

    /// <summary>Describes the reduced component planes for 64-bit decoding.</summary>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="planes">Receives one descriptor per component.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The reduced native image layout and sample count.</returns>
    public static Jpeg2000PlanarInformation GetWidePlanarInformation(ReadOnlySpan<byte> source, Span<Jpeg2000ComponentPlane> planes, int reduction, CancellationToken cancellationToken)
    {
        var codestream = Jp2Boxes.GetCodestream(source, cancellationToken);
        var layout = ReadLayout(codestream);
        if (layout.HasDecorrelation)
        {
            return DescribeDecorrelation(source, codestream, layout, planes, reduction, Jpeg2000SamplePrecision.MaximumDeclaredBits, cancellationToken);
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(planes.Length, layout.Components, nameof(planes));
        var output = planes[..layout.Components];
        var information = ReadWidePlanarInformation(codestream, layout, output, reduction);
        Jpeg2000NonlinearPlanes.Describe(codestream, layout, output, Jpeg2000SamplePrecision.MaximumDeclaredBits, cancellationToken);
        return information;
    }

    /// <summary>Reconstructs JPEG 2000 planes with native precision through 38 bits.</summary>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="destination">Receives native signed or unsigned values in component order.</param>
    /// <param name="cancellationToken">Cancels parsing and reconstruction.</param>
    /// <returns>The native image layout and sample count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000PlanarInformation DecodeWidePlanar(ReadOnlySpan<byte> source, Span<long> destination, CancellationToken cancellationToken) =>
        DecodeWidePlanar(source, destination, 0, cancellationToken);

    /// <summary>Reconstructs reduced native planes without applying wrapper colour, palette or opacity.</summary>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="destination">Receives native signed or unsigned values in component order.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit.</param>
    /// <param name="cancellationToken">Cancels parsing and reconstruction.</param>
    /// <returns>The reduced native image layout and sample count.</returns>
    /// <exception cref="ArgumentException">The input overlaps the output sample planes.</exception>
    public static Jpeg2000PlanarInformation DecodeWidePlanar(ReadOnlySpan<byte> source, Span<long> destination, int reduction, CancellationToken cancellationToken)
    {
        var codestream = Jp2Boxes.GetCodestream(source, cancellationToken);
        var layout = ReadLayout(codestream);
        if (layout.HasDecorrelation)
        {
            return DecodeDecorrelation(source, codestream, layout, destination, reduction, cancellationToken);
        }

        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var componentBuffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(storage);
        var planes = componentBuffer.Scratch(layout.Components);
        var information = ReadWidePlanarInformation(codestream, layout, planes, reduction);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, information.SampleCount, nameof(destination));
        var samples = destination[..information.SampleCount];
        if (source.Overlaps(MemoryMarshal.AsBytes(samples)))
        {
            throw new ArgumentException("The JPEG 2000 input cannot overlap the sample planes.", nameof(destination));
        }

        Jpeg2000WidePlanes.Decode(codestream, layout, planes, samples, reduction, cancellationToken);
        Jpeg2000NonlinearPlanes.Apply(codestream, layout, planes, samples, reduction, Jpeg2000SamplePrecision.MaximumDeclaredBits, cancellationToken);
        return information;
    }

    /// <summary>Delivers native sample planes one tile at a time in raster order, without a full-image sample buffer.</summary>
    /// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit.</param>
    /// <param name="handler">Receives each nonempty tile. A callback can run before a later tile reports an error.</param>
    /// <param name="state">The state passed by reference to each callback.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The complete image dimensions at the requested resolution.</returns>
    public static ImageSize DecodePlanarTiles<TState>(
        ReadOnlySpan<byte> source,
        int reduction,
        Jpeg2000PlanarTileHandler<TState> handler,
        scoped ref TState state,
        CancellationToken cancellationToken)
        where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(handler);
        return DecodeInOrder(source, reduction, new(handler, null, 0), ref state, cancellationToken);
    }

    /// <summary>Delivers native JPEG 2000 rows without allocating a full-image or full-tile sample plane.</summary>
    /// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit.</param>
    /// <param name="handler">Receives borrowed rows in raster tile order, then in ascending reference-grid row and component order within each tile.</param>
    /// <param name="state">The state passed by reference to each callback.</param>
    /// <param name="cancellationToken">Cancels packet indexing, decoding and row delivery.</param>
    /// <returns>The complete image dimensions at the requested resolution.</returns>
    public static ImageSize DecodePlanarRows<TState>(
        ReadOnlySpan<byte> source,
        int reduction,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken cancellationToken)
        where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(handler);
        return DecodeInOrder(source, reduction, new(null, handler, 0), ref state, cancellationToken);
    }

    /// <summary>Delivers only the requested native component rows in their original codestream order.</summary>
    /// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <param name="componentMask">One set bit per requested component, with the low bit selecting component zero.</param>
    /// <param name="handler">Receives borrowed sample rows with their original component numbers.</param>
    /// <param name="state">The state passed to each callback.</param>
    /// <param name="cancellationToken">Cancels parsing, synthesis and delivery.</param>
    /// <returns>The reduced image dimensions, independent of the selection.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The mask is zero or selects a component outside the codestream.</exception>
    /// <remarks>Packet framing is checked for every component. Unselected codewords are not entropy-decoded unless required for the first three components' colour transform.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize DecodePlanarRows<TState>(
        ReadOnlySpan<byte> source,
        int reduction,
        uint componentMask,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken cancellationToken)
        where TState : allows ref struct =>
        DecodePlanarRows(source, reduction, componentMask, Jpeg2000PdfReadMode.Strict, handler, ref state, cancellationToken);

    /// <summary>Delivers selected native rows from an embedded JPEG 2000 stream with optional physical-end recovery.</summary>
    /// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <param name="componentMask">One set bit per requested component, with the low bit selecting component zero.</param>
    /// <param name="mode">The permitted recovery when bytes are missing from the end of the codestream.</param>
    /// <param name="handler">Receives reconstructed or neutral native rows.</param>
    /// <param name="state">The state passed to each callback.</param>
    /// <param name="cancellationToken">Cancels parsing, synthesis and delivery.</param>
    /// <returns>The reduced image dimensions, independent of the selection.</returns>
    public static ImageSize DecodePlanarRows<TState>(
        ReadOnlySpan<byte> source,
        int reduction,
        uint componentMask,
        Jpeg2000PdfReadMode mode,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken cancellationToken)
        where TState : allows ref struct
    {
        ArgumentOutOfRangeException.ThrowIfZero(componentMask);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)Jpeg2000PdfReadMode.Compatible);
        ArgumentNullException.ThrowIfNull(handler);
        return DecodeInOrder(source, reduction, new(null, handler, componentMask) { Mode = mode }, ref state, cancellationToken);
    }

    /// <summary>Delivers native component rows, optionally using the caller's sample workspace pool.</summary>
    /// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
    /// <param name="source">A raw codestream, JP2 file or supported JPX file.</param>
    /// <param name="options">The resolution, recovery, component selection and workspace pool.</param>
    /// <param name="handler">Receives borrowed native rows.</param>
    /// <param name="state">The state passed to each callback.</param>
    /// <param name="cancellationToken">Cancels parsing, synthesis and delivery.</param>
    /// <returns>The reduced image dimensions, independent of the selection.</returns>
    public static ImageSize DecodePlanarRows<TState>(
        ReadOnlySpan<byte> source,
        in Jpeg2000PlanarRowOptions options,
        Jpeg2000PlanarRowHandler<TState> handler,
        scoped ref TState state,
        CancellationToken cancellationToken)
        where TState : allows ref struct
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)options.Mode, (uint)Jpeg2000PdfReadMode.Compatible, nameof(options));
        ArgumentNullException.ThrowIfNull(handler);
        var sink = new Jpeg2000PlanarTilesSink<TState>(null, handler, options.ComponentMask) { Mode = options.Mode, SamplePool = options.SampleWorkspacePool };
        return DecodeInOrder(source, options.Reduction, sink, ref state, cancellationToken);
    }

    /// <summary>Reads the reconstructed component layout and the bit depth and signedness of each plane.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="precisions">Space for at least one descriptor per component, in codestream order.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The native component layout.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000ComponentInformation GetComponentInformation(ReadOnlySpan<byte> source, Span<Jpeg2000SamplePrecision> precisions, CancellationToken cancellationToken) =>
        GetComponentInformation(source, precisions, 0, cancellationToken);

    /// <summary>Reads reduced component geometry without decoding or checking the tile decomposition depths.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="precisions">Space for at least one descriptor per component, in codestream order.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The native component layout at the requested resolution.</returns>
    public static Jpeg2000ComponentInformation GetComponentInformation(ReadOnlySpan<byte> source, Span<Jpeg2000SamplePrecision> precisions, int reduction, CancellationToken cancellationToken)
    {
        var codestream = Jp2Boxes.GetCodestream(source, cancellationToken);
        var layout = ReadLayout(codestream);
        var size = ReducedBounds(layout, reduction).Size;
        if (layout.HasDecorrelation)
        {
            var count = ReadDecorrelationComponentInformation(codestream, layout, precisions, cancellationToken);
            ArgumentOutOfRangeException.ThrowIfLessThan(precisions.Length, count, nameof(precisions));
            return new(size, count);
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(precisions.Length, layout.Components, nameof(precisions));
        Jpeg2000Header.ReadFullResolutionPrecisions(codestream, precisions[..layout.Components]);
        if (layout.HasNonlinearity)
        {
            Jpeg2000NonlinearPlanes.ReadPrecisions(codestream, layout, precisions[..layout.Components], Jpeg2000SamplePrecision.MaximumNativeBits, cancellationToken);
        }

        return new(size, layout.Components);
    }

    /// <summary>Writes reconstructed row-major planes in codestream order, preserving each component's bit depth and sign.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="destination">The output planes, separate from the encoded input. Extra elements are left unchanged.</param>
    /// <param name="cancellationToken">Cancels entropy decoding, synthesis and sample writing.</param>
    /// <returns>The native component layout.</returns>
    /// <exception cref="ArgumentException">The output sample range overlaps the input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jpeg2000ComponentInformation DecodeComponents(ReadOnlySpan<byte> source, Span<int> destination, CancellationToken cancellationToken) =>
        DecodeComponents(source, destination, 0, cancellationToken);

    /// <summary>Reconstructs native component planes without decoding the omitted high-resolution code-blocks.</summary>
    /// <param name="source">A raw codestream or JP2 file.</param>
    /// <param name="destination">The output planes, separate from the encoded input. Extra elements are left unchanged.</param>
    /// <param name="reduction">The number of finest wavelet resolutions to omit. Each tile-component must provide at least this many decompositions.</param>
    /// <param name="cancellationToken">Cancels packet parsing, decoding, synthesis and sample writing.</param>
    /// <returns>The native component layout at the requested resolution.</returns>
    /// <exception cref="ArgumentException">The output sample range overlaps the input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short or the reduction is unavailable.</exception>
    public static Jpeg2000ComponentInformation DecodeComponents(ReadOnlySpan<byte> source, Span<int> destination, int reduction, CancellationToken cancellationToken)
    {
        var codestream = Jp2Boxes.GetCodestream(source, cancellationToken);
        var layout = ReadLayout(codestream);
        if (layout.HasDecorrelation)
        {
            var count = ReadDecorrelationComponentInformation(codestream, layout, [], cancellationToken);
            var planar = DecodeDecorrelation(source, codestream, layout, destination, reduction, cancellationToken);
            return new(planar.Size, count);
        }

        var information = new Jpeg2000ComponentInformation(ReducedBounds(layout, reduction).Size, layout.Components);
        var samples = GetDestination(source, destination, information.SampleCount);

        Span<Jpeg2000SamplePrecision> precisionStorage = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        using var componentBuffer = new Jpeg2000LayerBuffer<Jpeg2000SamplePrecision>(precisionStorage);
        var precisions = componentBuffer.Scratch(layout.Components);
        Jpeg2000Header.ReadFullResolutionPrecisions(codestream, precisions);
        if (layout.Components > Jpeg2000Header.MaximumNativeComponents || layout.HasNonlinearity)
        {
            _ = DecodePlanar(codestream, samples, reduction, cancellationToken);
        }
        else
        {
            Jpeg2000Image.DecodeComponents(codestream, layout, new(samples, information.Size, precisions, reduction), cancellationToken);
        }

        return information;
    }

    /// <summary>Opens the codestream and selects its row or tile output.</summary>
    /// <typeparam name="TState">The caller's state type.</typeparam>
    /// <param name="source">The encoded file.</param>
    /// <param name="reduction">The number of resolutions to omit.</param>
    /// <param name="sink">The requested presentation of native samples.</param>
    /// <param name="state">The state passed to each callback.</param>
    /// <param name="token">Cancels parsing or decoding.</param>
    /// <returns>The reduced image dimensions.</returns>
    private static ImageSize DecodeInOrder<TState>(ReadOnlySpan<byte> source, int reduction, in Jpeg2000PlanarTilesSink<TState> sink, scoped ref TState state, CancellationToken token)
        where TState : allows ref struct
    {
        var codestream = Jp2Boxes.GetCodestream(source, sink.Mode, token);
        var layout = ReadLayout(codestream);
        CheckDecorrelationTileDelivery(layout.HasDecorrelation);
        var bounds = ReducedBounds(layout, reduction);
        var available = uint.MaxValue >> Math.Max(0, Jpeg2000Header.MaximumNativeComponents - layout.Components);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sink.ComponentMask, available);
        Jpeg2000PlanarTiles.Decode(codestream, layout, reduction, sink, ref state, token);
        return bounds.Size;
    }

    /// <summary>Reads the reconstructed planar geometry without allowing descriptors to alias the wrapper.</summary>
    /// <param name="source">The original file or codestream.</param>
    /// <param name="codestream">The raw codestream from the wrapper.</param>
    /// <param name="layout">The coded SIZ layout.</param>
    /// <param name="planes">The destination for reconstructed descriptors.</param>
    /// <param name="reduction">The number of finest resolutions to discard.</param>
    /// <param name="limit">The maximum final sample precision.</param>
    /// <param name="token">Cancels reading header scopes.</param>
    /// <returns>The reconstructed planar layout.</returns>
    /// <exception cref="ArgumentException">The descriptor output overlaps the input.</exception>
    private static Jpeg2000PlanarInformation DescribeDecorrelation(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> codestream,
        in Jpeg2000HeaderLayout layout,
        Span<Jpeg2000ComponentPlane> planes,
        int reduction,
        int limit,
        CancellationToken token)
    {
        if (source.Overlaps(MemoryMarshal.AsBytes(planes)))
        {
            throw new ArgumentException("The JPEG 2000 plane descriptors overlap the encoded input.", nameof(planes));
        }

        return Jpeg2000DecorrelationImage.Describe(codestream, layout, ReducedBounds(layout, reduction), planes, limit, token);
    }

    /// <summary>Decodes an Annex J image into integer native planes.</summary>
    /// <typeparam name="TSample">The caller's native sample storage.</typeparam>
    /// <param name="source">The original input file.</param>
    /// <param name="codestream">The unwrapped codestream.</param>
    /// <param name="layout">The coded SIZ layout.</param>
    /// <param name="destination">The caller's sample buffer.</param>
    /// <param name="reduction">The number of discarded resolutions.</param>
    /// <param name="token">Cancels decoding and output.</param>
    /// <returns>The reconstructed planar layout.</returns>
    /// <exception cref="ArgumentException">The input overlaps the sample planes.</exception>
    private static Jpeg2000PlanarInformation DecodeDecorrelation<TSample>(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> codestream,
        in Jpeg2000HeaderLayout layout,
        Span<TSample> destination,
        int reduction,
        CancellationToken token)
        where TSample : unmanaged, System.Numerics.IBinaryInteger<TSample>
    {
        var count = Jpeg2000DecorrelationImage.ReadDepths(codestream, layout, token).Count;
        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        using var buffer = new Jpeg2000LayerBuffer<Jpeg2000ComponentPlane>(storage);
        var planes = buffer.Scratch(count);
        var limit = typeof(TSample) == typeof(long) ? Jpeg2000SamplePrecision.MaximumDeclaredBits : Jpeg2000SamplePrecision.MaximumNativeBits;
        var information = Jpeg2000DecorrelationImage.Describe(codestream, layout, ReducedBounds(layout, reduction), planes, limit, token);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, information.SampleCount, nameof(destination));
        var samples = destination[..information.SampleCount];
        if (source.Overlaps(MemoryMarshal.AsBytes(samples)))
        {
            throw new ArgumentException("The JPEG 2000 sample planes overlap the encoded input.", nameof(destination));
        }

        Jpeg2000DecorrelationDecoder.Decode(codestream, layout, planes, samples, reduction, token);
        return information;
    }

    /// <summary>Checks full-resolution sampling for the planar API without sampling descriptors.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="layout">The coded SIZ layout.</param>
    /// <param name="precisions">Receives final precisions when the caller requests them.</param>
    /// <param name="token">Cancels reading transform markers.</param>
    /// <returns>The reconstructed component count.</returns>
    /// <exception cref="NotSupportedException">A component uses subsampled grids.</exception>
    private static int ReadDecorrelationComponentInformation(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, Span<Jpeg2000SamplePrecision> precisions, CancellationToken token)
    {
        var depths = Jpeg2000DecorrelationImage.ReadDepths(source, layout, token);
        for (var component = 0; component < layout.Components; component++)
        {
            if (Jpeg2000Header.GetComponentSampling(source, component) != new ImageSize(1, 1))
            {
                throw new NotSupportedException("Use the JPEG 2000 planar API for subsampled components.");
            }
        }

        if (!precisions.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(precisions.Length, depths.Count, nameof(precisions));
            Jpeg2000DecorrelationImage.ReadPrecisions(source, layout, depths, precisions[..depths.Count], Jpeg2000SamplePrecision.MaximumNativeBits, token);
        }

        return depths.Count;
    }

    /// <summary>Rejects Annex J rather than presenting undecorrelated rows as image samples.</summary>
    /// <param name="arrayTransform">Whether the codestream advertises Annex J.</param>
    /// <exception cref="NotSupportedException">The current tile or row destination cannot apply Annex J.</exception>
    private static void CheckDecorrelationTileDelivery(bool arrayTransform)
    {
        if (arrayTransform)
        {
            throw new NotSupportedException("Use the JPEG 2000 planar API for Annex J array decorrelation.");
        }
    }

    /// <summary>Checks the output sample extent and rejects overlap with the encoded bytes.</summary>
    /// <param name="source">The encoded input.</param>
    /// <param name="destination">The caller's output span.</param>
    /// <param name="count">The number of samples to write.</param>
    /// <returns>The exact output window.</returns>
    /// <exception cref="ArgumentException">The output samples overlap the encoded input.</exception>
    private static Span<int> GetDestination(ReadOnlySpan<byte> source, Span<int> destination, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, count, nameof(destination));
        var samples = destination[..count];
        if (source.Overlaps(MemoryMarshal.AsBytes(samples)))
        {
            throw new ArgumentException("The JPEG 2000 sample planes overlap the encoded input.", nameof(destination));
        }

        return samples;
    }

    /// <summary>Computes the planar output layout from a validated SIZ segment.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="layout">The validated image bounds and plane count.</param>
    /// <param name="planes">The destination for all plane descriptors.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <returns>The reduced image dimensions and buffer length.</returns>
    private static Jpeg2000PlanarInformation ReadPlanarInformation(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, Span<Jpeg2000ComponentPlane> planes, int reduction)
    {
        var bounds = ReducedBounds(layout, reduction);
        return new(bounds.Size, layout.Components, Jpeg2000Header.ReadPlanes(source, bounds, planes), bounds.Left, bounds.Top);
    }

    /// <summary>Reads the sample layout for a 64-bit native output buffer.</summary>
    /// <param name="source">The complete raw codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="planes">The destination component descriptors.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <returns>The reduced image layout and sample count.</returns>
    private static Jpeg2000PlanarInformation ReadWidePlanarInformation(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, Span<Jpeg2000ComponentPlane> planes, int reduction)
    {
        var bounds = ReducedBounds(layout, reduction);
        return new(bounds.Size, layout.Components, Jpeg2000Header.ReadPlanes(source, bounds, planes, contiguous: true, wide: true), bounds.Left, bounds.Top);
    }

    /// <summary>Reads the grid and validates the number of planes supported by the tile decoder.</summary>
    /// <param name="codestream">The encoded codestream after container discovery.</param>
    /// <returns>The validated image layout.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Jpeg2000HeaderLayout ReadLayout(ReadOnlySpan<byte> codestream) => Jpeg2000Header.ReadSize(codestream);

    /// <summary>Maps the absolute image bounds to the requested resolution (T.800 B-14).</summary>
    /// <param name="layout">The image reference grid.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <returns>The dimensions of each reduced plane.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The reduction is outside the supported range or the grid contains no samples.</exception>
    private static Jpeg2000Bounds ReducedBounds(in Jpeg2000HeaderLayout layout, int reduction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(reduction);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(reduction, Jpeg2000Header.MaximumDecodedLevels);
        var bounds = layout.Grid.Image.Reduce(reduction);
        return bounds.HasSamples
            ? bounds
            : throw new ArgumentOutOfRangeException(nameof(reduction), "The reduced JPEG 2000 image contains no samples.");
    }
}
