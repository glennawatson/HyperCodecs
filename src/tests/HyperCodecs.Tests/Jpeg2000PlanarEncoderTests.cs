// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies native JPEG 2000 encoding without colour conversion or narrowing.</summary>
public sealed class Jpeg2000PlanarEncoderTests
{
    /// <summary>Checks the SIZ and QCC widths at the component-index boundaries and the T.800 maximum.</summary>
    /// <param name="components">The number of native component planes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The native plane and streaming row comparisons.</returns>
    [Test]
    [Arguments(Jpeg2000Header.MaximumNativeComponents + 1)]
    [Arguments(byte.MaxValue + 1)]
    [Arguments(byte.MaxValue + 2)]
    [Arguments(Jpeg2000Header.MaximumCodestreamComponents)]
    public async Task EncodePlanarCodestream_ExtendedComponentIndices_PreservesEveryPlane(int components, CancellationToken token)
    {
        const int WideBits = 12;
        var size = new ImageSize(1, 1);
        var planes = new Jpeg2000ComponentPlane[components];
        var samples = new int[components];
        for (var index = 0; index < components; index++)
        {
            planes[index] = new(size, index, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
            samples[index] = (byte)index;
        }

        planes[^1] = planes[^1] with { Precision = new(WideBits, true) };
        samples[^1] = -(1 << (WideBits - 1));
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, Jpeg2000EncodingOptions.Default, encoded, token);
        var reconstructed = new int[components];
        _ = Jpeg2000Decoder.DecodePlanar(encoded.WrittenSpan, reconstructed, token);
        await Assert.That(reconstructed.AsSpan().SequenceEqual(samples)).IsTrue();
        reconstructed.AsSpan().Clear();
        _ = Jpeg2000Decoder.DecodePlanarRows(
            encoded.WrittenSpan,
            0,
            static (scoped Jpeg2000PlanarRow row, scoped ref int[] result, CancellationToken _) => result[row.Component] = row.Samples[0],
            ref reconstructed,
            token);
        await Assert.That(reconstructed.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Round trips a layered codestream with exact 16-bit coefficients and mixed precision and sampling.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_MixedPrecisionAndSampling_IsLossless(CancellationToken token)
    {
        const int Width = 29;
        const int Height = 19;
        const int TileWidth = 13;
        const int TileHeight = 7;
        const int Levels = 3;
        const int Layers = 4;
        const int Seed = 718;
        var size = new ImageSize(Width, Height);
        var options = new Jpeg2000EncodingOptions(Levels, new(TileWidth, TileHeight), new(Layers, Layers), Layers, 0);
        var (samples, planes) = CreateImage(size, Seed);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        var descriptors = new Jpeg2000ComponentPlane[planes.Length];
        var layout = Jpeg2000Decoder.GetPlanarInformation(writer.WrittenSpan, descriptors, token);
        await Assert.That(layout.Size).IsEqualTo(size);
        await Assert.That(layout.SampleCount).IsEqualTo(samples.Length);
        await Assert.That(descriptors.AsSpan().SequenceEqual(planes)).IsTrue();
        var output = new int[layout.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Checks that one lossy step has the same relative effect at different native precisions.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_LossyStepScalesWithPrecision(CancellationToken token)
    {
        const int Width = 19;
        const int Height = 13;
        const int Levels = 2;
        const int Layers = 2;
        const int Step = 4;
        const int Shift = 8;
        const int Area = Width * Height;
        const int Limit = 1 << Shift;
        const int RoundingTolerance = Limit / 2;
        const int SourceBias = Limit / 2;
        var size = new ImageSize(Width, Height);
        var samples = new int[Area + Area];
        for (var index = 0; index < Area; index++)
        {
            var value = (index % Limit) - SourceBias;
            samples[index] = value;
            samples[Area + index] = value << Shift;
        }

        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(Shift, true)), new(size, Area, 0, 0, 1, 1, new(Shift + Shift, true))];
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels, QuantizationStep = Step, QualityLayers = Layers };
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        var output = new int[samples.Length];
        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(samples)).IsFalse();
        await Assert.That(ScaledPlanesAgree(output.AsSpan(0, Area), output.AsSpan(Area), Shift, RoundingTolerance)).IsTrue();
    }

    /// <summary>Reconstructs a lossy block with magnitudes beyond a signed 16-bit word.</summary>
    /// <param name="token">Cancels block coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBlock_WideIrreversibleMagnitudes_ReconstructsBothSigns(CancellationToken token)
    {
        const int Maximum = ushort.MaxValue;
        const int BufferLength = 2048;
        const int Width = 7;
        const float Scale = 0.5F;
        ReadOnlySpan<int> coefficients = [Maximum, -Maximum, 0, 1, short.MinValue, Maximum + Maximum, -1];
        var band = new Jpeg2000TileBand(0, 0, coefficients.Length, 1, Jpeg2000Tile.BandKind.Low, new(Jpeg2000Block.MaximumWideBitPlanes, Scale), default);
        Span<byte> encoded = stackalloc byte[BufferLength];
        var block = Jpeg2000EncodeBlock.WriteBand(coefficients, coefficients.Length, band, encoded, token);
        var passes = 1 + ((block.Planes - 1) * Jpeg2000CodingPasses.PassesPerPlane);
        var packet = new Jpeg2000Packet(0, block.Length, passes, block.Planes);
        Span<float> output = stackalloc float[Width];
        Jpeg2000Block.Decode(encoded.Slice(1, block.Length), packet, band, MemoryMarshal.Cast<float, int>(output), output.Length, token);
        var reconstruction = Jpeg2000QuantizationReconstruction.ForPacket(packet, Scale);
        var matches = true;
        for (var index = 0; index < output.Length; index++)
        {
            var expected = Jpeg2000Quantization.ReconstructSample(coefficients[index], reconstruction);
            matches &= BitConverter.SingleToInt32Bits(output[index]) == BitConverter.SingleToInt32Bits(expected);
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Centers partially decoded reversible magnitudes without biasing signs or changing zero coefficients.</summary>
    /// <param name="propagate">Whether a following propagation pass discovers more significant coefficients.</param>
    /// <param name="token">Cancels block coding.</param>
    /// <returns>The coefficient assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeBlock_ReversibleQualityCut_ReconstructsTheIntegerMidpoint(bool propagate, CancellationToken token)
    {
        const int BufferLength = 64;
        const int Planes = 4;
        const int FirstCleanup = 1;
        const int Width = 5;
        ReadOnlySpan<int> coefficients = [0x09, -0x09, 0x05, -0x05, 0];
        ReadOnlySpan<int> expected = propagate ? [0x0C, -0x0C, 0x06, -0x06, 0] : [0x0C, -0x0C, 0, 0, 0];
        var band = new Jpeg2000TileBand(0, 0, coefficients.Length, 1, Jpeg2000Tile.BandKind.Low, new(Planes, 0), default);
        Span<byte> encoded = stackalloc byte[BufferLength];
        var block = Jpeg2000EncodeBlock.WriteBand(coefficients, coefficients.Length, band, encoded, token);
        var packet = new Jpeg2000Packet(0, block.Length, propagate ? FirstCleanup + 1 : FirstCleanup, block.Planes);
        Span<int> output = stackalloc int[Width];
        var codeword = encoded.Slice(1, block.Length);
        Jpeg2000Block.Decode(codeword, packet, band, output, output.Length, token);
        Span<long> wide = stackalloc long[Width];
        var segments = new Jpeg2000BlockSegments(codeword);
        Jpeg2000Block.DecodeWide(ref segments, packet, band, wide, wide.Length, Jpeg2000BlockStyle.None, token);
        var wideMatches = wide.SequenceEqual(propagate ? [0x0CL, -0x0CL, 0x06L, -0x06L, 0L] : [0x0CL, -0x0CL, 0L, 0L, 0L]);
        await Assert.That(output.SequenceEqual(expected)).IsTrue();
        await Assert.That(wideMatches).IsTrue();
    }

    /// <summary>Rejects invalid geometry, out-of-range sample values, nonfinite quantizers and cancellation.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_RejectsInvalidInputs(CancellationToken token)
    {
        const int Width = 13;
        var size = new ImageSize(Width, 1);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(1, false));
        var options = Jpeg2000EncodingOptions.Default;
        var samples = new int[Width];
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane with { HorizontalSampling = 0 }], options, writer, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane with { SampleOffset = 1 }], options, writer, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options with { QuantizationStep = float.NaN }, writer, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
        samples[0] = -1;
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options, writer, token)).Throws<ArgumentOutOfRangeException>();
        samples[0] = 0;
        samples[^1] = Width;
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options, writer, token)).Throws<ArgumentOutOfRangeException>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options, writer, cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Fuzzes odd edges, thin tiles, empty component tiles, precincts and signed high-precision coefficients.</summary>
    /// <param name="token">Cancels generated cases.</param>
    [Test]
    public void EncodePlanarCodestream_GeneratedTileGeometry_PreservesEverySample(CancellationToken token)
    {
        const int Cases = 110;
        const int Side = 37;
        const int Tile = 19;
        var dimensions = Gen.Select(Gen.Int[1, Side], Gen.Int[1, Side], static (width, height) => new ImageSize(width, height));
        var tiles = Gen.Select(Gen.Int[1, Tile], Gen.Int[1, Tile], static (width, height) => new ImageSize(width, height));
        Gen.Select(dimensions, tiles, Gen.Int, static (size, tile, seed) => new GeneratedCase(size, tile, seed, 0))
            .Sample(value => Matches(value, token), iter: Cases, threads: 1);
    }

    /// <summary>Fuzzes the upper component indices and mixed quantizers across tile boundaries.</summary>
    /// <param name="token">Cancels generated cases.</param>
    [Test]
    public void DecodePlanar_GeneratedWideNativeLayouts_PreservesSamplesAndDescriptors(CancellationToken token)
    {
        const int Cases = 64;
        const int MinimumComponents = 5;
        const int Side = 19;
        const int Tile = 11;
        var dimensions = Gen.Select(Gen.Int[1, Side], Gen.Int[1, Side], static (width, height) => new ImageSize(width, height));
        var components = Gen.OneOf(Gen.Int[MinimumComponents, Jpeg2000Decoder.MaximumComponents], Gen.Const(Jpeg2000Decoder.MaximumComponents));
        Gen.Select(dimensions, components, Gen.Int, static (size, count, seed) => new GeneratedCase(size, new(Tile, Tile), seed, count))
            .Sample(value => Matches(value, token), iter: Cases, threads: 1);
    }

    /// <summary>Generates three disjoint planes with both signed and unsigned ranges.</summary>
    /// <param name="size">The reference-grid dimensions.</param>
    /// <param name="seed">The deterministic source sequence.</param>
    /// <returns>The samples and their native descriptors.</returns>
    private static TestImage CreateImage(ImageSize size, int seed)
    {
        const int UnsignedDepth = 16;
        const int SignedDepth = 13;
        const int Horizontal = 3;
        const int Vertical = 2;
        var full = size.Width * size.Height;
        var sampled = new ImageSize(((size.Width - 1) / Horizontal) + 1, ((size.Height - 1) / Vertical) + 1);
        var small = sampled.Width * sampled.Height;
        Jpeg2000ComponentPlane[] planes =
        [
            new(size, 0, 0, 0, 1, 1, new(UnsignedDepth, false)),
            new(sampled, full, 0, 0, Horizontal, Vertical, new(SignedDepth, true)),
            new(size, full + small, 0, 0, 1, 1, new(1, false)),
        ];
        var samples = new int[full + small + full];
        FillSamples(samples, planes, seed);
        return new(samples, planes);
    }

    /// <summary>Creates mixed sample spacings and precisions across both halves of the component table.</summary>
    /// <param name="size">The reference-grid dimensions.</param>
    /// <param name="count">The number of components.</param>
    /// <param name="seed">The source sequence seed.</param>
    /// <returns>The source samples and their native descriptors.</returns>
    private static TestImage CreateWideImage(ImageSize size, int count, int seed)
    {
        const int MaximumSpacing = 4;
        var planes = new Jpeg2000ComponentPlane[count];
        var random = new SeededRandom(seed);
        var offset = 0;
        for (var component = 0; component < planes.Length; component++)
        {
            var horizontal = random.Next(MaximumSpacing) + 1;
            var vertical = random.Next(MaximumSpacing) + 1;
            var depth = random.Next(Jpeg2000SamplePrecision.MaximumNativeBits) + 1;
            var signed = (component & 1) != 0;
            var sampled = new ImageSize(((size.Width - 1) / horizontal) + 1, ((size.Height - 1) / vertical) + 1);
            planes[component] = new(sampled, offset, 0, 0, horizontal, vertical, new(depth, signed));
            offset += sampled.Width * sampled.Height;
        }

        var samples = new int[offset];
        FillSamples(samples, planes, seed);
        return new(samples, planes);
    }

    /// <summary>Includes both endpoints of each legal native range in the generated samples.</summary>
    /// <param name="samples">The native sample buffer.</param>
    /// <param name="planes">The native plane descriptors.</param>
    /// <param name="seed">The deterministic source sequence.</param>
    private static void FillSamples(Span<int> samples, ReadOnlySpan<Jpeg2000ComponentPlane> planes, int seed)
    {
        var random = new SeededRandom(seed);
        foreach (var plane in planes)
        {
            var minimum = plane.Precision.Signed ? -plane.Precision.Midpoint : 0;
            var row = samples.Slice(plane.SampleOffset, plane.Size.Width * plane.Size.Height);
            for (var index = 0; index < row.Length; index++)
            {
                row[index] = minimum + random.Next(plane.Precision.Maximum + 1);
            }

            row[0] = minimum;
            row[^1] = minimum + plane.Precision.Maximum;
        }
    }

    /// <summary>Compares native lossy planes within half a sample of the lower precision.</summary>
    /// <param name="low">The eight-bit plane.</param>
    /// <param name="high">The sixteen-bit plane.</param>
    /// <param name="shift">The difference between precisions.</param>
    /// <param name="tolerance">The maximum rounding difference in the high precision.</param>
    /// <returns>Whether the scaled planes agree.</returns>
    private static bool ScaledPlanesAgree(ReadOnlySpan<int> low, ReadOnlySpan<int> high, int shift, int tolerance)
    {
        for (var index = 0; index < low.Length; index++)
        {
            if (Math.Abs((low[index] << shift) - high[index]) > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Encodes and decodes one generated independently sampled layout.</summary>
    /// <param name="value">The reference size, tile geometry and source seed.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether the reconstructed samples match exactly.</returns>
    private static bool Matches(GeneratedCase value, CancellationToken token)
    {
        const int MaximumLayers = 3;
        const int Precinct = 8;
        var (size, tile, seed, components) = value;
        var (samples, planes) = components == 0 ? CreateImage(size, seed) : CreateWideImage(size, components, seed);
        var levels = (int)((uint)seed % (Jpeg2000Encoder.MaximumDecompositionLevels + 1));
        var layers = (ushort)(((uint)seed % MaximumLayers) + 1);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, new(levels, tile, new(Precinct, Precinct), layers, 0), writer, token);
        var output = new int[samples.Length];
        Span<Jpeg2000ComponentPlane> descriptors = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var information = Jpeg2000Decoder.GetPlanarInformation(writer.WrittenSpan, descriptors, token);
        var decoded = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, output, token);
        return information == decoded && descriptors[..information.Components].SequenceEqual(planes) && output.AsSpan().SequenceEqual(samples);
    }

    /// <summary>A generated independent tile layout.</summary>
    /// <param name="Size">The reference-grid dimensions.</param>
    /// <param name="Tile">The nominal tile dimensions.</param>
    /// <param name="Seed">The deterministic source sequence and packet settings.</param>
    /// <param name="Components">The generated component count, or zero for the fixed three-component layout.</param>
    private readonly record struct GeneratedCase(ImageSize Size, ImageSize Tile, int Seed, int Components);

    /// <summary>The source plane descriptors and their samples.</summary>
    /// <param name="Samples">The native sample buffer.</param>
    /// <param name="Planes">The native component descriptors.</param>
    private sealed record TestImage(int[] Samples, Jpeg2000ComponentPlane[] Planes);
}
