// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies forward reversible and irreversible component transforms through the JPEG 2000 writers.</summary>
public sealed class Jpeg2000ForwardComponentsTests
{
    /// <summary>Checks RGBA8 input through the original encoder overloads, both with and without an output alpha plane.</summary>
    /// <param name="jp2">Whether to preserve the input opacity in JP2.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodeRedGreenBlueAlpha_ReversibleTransform_PreservesRedGreenBlue(bool jp2, CancellationToken token)
    {
        const int Width = 37;
        const int Height = 27;
        const int Tile = 13;
        const int Levels = 2;
        const int Seed = 2411;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)random.Next(byte.MaxValue + 1);
        }

        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { ColorTransform = true, TileSize = new(Tile, Tile), DecompositionLevels = Levels };
        if (jp2)
        {
            Jpeg2000Encoder.EncodeJp2(pixels, size, options, writer, token);
        }
        else
        {
            Jpeg2000Encoder.EncodeCodestream(pixels, size, options, writer, token);
        }

        var decoded = ImageDecoders.Load(writer.WrittenMemory, token);
        if (!jp2)
        {
            const int Alpha = ImageSize.PixelBytes - 1;
            for (var index = Alpha; index < pixels.Length; index += ImageSize.PixelBytes)
            {
                pixels[index] = byte.MaxValue;
            }
        }

        await Assert.That(decoded.Size).IsEqualTo(size);
        await Assert.That(decoded.Pixels.Span.SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks native RGB16 with opacity and verifies that reversible chroma uses a larger quantizer exponent.</summary>
    /// <param name="lossy">Whether the wavelet and component transform are irreversible.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePackedJpx_ColorTransform_SignalsTheRightDepth(bool lossy, CancellationToken token)
    {
        const int Width = 17;
        const int Height = 11;
        const int Channels = 4;
        const int Levels = 2;
        const int Depth = 16;
        const int Tile = 9;
        const int Tolerance = 192;
        const int AlphaStart = Width * Height * (Channels - 1);
        const float Step = 0.125F;
        var size = new ImageSize(Width, Height);
        var raster = CreatePacked(size);
        var options = Jpeg2000EncodingOptions.Default with
        {
            ColorTransform = true,
            DecompositionLevels = Levels,
            TileSize = new(Tile, Tile),
            QuantizationStep = lossy ? Step : 0,
        };
        var writer = new ArrayBufferWriter<byte>();
        var metadata = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.Straight, default);
        Jpeg2000Encoder.EncodePackedJpx(raster.Bytes, new(size, Channels, Depth), options, metadata, writer, token);
        var data = Jp2Boxes.GetCodestream(writer.WrittenSpan, token);
        var header = Jpeg2000Header.ReadMainHeader(data, Jpeg2000Header.ReadSize(data), true, token);
        var quantizers = new Jpeg2000QuantizationSet(data, header);
        var nominal = Jpeg2000Quantization.Read(quantizers.Get(0), 0).BitPlanes;
        var firstChroma = Jpeg2000Quantization.Read(quantizers.Get(1), 0).BitPlanes;
        var lastChroma = Jpeg2000Quantization.Read(quantizers.Get(Jpeg2000Header.ColorComponents - 1), 0).BitPlanes;
        var alpha = Jpeg2000Quantization.Read(quantizers.Get(Channels - 1), 0).BitPlanes;
        var actual = new int[raster.Planes.Length];
        var information = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, actual, token);
        writer.ResetWrittenCount();
        var independentOptions = options with { ColorTransform = false };
        Jpeg2000Encoder.EncodePackedJpx(raster.Bytes, new(size, Channels, Depth), independentOptions, metadata, writer, token);
        var independent = new int[actual.Length];
        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, independent, token);
        var sameAlpha = independent.AsSpan(AlphaStart).SequenceEqual(actual.AsSpan(AlphaStart));
        var error = MaximumDifference(raster.Planes, actual);
        var extra = lossy ? 0 : 1;
        await Assert.That(information.Components).IsEqualTo(Channels);
        await Assert.That(header.Coding.Transform).IsTrue();
        await Assert.That(header.Coding.Irreversible).IsEqualTo(lossy);
        await Assert.That(firstChroma).IsEqualTo(nominal + extra);
        await Assert.That(lastChroma).IsEqualTo(nominal + extra);
        await Assert.That(alpha).IsEqualTo(nominal);
        await Assert.That(error).IsLessThanOrEqualTo(lossy ? Tolerance : 0);
        await Assert.That(sameAlpha).IsTrue();
    }

    /// <summary>Checks the native JPX entry point against equivalent packed input and preserves the fourth plane.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarJpx_ColorTransform_MatchesPackedInput(CancellationToken token)
    {
        const int Width = 25;
        const int Height = 13;
        const int Channels = 4;
        const int Area = Width * Height;
        var size = new ImageSize(Width, Height);
        var raster = CreatePacked(size);
        var depth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, false);
        var planes = new Jpeg2000ComponentPlane[Channels];
        for (var component = 0; component < planes.Length; component++)
        {
            planes[component] = new(size, Area * component, 0, 0, 1, 1, depth);
        }

        var planar = new ArrayBufferWriter<byte>();
        var packed = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { ColorTransform = true };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.Straight, default);
        Jpeg2000Encoder.EncodePlanarJpx(raster.Planes, size, planes, options, file, planar, token);
        Jpeg2000Encoder.EncodePackedJpx(raster.Bytes, new(size, Channels, depth.Bits), options, file, packed, token);
        var samples = new int[raster.Planes.Length];
        _ = Jpeg2000Decoder.DecodePlanar(planar.WrittenSpan, samples, token);
        await Assert.That(planar.WrittenSpan.SequenceEqual(packed.WrittenSpan)).IsTrue();
        await Assert.That(samples.AsSpan().SequenceEqual(raster.Planes)).IsTrue();
    }

    /// <summary>Rejects incomplete or mismatched transform input before publishing a codestream or wrapper.</summary>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_InvalidTransformLattices_WriteNothing(CancellationToken token)
    {
        const int Half = 2;
        var size = new ImageSize(Half, Half);
        var samples = new int[size.Width * size.Height];
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        var options = Jpeg2000EncodingOptions.Default with { ColorTransform = true };
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options, writer, token)).Throws<ArgumentOutOfRangeException>();
        var horizontal = plane with { Size = new(1, Half), HorizontalSampling = Half };
        var vertical = plane with { Size = new(Half, 1), VerticalSampling = Half };
        var depth = plane with { Precision = new(Jpeg2000SamplePrecision.ByteBits + 1, false) };
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane, horizontal, plane], options, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane, plane, vertical], options, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane, plane, depth], options, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes RGB on a coarser shared lattice than its independent auxiliary plane.</summary>
    /// <param name="token">Cancels the generated cases.</param>
    [Test]
    public void EncodePlanarCodestream_ReversibleTransform_PreservesMixedSignednessAndSampling(CancellationToken token)
    {
        const int Cases = 72;
        const int Side = 35;
        var sizes = Gen.Select(Gen.Int[1, Side], Gen.Int[1, Side], static (width, height) => new ImageSize(width, height));
        Gen.Select(sizes, Gen.Int, static (size, seed) => new GeneratedCase(size, seed))
            .Sample(value => Matches(value, token), iter: Cases, threads: 1);
    }

    /// <summary>Retains the independent fourth plane in edge tiles with no samples on the colour lattice.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_EmptyColorTile_PreservesAuxiliarySamples(CancellationToken token)
    {
        const int Side = 10;
        const int Seed = 723;
        await Assert.That(Matches(new(new(Side, Side), Seed), token)).IsTrue();
    }

    /// <summary>Builds a packed Big Endian RGB16 with alpha and the matching component planes.</summary>
    /// <param name="size">The image size.</param>
    /// <returns>The same samples in both layouts.</returns>
    private static PackedRaster CreatePacked(ImageSize size)
    {
        const int Channels = 4;
        const int Seed = 2647;
        var area = size.Width * size.Height;
        var planes = new int[area * Channels];
        var bytes = new byte[planes.Length * sizeof(ushort)];
        var random = new SeededRandom(Seed);
        for (var component = 0; component < Channels; component++)
        {
            for (var index = 0; index < area; index++)
            {
                var value = random.Next(ushort.MaxValue + 1);
                planes[(component * area) + index] = value;
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(((index * Channels) + component) * sizeof(ushort)), (ushort)value);
            }
        }

        return new(bytes, planes);
    }

    /// <summary>Encodes a generated decorrelated image and checks the exact reconstructed samples.</summary>
    /// <param name="generated">The reference size and sample seed.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether all samples round-trip exactly.</returns>
    private static bool Matches(GeneratedCase generated, CancellationToken token)
    {
        const int Sampling = 2;
        const int Depth = 16;
        const int Levels = 3;
        const int Tile = 9;
        var (size, seed) = generated;
        var color = new ImageSize(((size.Width - 1) / Sampling) + 1, ((size.Height - 1) / Sampling) + 1);
        var area = color.Width * color.Height;
        var planes = new Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        planes[0] = new(color, 0, 0, 0, Sampling, Sampling, new(Depth, false));
        planes[1] = new(color, area, 0, 0, Sampling, Sampling, new(Depth, true));
        const int Blue = Jpeg2000Header.ColorComponents - 1;
        planes[Blue] = new(color, area + area, 0, 0, Sampling, Sampling, new(Depth, false));
        planes[^1] = new(size, area * Jpeg2000Header.ColorComponents, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        var samples = new int[planes[^1].SampleOffset + (size.Width * size.Height)];
        var random = new SeededRandom(seed);
        foreach (var plane in planes)
        {
            var minimum = plane.Precision.Signed ? -plane.Precision.Midpoint : 0;
            foreach (ref var sample in samples.AsSpan(plane.SampleOffset, plane.Size.Width * plane.Size.Height))
            {
                sample = minimum + random.Next(plane.Precision.Maximum + 1);
            }
        }

        var options = Jpeg2000EncodingOptions.Default with { ColorTransform = true, DecompositionLevels = Levels, TileSize = new(Tile, Tile) };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        var output = new int[samples.Length];
        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, output, token);
        return output.AsSpan().SequenceEqual(samples);
    }

    /// <summary>Finds the worst per-sample reconstruction error.</summary>
    /// <param name="expected">The original samples.</param>
    /// <param name="actual">The reconstruction.</param>
    /// <returns>The largest difference in native sample units.</returns>
    private static int MaximumDifference(ReadOnlySpan<int> expected, ReadOnlySpan<int> actual)
    {
        var maximum = 0;
        for (var index = 0; index < expected.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(expected[index] - actual[index]));
        }

        return maximum;
    }

    /// <summary>A generated image size with a repeatable sample sequence.</summary>
    /// <param name="Size">The reference-grid dimensions.</param>
    /// <param name="Seed">The deterministic seed.</param>
    private readonly record struct GeneratedCase(ImageSize Size, int Seed);

    /// <summary>The packed and planar versions of a native raster.</summary>
    /// <param name="Bytes">The interleaved 16-bit samples in big-endian order.</param>
    /// <param name="Planes">The same samples in component order.</param>
    private sealed record PackedRaster(byte[] Bytes, int[] Planes);
}
