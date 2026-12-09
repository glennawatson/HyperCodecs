// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks native component decoding at lower wavelet resolutions.</summary>
public sealed class Jpeg2000ReducedSamplesTests
{
    /// <summary>The grayscale reference at its original resolution.</summary>
    private const string Reference = "image-jpeg2000.j2k";

    /// <summary>The midpoint of an empty unsigned eight-bit component.</summary>
    private const int Midpoint = 128;

    /// <summary>Checks that partial synthesis produces low-pass samples rather than decimating displayed pixels.</summary>
    /// <param name="layers">The number of quality layers in the stream.</param>
    /// <param name="token">Cancels writing and reading the image.</param>
    /// <returns>The geometry and exact low-pass sample assertions.</returns>
    [Test]
    [Arguments((ushort)1)]
    [Arguments((ushort)2)]
    public async Task DecodeReduced_Checkerboard_UsesLowPassSamples(ushort layers, CancellationToken token)
    {
        const int Side = 32;
        const int HalfSide = Side / 2;
        const byte Base = 96;
        const int HorizontalHigh = 16;
        const int VerticalHigh = 24;
        const int Expected = Base + ((HorizontalHigh + VerticalHigh) / 2);
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var value = (byte)(Base + ((x & 1) * HorizontalHigh) + ((y & 1) * VerticalHigh));
                pixels.AsSpan(((y * Side) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes).Fill(value);
            }
        }

        var output = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = 1, QualityLayers = layers };
        Jpeg2000Encoder.EncodeJp2(pixels, size, options, output, token);
        var samples = new int[HalfSide * HalfSide * ImageSize.PixelBytes];
        var layout = Jpeg2000Decoder.DecodeComponents(output.WrittenSpan, samples, 1, token);
        await Assert.That(layout.Size).IsEqualTo(new(HalfSide, HalfSide));
        await Assert.That(samples.AsSpan().ContainsAnyExcept(Expected)).IsFalse();
    }

    /// <summary>Checks reduced tile placement from nonzero image and tile origins.</summary>
    /// <param name="token">Cancels fixture loading and reconstruction.</param>
    /// <returns>The independent low-band and surrounding empty tile assertions.</returns>
    [Test]
    public async Task DecodeReduced_OddOrigin_UsesLowerReferenceGrid(CancellationToken token)
    {
        const int Across = 2;
        const int Down = 3;
        const int Sentinel = -37;
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", Reference);
        var source = await File.ReadAllBytesAsync(path, token);
        var expected = ImageDecoders.Load(source, token);
        var tiled = Jpeg2000TileInput.Build(source, new(Across, Down), wavelet: true, empty: false, token);
        Span<Jpeg2000SamplePrecision> precision = stackalloc Jpeg2000SamplePrecision[1];
        var layout = Jpeg2000Decoder.GetComponentInformation(tiled.Data, precision, 1, token);
        var samples = new int[layout.SampleCount + 1];
        samples[^1] = Sentinel;
        var actual = Jpeg2000Decoder.DecodeComponents(tiled.Data, samples, 1, token);
        await Assert.That(actual).IsEqualTo(new(new(expected.Size.Width * Across, expected.Size.Height * Down), 1));
        await Assert.That(MatchesTopLeftTile(samples, actual.Size, expected)).IsTrue();
        await Assert.That(samples[^1]).IsEqualTo(Sentinel);
        await Assert.That(() => Jpeg2000Decoder.DecodeComponents(tiled.Data.AsSpan(0, tiled.Data.Length - 1), samples, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects negative, unsupported and unavailable resolutions, and undersized output.</summary>
    /// <param name="token">Cancels fixture loading and parsing.</param>
    /// <returns>The argument assertions.</returns>
    [Test]
    public async Task DecodeReduced_InvalidReduction_RejectsIt(CancellationToken token)
    {
        const int EmptyResolution = 2;
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", Reference);
        var source = await File.ReadAllBytesAsync(path, token);
        var precision = new Jpeg2000SamplePrecision[1];
        var information = Jpeg2000Decoder.GetComponentInformation(source, precision, 1, token);
        var samples = new int[information.SampleCount];
        await Assert.That(() => Jpeg2000Decoder.GetComponentInformation(source, precision, -1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.GetComponentInformation(source, precision, int.MaxValue, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.DecodeComponents(source, [], 0, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.DecodeComponents(source, samples, 1, token)).Throws<ArgumentOutOfRangeException>();
        var tiled = Jpeg2000TileInput.Build(source, new(1, 1), wavelet: true, empty: true, token);
        await Assert.That(() => Jpeg2000Decoder.GetComponentInformation(tiled.Data, precision, EmptyResolution, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks clipped tiles, including high-resolution tiles with no samples on the lower grid.</summary>
    /// <param name="token">Cancels the generated tile cases.</param>
    [Test]
    public void DecodeReduced_GeneratedConstantTiles_KeepTheirLowerGridCoordinates(CancellationToken token)
    {
        const int Cases = 100;
        const int Limit = 19;
        const int TileLimit = 9;
        const int MaximumReduction = 2;
        var dimensions = Gen.Select(Gen.Int[1, Limit], Gen.Int[1, Limit], static (width, height) => new ImageSize(width, height));
        Gen.Select(dimensions, Gen.Int[1, TileLimit], Gen.Int[1, MaximumReduction], Gen.Bool, static (size, tile, reduction, layered) => new Case(size, tile, reduction, layered))
            .Sample(sample => CheckGeneratedTiles(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks each reduced tile sample against the value of its original constant tile.</summary>
    /// <param name="sample">The generated image and tile layout.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether every output sample belongs to the expected tile.</returns>
    private static bool CheckGeneratedTiles(Case sample, CancellationToken token)
    {
        const ushort LayerCount = 2;
        var (size, tile, reduction, layered) = sample;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                pixels.AsSpan(((y * size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes).Fill(TileValue(x, y, tile));
            }
        }

        var output = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(tile, tile), DecompositionLevels = reduction, QualityLayers = layered ? LayerCount : (ushort)1 };
        Jpeg2000Encoder.EncodeJp2(pixels, size, options, output, token);
        Span<Jpeg2000SamplePrecision> precisions = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumComponents];
        var layout = Jpeg2000Decoder.GetComponentInformation(output.WrittenSpan, precisions, reduction, token);
        var reduced = layout.Size;
        var samples = new int[layout.SampleCount];
        _ = Jpeg2000Decoder.DecodeComponents(output.WrittenSpan, samples, reduction, token);
        return MatchesTileGrid(samples, reduced, tile, reduction);
    }

    /// <summary>Checks all planes against the lower grid's coordinates.</summary>
    /// <param name="samples">The reconstructed samples.</param>
    /// <param name="size">The lower grid dimensions.</param>
    /// <param name="tile">The original tile side length.</param>
    /// <param name="reduction">The count of omitted resolutions.</param>
    /// <returns>Whether all values match their tile's constant.</returns>
    private static bool MatchesTileGrid(ReadOnlySpan<int> samples, ImageSize size, int tile, int reduction)
    {
        var area = size.Width * size.Height;
        for (var index = 0; index < samples.Length; index++)
        {
            var at = index % area;
            var expected = TileValue((at % size.Width) << reduction, (at / size.Width) << reduction, tile);
            if (samples[index] != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Assigns a deterministic constant to one full-resolution tile.</summary>
    /// <param name="x">The full-resolution column.</param>
    /// <param name="y">The full-resolution row.</param>
    /// <param name="tile">The tile side length.</param>
    /// <returns>The sample shared by the whole tile.</returns>
    private static byte TileValue(int x, int y, int tile)
    {
        const int RowMultiplier = 11;
        return (byte)((x / tile) + ((y / tile) * RowMultiplier));
    }

    /// <summary>Checks that the known original low band lands at the reduced grid origin.</summary>
    /// <param name="samples">The reconstructed grayscale plane.</param>
    /// <param name="size">The reduced image dimensions.</param>
    /// <param name="expected">The original low-band image as RGBA8.</param>
    /// <returns>Whether the first tile and adjacent empty tiles match.</returns>
    private static bool MatchesTopLeftTile(ReadOnlySpan<int> samples, ImageSize size, RedGreenBlueAlphaImage expected)
    {
        var pixels = expected.Pixels.Span;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var value = y >= expected.Size.Height || x >= expected.Size.Width
                    ? Midpoint
                    : pixels[((y * expected.Size.Width) + x) * ImageSize.PixelBytes];
                if (samples[(y * size.Width) + x] != value)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>A generated image, nominal tile side and wavelet reduction.</summary>
    /// <param name="Size">The original dimensions.</param>
    /// <param name="Tile">The tile side length.</param>
    /// <param name="Reduction">The number of discarded resolutions.</param>
    /// <param name="Layered">Whether to divide code-blocks into two quality layers.</param>
    private readonly record struct Case(ImageSize Size, int Tile, int Reduction, bool Layered);
}
