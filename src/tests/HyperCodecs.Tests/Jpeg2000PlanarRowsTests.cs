// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks lazy JPEG 2000 code-block decoding from real compressed packets into native rows.</summary>
public sealed class Jpeg2000PlanarRowsTests
{
    /// <summary>Rejects a row workspace that cannot fit in one managed array and keeps one that can.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckedSize_WorkspaceBeyondAnArray_Throws()
    {
        await Assert.That(Jpeg2000PlanarRows.CheckedSize(1)).IsEqualTo(1);
        await Assert.That(static () => Jpeg2000PlanarRows.CheckedSize((long)Array.MaxLength + 1)).Throws<InvalidDataException>();
    }

    /// <summary>Crosses many code-block and precinct rows in a single tile using each packet progression.</summary>
    /// <param name="order">The Part 1 progression order.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact reconstructed sample assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task DecodePlanarRows_OverlappingBlockStripes_MatchesFullPlane(int order, CancellationToken token)
    {
        const int Width = 97;
        const int Height = 115;
        const int Levels = 3;
        const int BlockWidth = 8;
        const int BlockHeight = 4;
        const int PrecinctSide = 16;
        const int Layers = 3;
        var size = new ImageSize(Width, Height);
        var options = new Jpeg2000EncodingOptions(Levels, size, new(PrecinctSide, PrecinctSide), Layers, 0)
        {
            CodeBlockSize = new(BlockWidth, BlockHeight),
            Progression = (Jpeg2000Progression)order,
            PacketMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader,
        };
        var source = Encode(size, options, 1, token);

        await Assert.That(Matches(source, 0, token)).IsTrue();
    }

    /// <summary>Checks native rows of a three-component tile after reversible or irreversible colour restoration.</summary>
    /// <param name="quantization">The normalized irreversible quantization step, or zero for reversible.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact reconstruction comparison.</returns>
    [Test]
    [Arguments(0F)]
    [Arguments(0.5F)]
    public async Task DecodePlanarRows_MultipleComponentTransform_MatchesFullPlanes(float quantization, CancellationToken token)
    {
        const int Width = 115;
        const int Height = 137;
        const int Levels = 3;
        const int Layers = 2;
        const int Side = 33;
        var size = new ImageSize(Width, Height);
        var options = new Jpeg2000EncodingOptions(Levels, new(Side, Side), default, Layers, quantization) { ColorTransform = true };
        var source = Encode(size, options, Jpeg2000Header.ColorComponents, token);

        await Assert.That(Matches(source, 0, token)).IsTrue();
        await Assert.That(Matches(source, 1, token)).IsTrue();
    }

    /// <summary>Delivers requested output channels while using the other colour components for inverse transforms.</summary>
    /// <param name="quantization">The irreversible quantization step, or zero for reversible.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The component and sample assertions.</returns>
    [Test]
    [Arguments(0F)]
    [Arguments(0.5F)]
    public async Task DecodePlanarRows_SelectedColorAndOpacity_MatchesFullPlanes(float quantization, CancellationToken token)
    {
        const int Side = 27;
        const int Levels = 2;
        const uint Opacity = 1U << Jpeg2000Header.ColorComponents;
        var size = new ImageSize(Side, Side + 1);
        var options = new Jpeg2000EncodingOptions(Levels, new(Side / Levels, Side / Levels), default, Levels, quantization) { ColorTransform = true };
        var source = Encode(size, options, Jpeg2000Header.MaximumComponents, token);

        await Assert.That(MatchesSelected(source, 0, 1U | Opacity, token)).IsTrue();
        await Assert.That(MatchesSelected(source, 1, Opacity, token)).IsTrue();
    }

    /// <summary>Reconstructs a single lossy component whose horizontal high-pass bands have no samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact comparison against the planar decoder.</returns>
    [Test]
    public async Task DecodePlanarRows_IrreversibleSingleColumn_MatchesFullPlane(CancellationToken token)
    {
        const int Height = 137;
        const int Levels = 3;
        const float Quantization = 0.5F;
        var size = new ImageSize(1, Height);
        var options = new Jpeg2000EncodingOptions(Levels, size, default, 1, Quantization);
        var source = Encode(size, options, 1, token);

        await Assert.That(Matches(source, 0, token)).IsTrue();
    }

    /// <summary>Checks reduction of independently sampled components clipped across odd tile edges and explicit progression volumes.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The native sample and ordering assertions.</returns>
    [Test]
    public async Task DecodePlanarRows_ProgressionChangesAndSubsampling_MatchesFullPlanes(CancellationToken token)
    {
        const int Width = 99;
        const int Height = 113;
        const int Side = 47;
        const int Half = 2;
        const int Quarter = 4;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(Side, Side), 1, Half, Jpeg2000Progression.LayerResolutionComponentPosition, true, true);
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(Half, 1), new(1, Quarter)];
        var style = new Jpeg2000SubsampledInputComponentStyle(1, Half, 0x33, 0F);
        Jpeg2000ProgressionVolumesVolume[] volumes =
        [
            new(0, 1, 0, sampling.Length, 1, Jpeg2000Progression.ResolutionLayerComponentPosition),
            new(0, Half + 1, 0, sampling.Length, shape.Layers, Jpeg2000Progression.PositionComponentResolutionLayer),
        ];
        var source = Jpeg2000SubsampledInput.Build(shape, sampling, style, new(volumes, true), token);

        await Assert.That(Matches(source, 0, token)).IsTrue();
        await Assert.That(Matches(source, 1, token)).IsTrue();
        await Assert.That(MatchesSelected(source, 1, Quarter | 1U, token)).IsTrue();
    }

    /// <summary>Reads headers split from their bodies when the raster tiles' parts are interleaved.</summary>
    /// <param name="placement">The location of the packed headers.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The exact reference comparison.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task DecodePlanarRows_PackedPacketHeaders_MatchesReference(int placement, CancellationToken token)
    {
        var image = Jpeg2000PackedHeaderInput.Build((Jpeg2000PackedHeaderInput.Placement)placement, true, token);
        await Assert.That(Matches(image.Data, 0, image.Expected, token)).IsTrue();
        await Assert.That(MatchesSelected(image.Data, 0, 1U, token)).IsTrue();
    }

    /// <summary>Exercises many clipped and degenerate native wavelet grids through the compressed row path.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    [Test]
    public void DecodePlanarRows_GeneratedGridSizes_MatchesFullPlanes(CancellationToken token)
    {
        const int MaximumSide = 29;
        const int MaximumTile = 15;
        const int Iterations = 64;
        var shapes = Gen.Select(
            Gen.Int[1, MaximumSide],
            Gen.Int[1, MaximumSide],
            Gen.Int[1, MaximumTile],
            static (width, height, tile) => new Jpeg2000SubsampledInputOptions(new(width, height), new(tile, tile), 1, 1, Jpeg2000Progression.LayerResolutionComponentPosition, false, true));
        shapes.Sample(shape => Matches(Jpeg2000SubsampledInput.Build(shape, [new(1, 1)], token), 1, token), iter: Iterations, threads: 1);
    }

    /// <summary>Exercises selected rows of generated independent planes and clipped tiles.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    [Test]
    public void DecodePlanarRows_GeneratedComponentMasks_MatchesSelectedPlanes(CancellationToken token)
    {
        const int MaximumSide = 19;
        const int Iterations = 48;
        const int All = (1 << Jpeg2000Header.MaximumComponents) - 1;
        Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], Gen.Int[1, All], static (width, height, mask) => new Selection(new(width, height), (uint)mask))
            .Sample(
                input => MatchesSelected(Encode(input.Size, Jpeg2000EncodingOptions.Default, Jpeg2000Header.MaximumComponents, token), 0, input.Mask, token),
                iter: Iterations,
                threads: 1);
    }

    /// <summary>Checks that the highest legal component bit does not wrap back to component zero.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The selected sample assertion.</returns>
    [Test]
    public async Task DecodePlanarRows_HighestComponentBit_DeliversComponent31(CancellationToken token)
    {
        const int Side = 3;
        var source = Encode(new(Side, Side), Jpeg2000EncodingOptions.Default, Jpeg2000Header.MaximumNativeComponents, token);
        await Assert.That(MatchesSelected(source, 0, 1U << (Jpeg2000Header.MaximumNativeComponents - 1), token)).IsTrue();
    }

    /// <summary>Emits a constant row when the selected component has no retained codewords.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The native midpoint assertion.</returns>
    [Test]
    public async Task DecodePlanarRows_SelectedEmptyPlane_UsesMidpoint(CancellationToken token)
    {
        const int Midpoint = 128;
        const int Nonempty = 251;
        var size = new ImageSize(1, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(
            [Midpoint, Nonempty],
            size,
            [new(size, 0, 0, 0, 1, 1, precision), new(size, 1, 0, 0, 1, 1, precision)],
            Jpeg2000EncodingOptions.Default,
            writer,
            token);
        await Assert.That(MatchesSelected(writer.WrittenSpan, 0, 1U, token)).IsTrue();
    }

    /// <summary>Rejects empty selections and bits beyond the codestream's component count.</summary>
    /// <param name="mask">The invalid selection for a single-component file.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The mask validation assertion.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(1U << 1)]
    public async Task DecodePlanarRows_InvalidMask_Throws(uint mask, CancellationToken token)
    {
        var source = Encode(new(1, 1), Jpeg2000EncodingOptions.Default, 1, token);
        await Assert.That(() => CountSelected(source, mask, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a missing packet for an unselected component before delivering the tile.</summary>
    /// <param name="token">Cancels writing or parsing the codestream.</param>
    /// <returns>The packet validation assertion.</returns>
    [Test]
    public async Task DecodePlanarRows_UnselectedPacketMissing_Throws(CancellationToken token)
    {
        const int Components = 2;
        var size = new ImageSize(1, 1);
        var options = Jpeg2000EncodingOptions.Default with { TileSize = size };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteMain(writer, size, Components, options, default, Jpeg2000EncodeHeaders.QuantizationFor(0));
        Jpeg2000EncodeHeaders.WriteTile(writer, 0, [0]);
        writer.Write(Jpeg2000EncodeHeaders.EndMarker);
        await Assert.That(() => CountSelected(writer.WrittenSpan, 1U, token)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes the first row of a valid tile too large to describe as a contiguous integer plane.</summary>
    /// <param name="token">Cancels row decoding.</param>
    /// <returns>The cancellation and decoded row assertions.</returns>
    [Test]
    public async Task DecodePlanarRows_TileExceedsContiguousPlane_DeliversFirstRow(CancellationToken token)
    {
        const int Width = 65_536;
        const int Height = 8193;
        var size = new ImageSize(Width, Height);
        var options = Jpeg2000EncodingOptions.Default with { TileSize = size };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteMain(writer, size, 1, options, default, Jpeg2000EncodeHeaders.QuantizationFor(0));
        Jpeg2000EncodeHeaders.WriteTile(writer, 0, [0, 0]);
        writer.Write(Jpeg2000EncodeHeaders.EndMarker);

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pool = new RowWorkspacePool();
        var rows = new Jpeg2000PlanarRowOptions(0, Jpeg2000PdfReadMode.Strict, 0) { SampleWorkspacePool = pool };
        var correct = false;
        await Assert.That(() => Jpeg2000Decoder.DecodePlanarRows(
            writer.WrittenSpan,
            rows,
            (Jpeg2000PlanarRow row, ref bool verified, CancellationToken _) =>
            {
                verified = row.Row == 0 && row.Samples.Length == Width && row.Plane.Size == size && row.Plane.SampleOffset == 0
                    && row.Samples.IndexOfAnyExcept(Jpeg2000SubsampledInput.Midpoint) < 0;
                cancellation.Cancel();
            },
            ref correct,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(correct).IsTrue();
        await Assert.That(pool.Rented).IsEqualTo(Width);
        await Assert.That(pool.Returned).IsEqualTo(Width);
    }

    /// <summary>Delivers every row of a small image through the options overload and returns its size.</summary>
    /// <param name="token">Cancels row decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanarRows_OptionsOverload_DeliversEveryRowAndReturnsTheSize(CancellationToken token)
    {
        const int Width = 3;
        const int Height = 2;
        var size = new ImageSize(Width, Height);
        Span<Jpeg2000ComponentPlane> planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(new int[Width * Height], size, planes, Jpeg2000EncodingOptions.Default, writer, token);
        var delivered = 0;

        var actual = Jpeg2000Decoder.DecodePlanarRows(
            writer.WrittenSpan,
            new Jpeg2000PlanarRowOptions(0, Jpeg2000PdfReadMode.Strict, 1),
            static (Jpeg2000PlanarRow row, ref int count, CancellationToken _) => count += row.Samples.Length,
            ref delivered,
            token);

        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(delivered).IsEqualTo(size.Width * size.Height);
    }

    /// <summary>Rejects extra packet bytes before publishing the tile's first row.</summary>
    /// <param name="token">Cancels the generated packet validation.</param>
    [Test]
    public void DecodePlanarRows_ExtraPacketBytes_RejectsBeforeDelivery(CancellationToken token)
    {
        const int MaximumSuffix = 16;
        const int Iterations = 32;
        Gen.Byte.Array[1, MaximumSuffix].Sample(suffix => RejectsTrailingPacket(suffix, token), iter: Iterations, threads: 1);
    }

    /// <summary>Rejects an active subband whose cache stripes cannot fit in an array.</summary>
    /// <returns>The exception assertion.</returns>
    [Test]
    public async Task Prepare_OversizedBandCache_RejectsBeforeRenting() =>
        await Assert.That(PrepareOversizedBand).Throws<InvalidDataException>();

    /// <summary>Measures the cache for one active subband whose block rows are too wide to store.</summary>
    private static void PrepareOversizedBand()
    {
        const int Height = 4;
        Span<Jpeg2000BandRowCache> cache = stackalloc Jpeg2000BandRowCache[1];
        _ = Jpeg2000BandRows.Prepare([new(0, int.MaxValue, Height, Height, 0)], [default], cache);
    }

    /// <summary>Writes a one-packet tile with generated bytes after its only empty packet.</summary>
    /// <param name="suffix">Bytes that do not belong to any packet.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether decoding rejected the tile without invoking the callback.</returns>
    private static bool RejectsTrailingPacket(ReadOnlySpan<byte> suffix, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteMain(writer, new(1, 1), 1);
        var packets = new byte[suffix.Length + 1];
        suffix.CopyTo(packets.AsSpan(1));
        Jpeg2000EncodeHeaders.WriteTile(writer, 0, packets);
        writer.Write(Jpeg2000EncodeHeaders.EndMarker);
        var emitted = false;
        try
        {
            _ = Jpeg2000Decoder.DecodePlanarRows(writer.WrittenSpan, 0, static (Jpeg2000PlanarRow _, ref bool seen, CancellationToken _) => seen = true, ref emitted, token);
            return false;
        }
        catch (InvalidDataException)
        {
            return !emitted;
        }
    }

    /// <summary>Encodes deterministic eight-bit planar rows with the supplied packet settings.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The requested tile and coding configuration.</param>
    /// <param name="components">The number of full-size input components.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The raw codestream.</returns>
    private static byte[] Encode(ImageSize size, in Jpeg2000EncodingOptions options, int components, CancellationToken token)
    {
        const int Step = 23;
        var area = size.Width * size.Height;
        var samples = new int[area * components];
        var planes = new Jpeg2000ComponentPlane[components];
        for (var channel = 0; channel < components; channel++)
        {
            planes[channel] = new(size, channel * area, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        }

        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)((index * Step) + (index / size.Width) + (index / area));
        }

        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Decodes a full-plane reference with the normal decoder.</summary>
    /// <param name="source">The compressed JPEG 2000 image.</param>
    /// <param name="reduction">The number of discarded finest resolutions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether every delivered sample agrees.</returns>
    private static bool Matches(ReadOnlySpan<byte> source, int reduction, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, planes, reduction, token);
        var expected = new int[layout.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(source, expected, reduction, token);
        return Matches(source, reduction, expected, token);
    }

    /// <summary>Places all component rows into a caller-owned reference raster before comparison.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="reduction">The reduced wavelet size.</param>
    /// <param name="expected">The reference output in native component order.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether each sample was delivered exactly once in the expected order.</returns>
    private static bool Matches(ReadOnlySpan<byte> source, int reduction, ReadOnlySpan<int> expected, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, planes, reduction, token);
        var actual = new int[layout.SampleCount];
        actual.AsSpan().Fill(int.MinValue);
        var stitch = new Stitch(actual, planes[..layout.Components]);
        var size = Jpeg2000Decoder.DecodePlanarRows(source, reduction, CopyRow, ref stitch, token);
        return size == layout.Size && stitch.Written == expected.Length && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Checks selected samples against full-plane output and leaves all other samples untouched.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="reduction">The number of discarded resolutions.</param>
    /// <param name="mask">The requested native component numbers.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the exact requested samples were delivered once and in order.</returns>
    private static bool MatchesSelected(ReadOnlySpan<byte> source, int reduction, uint mask, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, storage, reduction, token);
        var expected = new int[layout.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(source, expected, reduction, token);
        var planes = storage[..layout.Components];
        var selected = layout.SampleCount;
        for (var component = 0; component < planes.Length; component++)
        {
            if ((mask & (1U << component)) != 0)
            {
                continue;
            }

            var plane = planes[component];
            var length = plane.Size.Width * plane.Size.Height;
            expected.AsSpan(plane.SampleOffset, length).Fill(int.MinValue);
            selected -= length;
        }

        var actual = new int[layout.SampleCount];
        actual.AsSpan().Fill(int.MinValue);
        var stitch = new Stitch(actual, planes);
        var size = Jpeg2000Decoder.DecodePlanarRows(source, reduction, mask, CopyRow, ref stitch, token);
        return size == layout.Size && stitch.Written == selected && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Counts rows emitted by the selected-component overload.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="mask">The requested native components.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The callback count.</returns>
    private static int CountSelected(ReadOnlySpan<byte> source, uint mask, CancellationToken token)
    {
        var rows = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(source, 0, mask, static (Jpeg2000PlanarRow _, ref int count, CancellationToken _) => count++, ref rows, token);
        return rows;
    }

    /// <summary>Checks the row's order and copies samples to their absolute plane coordinates.</summary>
    /// <param name="row">The tile-component row.</param>
    /// <param name="state">The stitched output and previous coordinate.</param>
    /// <param name="token">Cancels copying.</param>
    /// <exception cref="InvalidDataException">The decoder emitted overlapping or unordered rows.</exception>
    private static void CopyRow(scoped Jpeg2000PlanarRow row, scoped ref Stitch state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var reference = (ulong)row.Row * (uint)row.Plane.VerticalSampling;
        if (row.TileIndex < state.Tile || (row.TileIndex == state.Tile && (reference < state.Row || (reference == state.Row && row.Component <= state.Component))))
        {
            throw new InvalidDataException("A JPEG 2000 component row was delivered out of order.");
        }

        state.Tile = row.TileIndex;
        state.Row = reference;
        state.Component = row.Component;
        var plane = state.Planes[row.Component];
        var start = plane.SampleOffset + ((int)(row.Row - plane.Top) * plane.Size.Width) + (int)(row.Plane.Left - plane.Left);
        var target = state.Samples.Slice(start, row.Samples.Length);
        if (target.IndexOfAnyExcept(int.MinValue) >= 0)
        {
            throw new InvalidDataException("A JPEG 2000 native sample was delivered twice.");
        }

        row.Samples.CopyTo(target);
        state.Written += row.Samples.Length;
    }

    /// <summary>The caller-owned native output and row-order state.</summary>
    /// <param name="samples">The destination planes.</param>
    /// <param name="planes">The complete image component descriptors.</param>
    private ref struct Stitch(Span<int> samples, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        /// <summary>Gets the complete output raster.</summary>
        internal readonly Span<int> Samples { get; } = samples;

        /// <summary>Gets the full component offsets and extents.</summary>
        internal readonly ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;

        /// <summary>Gets or sets the number of delivered samples.</summary>
        internal int Written { get; set; }

        /// <summary>Gets or sets the previous tile index.</summary>
        internal int Tile { get; set; } = -1;

        /// <summary>Gets or sets the last reference-grid row.</summary>
        internal ulong Row { get; set; }

        /// <summary>Gets or sets the component of the previous callback.</summary>
        internal int Component { get; set; }
    }

    /// <summary>A generated raster extent and its requested native components.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Mask">The selected component bits.</param>
    private readonly record struct Selection(ImageSize Size, uint Mask);

    /// <summary>Records the workspace requested by the decoder and returned on cancellation.</summary>
    private sealed class RowWorkspacePool : ArrayPool<int>
    {
        /// <summary>Gets the total number of requested samples.</summary>
        internal int Rented { get; private set; }

        /// <summary>Gets the total number of returned samples.</summary>
        internal int Returned { get; private set; }

        /// <inheritdoc/>
        public override int[] Rent(int minimumLength)
        {
            Rented += minimumLength;
            return new int[minimumLength];
        }

        /// <inheritdoc/>
        public override void Return(int[] array, bool clearArray = false) => Returned += array.Length;
    }
}
