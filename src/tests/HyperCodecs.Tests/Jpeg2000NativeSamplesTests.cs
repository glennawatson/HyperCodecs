// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks native sample output for raw and JP2 input before rendering.</summary>
public sealed class Jpeg2000NativeSamplesTests
{
    /// <summary>The offset of Ssiz in the first component's SIZ descriptor.</summary>
    private const int PrecisionOffset = 42;

    /// <summary>The SIZ mask for signed samples.</summary>
    private const byte Signed = 0x80;

    /// <summary>The signed coefficient origin for the eight-bit reference fixture.</summary>
    private const int Midpoint = 128;

    /// <summary>Checks part-one component reconstruction against known independent images.</summary>
    /// <param name="file">The restored JPEG 2000 fixture.</param>
    /// <param name="components">The expected number of reconstructed planes.</param>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>The layout and sample checks.</returns>
    [Test]
    [Arguments("image-jpeg2000.j2k", 1)]
    [Arguments("image-jpeg2000-flat.jp2", 1)]
    [Arguments("image-jpeg2000-color.jp2", 3)]
    [Arguments("image-jpeg2000-alpha.jp2", 4)]
    public async Task DecodeComponents_IndependentImages_PreserveComponentValues(string file, int components, CancellationToken token)
    {
        const int Sentinel = -87;
        var encoded = await File.ReadAllBytesAsync(Fixture(file), token);
        var precisions = new Jpeg2000SamplePrecision[Jpeg2000Decoder.MaximumComponents];
        var information = Jpeg2000Decoder.GetComponentInformation(encoded, precisions, token);
        var reference = new byte[information.Size.RedGreenBlueAlphaByteCount];
        var output = new int[information.SampleCount + 1];
        output[^1] = Sentinel;
        _ = ImageDecoders.Decode(encoded, reference, token);
        await Assert.That(information.Components).IsEqualTo(components);
        await Assert.That(precisions[0]).IsEqualTo(new(Jpeg2000SamplePrecision.ByteBits, false));
        await Assert.That(Jpeg2000Decoder.DecodeComponents(encoded, output, token)).IsEqualTo(information);
        await Assert.That(MatchesPacked(output.AsSpan(0, information.SampleCount), reference, components)).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(Sentinel);
    }

    /// <summary>Uses the same reversible coefficients to check both signed and wider unsigned output.</summary>
    /// <param name="descriptor">The first component's signedness and precision field.</param>
    /// <param name="sampleBias">The unsigned level shift to apply to the centered samples.</param>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>The exact native sample checks.</returns>
    [Test]
    [Arguments((byte)(Signed | 7), 0)]
    [Arguments((byte)11, 2048)]
    public async Task DecodeComponents_PrecisionAndSignedness_ApplyOnlyNativeBias(byte descriptor, int sampleBias, CancellationToken token)
    {
        var encoded = await File.ReadAllBytesAsync(Fixture("image-jpeg2000.j2k"), token);
        var size = ImageDecoders.GetSize(encoded, token);
        var reference = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(encoded, reference, token);
        encoded[PrecisionOffset] = descriptor;
        var output = new int[size.Width * size.Height];
        _ = Jpeg2000Decoder.DecodeComponents(encoded, output, token);
        for (var index = 0; index < output.Length; index++)
        {
            await Assert.That(output[index]).IsEqualTo(reference[index * ImageSize.PixelBytes] - Midpoint + sampleBias);
        }
    }

    /// <summary>Protects the input and checks undersized output and descriptors.</summary>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>The argument and precision validation checks.</returns>
    [Test]
    public async Task DecodeComponents_InvalidBuffersThrowBeforeWrites(CancellationToken token)
    {
        const int UnsupportedPrecision = Jpeg2000SamplePrecision.MaximumNativeBits;
        var encoded = await File.ReadAllBytesAsync(Fixture("image-jpeg2000.j2k"), token);
        Span<Jpeg2000SamplePrecision> precisions = stackalloc Jpeg2000SamplePrecision[1];
        var information = Jpeg2000Decoder.GetComponentInformation(encoded, precisions, token);
        var aliased = new int[information.SampleCount + encoded.Length];
        var output = MemoryMarshal.AsBytes(aliased.AsSpan());
        encoded.AsSpan().CopyTo(output);
        await Assert.That(() => Jpeg2000Decoder.DecodeComponents(MemoryMarshal.AsBytes(aliased.AsSpan())[..encoded.Length], aliased, token)).Throws<ArgumentException>();
        await Assert.That(() => Jpeg2000Decoder.GetComponentInformation(encoded, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.DecodeComponents(encoded, [], token)).Throws<ArgumentOutOfRangeException>();
        encoded[PrecisionOffset] = UnsupportedPrecision;
        await Assert.That(() => Jpeg2000Decoder.DecodeComponents(encoded, aliased, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects code-blocks above the supported coefficient depth.</summary>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <returns>The depth rejection assertion.</returns>
    [Test]
    public async Task DecodeBlock_ExcessSignificantPlanes_DoesNotWrap(CancellationToken token)
    {
        const int SignificantPlanes = Jpeg2000Block.MaximumWideBitPlanes + 1;
        var band = new Jpeg2000TileBand(0, 0, 1, 1, Jpeg2000Tile.BandKind.Low, new(SignificantPlanes, 0), default);
        var packet = new Jpeg2000Packet(0, 1, 1, SignificantPlanes);
        var samples = new int[1];
        await Assert.That(() => Jpeg2000Block.Decode([0], packet, band, samples, 1, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rounds irreversible unsigned planes after applying the level shift, as for packed display samples.</summary>
    /// <param name="token">Cancels writing the component samples.</param>
    /// <returns>The sample rounding checks.</returns>
    [Test]
    public async Task WriteComponent_UnsignedLossyTies_MatchPackedRounding(CancellationToken token)
    {
        const int Samples = 5;
        const float NearTie = 0.500001F;
        var size = new ImageSize(Samples, 1);
        Span<float> coefficients = stackalloc float[Samples];
        coefficients.Fill(NearTie);
        Span<Jpeg2000SamplePrecision> precision = [new(Jpeg2000SamplePrecision.ByteBits, false)];
        var output = new int[Samples];
        Jpeg2000ComponentPixels.Write(coefficients, size, false, new(output, size, precision, 0), token);
        var packed = (int)Jpeg2000Pixels.Unsigned(NearTie);
        await Assert.That(output.AsSpan().ContainsAnyExcept(packed)).IsFalse();
    }

    /// <summary>Checks native component inversion on streams whose COD marks three transformed planes.</summary>
    /// <param name="lossy">Whether to use the irreversible transform and sample arithmetic.</param>
    /// <param name="token">Cancels coding and decoding.</param>
    /// <returns>The reconstructed component comparison.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeComponents_ColorTransform_MatchesRenderedSamples(bool lossy, CancellationToken token)
    {
        const int Width = 21;
        const int Height = 13;
        const int ColorTransformOffset = sizeof(uint) + sizeof(uint);
        const int Channels = Jpeg2000Header.ColorComponents;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Width).NextBytes(pixels);
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { QuantizationStep = lossy ? 1F : 0F };
        Jpeg2000Encoder.EncodeCodestream(pixels, size, options, writer, token);
        var encoded = writer.WrittenSpan.ToArray();
        var sizeHeader = Jpeg2000Header.ReadSize(encoded);
        encoded[Jpeg2000PrecinctInput.FindCoding(encoded, sizeHeader.Position) + ColorTransformOffset] = 1;
        var native = new int[Width * Height * Channels];
        var redGreenBlueAlpha = new byte[pixels.Length];
        _ = Jpeg2000Decoder.DecodeComponents(encoded, native, token);
        _ = ImageDecoders.Decode(encoded, redGreenBlueAlpha, token);
        await Assert.That(MatchesPacked(native, redGreenBlueAlpha, Channels)).IsTrue();
    }

    /// <summary>Checks the fast path for zero coefficients and validates bounds on the public layout record.</summary>
    /// <param name="token">Cancels coding and decoding.</param>
    /// <returns>The midpoint fill and overflow checks.</returns>
    [Test]
    public async Task DecodeComponents_EmptyTile_FillsNativeMidpoints(CancellationToken token)
    {
        const int Width = 12;
        const int Height = 5;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(Midpoint);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeJp2(pixels, size, writer, token);
        var native = new int[pixels.Length];
        var information = Jpeg2000Decoder.DecodeComponents(writer.WrittenSpan, native, token);
        await Assert.That(information.SampleCount).IsEqualTo(pixels.Length);
        await Assert.That(native.AsSpan().ContainsAnyExcept(Midpoint)).IsFalse();
        var tooLarge = new Jpeg2000ComponentInformation(new(int.MaxValue, int.MaxValue), 1);
        await Assert.That(() => tooLarge.SampleCount).Throws<InvalidDataException>();
    }

    /// <summary>Exercises several generated layouts, including multi-tile reversible and irreversible output.</summary>
    /// <param name="token">Cancels the generated coding cases.</param>
    [Test]
    public void DecodeComponents_GeneratedTiles_MatchPackedReference(CancellationToken token)
    {
        const int Cases = 80;
        const int Maximum = 69;
        var dimensions = Gen.Select(Gen.Int[1, Maximum], Gen.Int[1, Maximum], static (width, height) => new ImageSize(width, height));
        Gen.Select(dimensions, Gen.Bool, Gen.Int, static (size, lossy, seed) => new Sample(size, lossy, seed))
            .Sample(sample => CheckGeneratedTiles(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Compares all native samples against the rendered channel projection.</summary>
    /// <param name="sample">The generated tile case.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether component values agree with the rendered result.</returns>
    private static bool CheckGeneratedTiles(Sample sample, CancellationToken token)
    {
        const int Layers = 2;
        const int Levels = 2;
        const int Tile = 16;
        const int Channels = ImageSize.PixelBytes;
        var (size, lossy, seed) = sample;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(pixels);
        pixels[Channels - 1] = 0;
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeJp2(pixels, size, new Jpeg2000EncodingOptions(Levels, new(Tile, Tile), default, Layers, lossy ? 1F : 0F), writer, token);
        var packed = new byte[pixels.Length];
        var native = new int[pixels.Length];
        _ = ImageDecoders.Decode(writer.WrittenMemory, packed, token);
        return Jpeg2000Decoder.DecodeComponents(writer.WrittenSpan, native, token).Components == Channels && MatchesPacked(native, packed, Channels);
    }

    /// <summary>Checks sample values without changing the stored order or precision of a plane.</summary>
    /// <param name="planes">The native samples.</param>
    /// <param name="packed">The same image packed as RGBA.</param>
    /// <param name="components">The number of native sample planes.</param>
    /// <returns>Whether every plane agrees with its corresponding packed channel.</returns>
    private static bool MatchesPacked(ReadOnlySpan<int> planes, ReadOnlySpan<byte> packed, int components)
    {
        const int GrayAndAlpha = 2;
        var area = packed.Length / ImageSize.PixelBytes;
        for (var component = 0; component < components; component++)
        {
            var channel = components == GrayAndAlpha && component == 1 ? ImageSize.PixelBytes - 1 : component;
            for (var index = 0; index < area; index++)
            {
                if (planes[(component * area) + index] != packed[(index * ImageSize.PixelBytes) + channel])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets the path of a restored image test asset.</summary>
    /// <param name="name">The image fixture file name.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>A generated image geometry, transform and sample sequence.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Lossy">Whether to use the irreversible transform.</param>
    /// <param name="Seed">The sample sequence.</param>
    private readonly record struct Sample(ImageSize Size, bool Lossy, int Seed);
}
