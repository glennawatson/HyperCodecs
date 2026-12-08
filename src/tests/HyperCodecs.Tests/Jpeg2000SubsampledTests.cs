// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies native Part 1 component lattices, codestream progressions and bounds.</summary>
public sealed class Jpeg2000SubsampledTests
{
    /// <summary>The room left for up to four native component descriptors.</summary>
    private const int PlaneCapacity = 4;

    /// <summary>The spacing for half-resolution component samples.</summary>
    private const byte Half = 2;

    /// <summary>The spacing for quarter-resolution component samples.</summary>
    private const byte Quarter = 4;

    /// <summary>The three component spacings used in the mixed-sampling vectors.</summary>
    private static readonly Jpeg2000SubsampledInputSampling[] Mixed = [new(1, 1), new(Half, 1), new(Quarter, Half)];

    /// <summary>Checks irreversible synthesis across enough precincts to use a pooled layered address map.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The lossy sample assertion.</returns>
    [Test]
    public async Task DecodePlanar_IrreversibleLayers_ReconstructConstantPlanes(CancellationToken token)
    {
        const int Side = 241;
        const ushort Layers = 2;
        const float Step = 0.5F;
        const int Tolerance = 1;
        var shape = new Jpeg2000SubsampledInputOptions(new(Side, Side), new(Side, Side), 1, Layers, Jpeg2000Progression.LayerResolutionComponentPosition, false, false) { QuantizationStep = Step };
        var encoded = Jpeg2000SubsampledInput.Build(shape, Mixed, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[PlaneCapacity];
        var information = Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token);
        var samples = new int[information.SampleCount];
        var actual = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
        var maximum = 0;
        for (var component = 0; component < information.Components; component++)
        {
            var plane = planes[component];
            var expected = Jpeg2000SubsampledInput.Sample(0, 0, component, false) + Jpeg2000SubsampledInput.Midpoint;
            foreach (var sample in samples.AsSpan(plane.SampleOffset, plane.Size.Width * plane.Size.Height))
            {
                maximum = Math.Max(maximum, Math.Abs(sample - expected));
            }
        }

        await Assert.That(actual).IsEqualTo(information);
        await Assert.That(maximum).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks distinct precinct grids and clipped tile placement in all five packet progressions.</summary>
    /// <param name="order">The packet order stored in COD.</param>
    /// <param name="token">Cancels test vector generation and decoding.</param>
    /// <returns>The exact native geometry and sample assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task DecodePlanar_MixedSampling_RestoresEveryPlane(int order, CancellationToken token)
    {
        const int Width = 157;
        const int Height = 141;
        const int TileWidth = 69;
        const int TileHeight = 65;
        const ushort Layers = 2;
        const int Sentinel = -313;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileWidth, TileHeight), 1, Layers, (Jpeg2000Progression)order, true, true);
        var encoded = Jpeg2000SubsampledInput.Build(shape, Mixed, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[PlaneCapacity];
        planes.Clear();
        var information = Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token);
        var samples = new int[information.SampleCount + 1];
        samples[^1] = Sentinel;
        var decoded = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
        var matches = Matches(samples, information, planes, new(shape, 0), Mixed);
        var spare = planes[^1];
        await Assert.That(decoded).IsEqualTo(information);
        await Assert.That(matches).IsTrue();
        await Assert.That(samples[^1]).IsEqualTo(Sentinel);
        await Assert.That(spare).IsEqualTo(default);
    }

    /// <summary>Verifies every independently sampled plane at the native component limit.</summary>
    /// <param name="order">The packet order stored in COD or POC.</param>
    /// <param name="explicitProgression">Whether to declare the order in POC and use its wide cursor table.</param>
    /// <param name="token">Cancels test vector generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(3, false)]
    [Arguments(4, false)]
    [Arguments(3, true)]
    public async Task DecodePlanar_ThirtyTwoSampledComponents_PreservesEveryPlane(int order, bool explicitProgression, CancellationToken token)
    {
        const int Width = 65;
        const int Height = 43;
        const int TileSide = 37;
        const ushort Layers = 2;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileSide, TileSide), 1, Layers, (Jpeg2000Progression)order, true, true);
        var sampling = new Jpeg2000SubsampledInputSampling[Jpeg2000Decoder.MaximumComponents];
        for (var component = 0; component < sampling.Length; component++)
        {
            sampling[component] = Mixed[component % Mixed.Length];
        }

        var volume = new Jpeg2000ProgressionVolumesVolume(0, shape.Levels + 1, 0, sampling.Length, Layers, shape.Order);
        var source = explicitProgression
            ? Jpeg2000SubsampledInput.Build(shape with { Order = Jpeg2000Progression.LayerResolutionComponentPosition }, sampling, null, new([volume], false), token)
            : Jpeg2000SubsampledInput.Build(shape, sampling, token);
        var planes = new Jpeg2000ComponentPlane[sampling.Length];
        var information = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        var pixels = new int[information.SampleCount];
        var decoded = Jpeg2000Decoder.DecodePlanar(source, pixels, token);

        await Assert.That(decoded).IsEqualTo(information);
        await Assert.That(Matches(pixels, information, planes, new(shape, 0), sampling)).IsTrue();
    }

    /// <summary>Checks the shared-grid forwarder without changing the existing equal-plane result layout.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The shape and identical output assertions.</returns>
    [Test]
    public async Task DecodePlanar_UnitSampling_MatchesExistingComponentApi(CancellationToken token)
    {
        const int Side = 41;
        const int Tile = 37;
        const int ColorComponents = 3;
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(1, 1), new(1, 1)];
        var shape = new Jpeg2000SubsampledInputOptions(new(Side, Side), new(Tile, Tile), 0, 1, Jpeg2000Progression.ComponentPositionResolutionLayer, true, true);
        var encoded = Jpeg2000SubsampledInput.Build(shape, sampling, token);
        var samples = new int[Side * Side * ColorComponents];
        var legacy = new int[samples.Length];
        var result = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
        var previous = Jpeg2000Decoder.DecodeComponents(encoded, legacy, token);
        await Assert.That(result).IsEqualTo(new(previous.Size, previous.Components, previous.SampleCount, Jpeg2000SubsampledInput.Origin, Jpeg2000SubsampledInput.Origin));
        await Assert.That(samples.AsSpan().SequenceEqual(legacy)).IsTrue();
    }

    /// <summary>Checks that a subsampled auxiliary plane does not take part in the inverse transform.</summary>
    /// <param name="token">Cancels generating and reading the synthetic tile.</param>
    /// <returns>The RGB and auxiliary sample checks.</returns>
    [Test]
    public async Task DecodePlanar_SmallerAuxiliaryPlane_RestoresOnlyThreeColorComponents(CancellationToken token)
    {
        const int Side = 33;
        const int Fourth = 3;
        const int GreenUpdateShift = 2;
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(1, 1), new(1, 1), new(Half, Half)];
        var shape = new Jpeg2000SubsampledInputOptions(new(Side, Side), new(Side, Side), 1, 1, Jpeg2000Progression.PositionComponentResolutionLayer, false, false);
        var encoded = Jpeg2000SubsampledInput.Build(shape, sampling, token);
        var layout = Jpeg2000Header.ReadSize(encoded);
        encoded[layout.Position + Jpeg2000SubsampledInput.TransformOffset] = 1;
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[PlaneCapacity];
        var information = Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token);
        var samples = new int[information.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
        var y = Jpeg2000SubsampledInput.Sample(0, 0, 0, false);
        var chromaBlue = Jpeg2000SubsampledInput.Sample(0, 0, 1, false);
        var chromaRed = Jpeg2000SubsampledInput.Sample(0, 0, Jpeg2000Header.ColorComponents - 1, false);
        var green = y - ((chromaBlue + chromaRed) >> GreenUpdateShift) + Jpeg2000SubsampledInput.Midpoint;
        var correct = MatchesConstants(samples, planes, [green + chromaRed, green, green + chromaBlue, Jpeg2000SubsampledInput.Sample(0, 0, Fourth, false) + Jpeg2000SubsampledInput.Midpoint]);
        await Assert.That(correct).IsTrue();
    }

    /// <summary>Checks malformed sampling, illegal packet orders and insufficient or overlapping output.</summary>
    /// <param name="token">Cancels building and checking the invalid inputs.</param>
    /// <returns>The argument and invalid-data assertions.</returns>
    [Test]
    public async Task DecodePlanar_InvalidSamplingAndBuffers_RejectsThem(CancellationToken token)
    {
        const int Side = 32;
        const int ZeroSampling = 43;
        const int UnsupportedSignedPrecision = 0x80 | Jpeg2000SamplePrecision.MaximumNativeBits;
        const int NonPowerOfTwo = 3;
        var shape = new Jpeg2000SubsampledInputOptions(new(Side, Side), new(Side, Side), 0, 1, Jpeg2000Progression.LayerResolutionComponentPosition, true, false);
        var encoded = Jpeg2000SubsampledInput.Build(shape, Mixed, token);
        var planes = new Jpeg2000ComponentPlane[Jpeg2000Decoder.MaximumComponents];
        var information = Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token);
        var samples = new int[information.SampleCount];
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(encoded, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.GetComponentInformation(encoded, new Jpeg2000SamplePrecision[PlaneCapacity], token)).Throws<NotSupportedException>();
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(encoded, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(encoded, samples, 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(encoded.AsSpan(0, encoded.Length - 1), samples, token)).Throws<InvalidDataException>();
        await Assert.That(() => DecodeOverlapping(encoded, information.SampleCount, token)).Throws<ArgumentException>();
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(encoded, MemoryMarshal.Cast<byte, Jpeg2000ComponentPlane>(encoded.AsSpan()), token)).Throws<ArgumentException>();

        var codingStyleDefault = Jpeg2000Header.ReadSize(encoded).Position;
        encoded[codingStyleDefault + Jpeg2000SubsampledInput.TransformOffset] = 1;
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(encoded, samples, token)).Throws<InvalidDataException>();
        encoded[codingStyleDefault + Jpeg2000SubsampledInput.TransformOffset] = 0;
        encoded[codingStyleDefault + Jpeg2000SubsampledInput.ProgressionOffset] = (byte)Jpeg2000Progression.ResolutionPositionComponentLayer;
        encoded[ZeroSampling] = NonPowerOfTwo;
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(encoded, samples, token)).Throws<InvalidDataException>();
        encoded[ZeroSampling] = 0;
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token)).Throws<InvalidDataException>();
        encoded[ZeroSampling] = 1;
        encoded[ZeroSampling - 1] = UnsupportedSignedPrecision;
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects extra packets inside the tile-part and dimensions that cannot fit a native output buffer.</summary>
    /// <param name="token">Cancels generating and reading the stream.</param>
    /// <returns>The malformed codestream assertions.</returns>
    [Test]
    public async Task DecodePlanar_OutOfBoundsTileAndSampleSizes_RejectsThem(CancellationToken token)
    {
        const int Side = 31;
        const int ImageEnd = 8;
        const int TileExtent = 24;
        const uint LargeExtent = 32_769;
        const int PartLengthOffset = sizeof(uint) + sizeof(ushort);
        var shape = new Jpeg2000SubsampledInputOptions(new(Side, Side), new(Side, Side), 0, 1, Jpeg2000Progression.ResolutionLayerComponentPosition, false, true);
        var encoded = Jpeg2000SubsampledInput.Build(shape, Mixed, token);
        var planes = new Jpeg2000ComponentPlane[PlaneCapacity];
        var information = Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token);
        var samples = new int[information.SampleCount];
        var layout = Jpeg2000Header.ReadSize(encoded);
        var main = Jpeg2000Header.ReadMainHeader(encoded, layout, true, token);
        var extra = new byte[encoded.Length + 1];
        encoded.AsSpan(0, encoded.Length - sizeof(ushort)).CopyTo(extra);
        encoded.AsSpan(encoded.Length - sizeof(ushort)).CopyTo(extra.AsSpan(extra.Length - sizeof(ushort)));
        var length = extra.AsSpan(main.FirstTile + PartLengthOffset);
        BinaryPrimitives.WriteUInt32BigEndian(length, BinaryPrimitives.ReadUInt32BigEndian(length) + 1);
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(extra, samples, token)).Throws<InvalidDataException>();

        BinaryPrimitives.WriteUInt32BigEndian(encoded.AsSpan(ImageEnd), LargeExtent);
        BinaryPrimitives.WriteUInt32BigEndian(encoded.AsSpan(ImageEnd + sizeof(uint)), LargeExtent);
        BinaryPrimitives.WriteUInt32BigEndian(encoded.AsSpan(TileExtent), LargeExtent);
        BinaryPrimitives.WriteUInt32BigEndian(encoded.AsSpan(TileExtent + sizeof(uint)), LargeExtent);
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(encoded, planes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks empty reduced tile-components, mixed dimensions and odd-origin output over generated inputs.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    [Test]
    public void DecodePlanar_GeneratedTilePartitions_MatchTheLowerLattice(CancellationToken token)
    {
        const int Cases = 120;
        const int MaximumSize = 31;
        const int MaximumTile = 13;
        const int MaximumReduction = 2;
        const int MinimumSize = 6;
        const int MinimumTile = 3;
        const int LastOrder = (int)Jpeg2000Progression.ComponentPositionResolutionLayer;
        var size = Gen.Select(Gen.Int[MinimumSize, MaximumSize], Gen.Int[MinimumSize, MaximumSize], static (width, height) => new ImageSize(width, height));
        Gen.Select(size, Gen.Int[MinimumTile, MaximumTile], Gen.Int[0, MaximumReduction], Gen.Int[0, LastOrder], Gen.Bool, static (image, tile, reduction, order, odd) =>
                new SampleCase(new(image, new(tile, tile), reduction, 1, (Jpeg2000Progression)order, odd, false), reduction))
            .Sample(sample => CheckGenerated(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Verifies a generated constant image at the specified resolution.</summary>
    /// <param name="sample">The wavelet and reference-grid settings.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether every plane has the correct geometry and values.</returns>
    private static bool CheckGenerated(in SampleCase sample, CancellationToken token)
    {
        var stream = Jpeg2000SubsampledInput.Build(sample.Shape, Mixed, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[PlaneCapacity];
        var information = Jpeg2000Decoder.GetPlanarInformation(stream, planes, sample.Reduction, token);
        var samples = new int[information.SampleCount];
        var decoded = Jpeg2000Decoder.DecodePlanar(stream, samples, sample.Reduction, token);
        return decoded == information && Matches(samples, information, planes, sample, Mixed);
    }

    /// <summary>Creates a destination that aliases its codestream inputs.</summary>
    /// <param name="stream">A valid codestream.</param>
    /// <param name="count">The required output sample count.</param>
    /// <param name="token">Cancels parsing.</param>
    private static void DecodeOverlapping(byte[] stream, int count, CancellationToken token)
    {
        var samples = new int[count];
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan());
        stream.AsSpan().CopyTo(bytes);
        _ = Jpeg2000Decoder.DecodePlanar(bytes[..stream.Length], samples, token);
    }

    /// <summary>Validates the geometry and exact source sample of every plane.</summary>
    /// <param name="samples">The decoded samples.</param>
    /// <param name="information">The image dimensions and total sample count.</param>
    /// <param name="planes">The layout of each output plane.</param>
    /// <param name="sample">The reference shape, pattern and reduction.</param>
    /// <param name="sampling">The original component lattices.</param>
    /// <returns>Whether any sample or geometry differs.</returns>
    private static bool Matches(
        ReadOnlySpan<int> samples,
        Jpeg2000PlanarInformation information,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in SampleCase sample,
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling)
    {
        var start = sample.Shape.OddOrigin ? Jpeg2000SubsampledInput.Origin : 0;
        var reference = Layout(sample.Shape.Size, start, new(1, 1), sample.Reduction);
        if (information.Size != reference.Size || information.Components != sampling.Length || information.Left != reference.Left || information.Top != reference.Top)
        {
            return false;
        }

        var offset = 0;
        for (var component = 0; component < information.Components; component++)
        {
            var bounds = Layout(sample.Shape.Size, start, sampling[component], sample.Reduction);
            var area = bounds.Size.Width * bounds.Size.Height;
            var (horizontal, vertical) = sampling[component];
            var expected = new Jpeg2000ComponentPlane(bounds.Size, offset, bounds.Left, bounds.Top, horizontal, vertical, new(Jpeg2000SamplePrecision.ByteBits, false));
            if (planes[component] != expected || !MatchesPlane(samples.Slice(offset, area), bounds, component, sample.Shape.Patterned))
            {
                return false;
            }

            offset += area;
        }

        return information.SampleCount == offset;
    }

    /// <summary>Computes the expected lattice directly from reference coordinates and spacing.</summary>
    /// <param name="size">The full reference-grid extent.</param>
    /// <param name="origin">The image origin on both axes.</param>
    /// <param name="spacing">The component spacings.</param>
    /// <param name="reduction">The wavelet reduction exponent.</param>
    /// <returns>The expected component bounds.</returns>
    private static Jpeg2000Bounds Layout(ImageSize size, uint origin, Jpeg2000SubsampledInputSampling spacing, int reduction)
    {
        var horizontal = spacing.Horizontal << reduction;
        var vertical = spacing.Vertical << reduction;
        return new(
            Jpeg2000SubsampledInput.Ceiling(origin, horizontal),
            Jpeg2000SubsampledInput.Ceiling(origin, vertical),
            Jpeg2000SubsampledInput.Ceiling(origin + (uint)size.Width, horizontal),
            Jpeg2000SubsampledInput.Ceiling(origin + (uint)size.Height, vertical));
    }

    /// <summary>Checks that every sample in each plane has its distinct expected constant.</summary>
    /// <param name="samples">The contiguous samples.</param>
    /// <param name="planes">The expected plane offsets.</param>
    /// <param name="values">The expected constant per plane.</param>
    /// <returns>Whether all planes match.</returns>
    private static bool MatchesConstants(ReadOnlySpan<int> samples, ReadOnlySpan<Jpeg2000ComponentPlane> planes, ReadOnlySpan<int> values)
    {
        for (var component = 0; component < values.Length; component++)
        {
            ref readonly var plane = ref planes[component];
            if (samples.Slice(plane.SampleOffset, plane.Size.Width * plane.Size.Height).ContainsAnyExcept(values[component]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks each output sample against its absolute component-grid coordinates.</summary>
    /// <param name="samples">The samples of one component.</param>
    /// <param name="bounds">The expected component lattice.</param>
    /// <param name="component">The component index.</param>
    /// <param name="patterned">Whether the original input varies by position.</param>
    /// <returns>Whether all values match.</returns>
    private static bool MatchesPlane(ReadOnlySpan<int> samples, Jpeg2000Bounds bounds, int component, bool patterned)
    {
        var size = bounds.Size;
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                var value = Jpeg2000SubsampledInput.Sample(bounds.Left + (uint)column, bounds.Top + (uint)row, component, patterned);
                if (samples[(row * size.Width) + column] != value + Jpeg2000SubsampledInput.Midpoint)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>A generated fixture and a requested output reduction.</summary>
    /// <param name="Shape">The coded image and tile settings.</param>
    /// <param name="Reduction">The reduction applied to the output.</param>
    private readonly record struct SampleCase(Jpeg2000SubsampledInputOptions Shape, int Reduction);
}
