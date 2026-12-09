// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the tiled JPEG 2000 decoder's grid geometry and marker bounds.</summary>
public sealed class Jpeg2000TileTests
{
    /// <summary>An original grayscale image with a single code-block.</summary>
    private const string SourceFile = "image-jpeg2000.j2k";

    /// <summary>The unsigned sample corresponding to an empty signed coefficient plane.</summary>
    private const byte Midpoint = 128;

    /// <summary>A byte outside the writable part of the image.</summary>
    private const byte Guard = 0x98;

    /// <summary>The distance to Isot from SOT.</summary>
    private const int IndexOffset = sizeof(uint);

    /// <summary>The number of tiles per side used for the reverse-order and mutation checks.</summary>
    private const int GridSide = 2;

    /// <summary>Gets the reference grid used for reverse-order and mutation checks.</summary>
    private static ImageSize TileGrid => new(GridSide, GridSide);

    /// <summary>Checks raster placement when physical tiles arrive in reverse order and Psot is zero on the last part.</summary>
    /// <param name="wavelet">Whether to exercise odd-phase synthesis from an extra resolution.</param>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after verifying the canvas pixels.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeTiles_UsesRasterIndicesAndReferenceGridPhase(bool wavelet, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileInput.Build(original, TileGrid, wavelet, empty: false, token);
        var reference = ImageDecoders.Load(original, token);
        var pixels = new byte[sample.Size.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = Guard;

        await Assert.That(ImageDecoders.GetSize(sample.Data, token)).IsEqualTo(sample.Size);
        await Assert.That(ImageDecoders.Decode(sample.Data, pixels, token)).IsEqualTo(sample.Size);
        await Assert.That(MatchesCanvas(pixels, sample, reference, wavelet, token)).IsTrue();
        await Assert.That(pixels[^1]).IsEqualTo(Guard);
    }

    /// <summary>Checks that a grid beyond the stack coverage map decodes through the pool.</summary>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes after checking the image.</returns>
    [Test]
    public async Task DecodeTiles_CoverageMapCanUsePool(CancellationToken token)
    {
        const int Columns = 67;
        const int Rows = 39;
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileInput.Build(original, new(Columns, Rows), wavelet: false, empty: true, token);
        var result = ImageDecoders.Load(sample.Data, token);
        await Assert.That(result.Size).IsEqualTo(new(Columns, Rows));
        await Assert.That(MatchesCanvas(result.Pixels.Span, sample with { TileSize = default }, result, wavelet: false, token)).IsTrue();
    }

    /// <summary>Rejects duplicate and out-of-grid SOT tile numbers.</summary>
    /// <param name="duplicate">Whether to reuse the first index instead of exceeding the SIZ layout.</param>
    /// <param name="token">Cancels reading or decoding.</param>
    /// <returns>A task that completes once the decoder rejects the number.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodeTiles_RejectsInvalidTileIndex(bool duplicate, CancellationToken token)
    {
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileInput.Build(original, TileGrid, wavelet: true, empty: false, token);
        var firstIndex = BinaryPrimitives.ReadUInt16BigEndian(sample.Data.AsSpan(sample.FirstTile + IndexOffset));
        BinaryPrimitives.WriteUInt16BigEndian(sample.Data.AsSpan(sample.SecondTile + IndexOffset), duplicate ? firstIndex : ushort.MaxValue);

        await Assert.That(() => ImageDecoders.Load(sample.Data, token)).Throws<InvalidDataException>();
    }

    /// <summary>Exercises bounded tile-part headers and lengths with deterministic byte mutations.</summary>
    /// <param name="token">Cancels reading or fuzzing.</param>
    /// <returns>A task that completes once all mutations have been checked.</returns>
    [Test]
    public async Task MutatedTileParts_NeverWriteOutsideTheCanvas(CancellationToken token)
    {
        const int Trials = 128;
        const int MarkerBytes = 14;
        const string Seed = "0N0XIzNsQ0O2";
        var original = await ReadFixtureAsync(token);
        var sample = Jpeg2000TileInput.Build(original, TileGrid, wavelet: true, empty: false, token);
        var encoded = new byte[sample.Data.Length];
        var pixels = new byte[sample.Size.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = Guard;
        Gen.Select(Gen.Int[sample.FirstTile, sample.SecondTile + MarkerBytes - 1], Gen.Byte[1, byte.MaxValue], static (offset, mask) => new Mutation(offset, mask))
            .Sample(mutation => CheckMutation(sample, encoded, pixels, mutation, token), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Checks whether one mutated tile marker either decodes safely or is rejected.</summary>
    /// <param name="sample">The unmodified tile grid.</param>
    /// <param name="encoded">A scratch copy of the codestream.</param>
    /// <param name="pixels">The guarded pixel buffer.</param>
    /// <param name="mutation">The byte to change and its mask.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the output guard was untouched and any result retained the dimensions.</returns>
    private static bool CheckMutation(in Jpeg2000TileInputSample sample, byte[] encoded, byte[] pixels, Mutation mutation, CancellationToken token)
    {
        sample.Data.CopyTo(encoded, 0);
        encoded[mutation.Offset] ^= mutation.Mask;
        try
        {
            return ImageDecoders.Decode(encoded, pixels, token) == sample.Size && pixels[^1] == Guard;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return pixels[^1] == Guard;
        }
    }

    /// <summary>Compares each output pixel with either the isolated original tile or the empty background.</summary>
    /// <param name="pixels">The decoded canvas.</param>
    /// <param name="sample">The complete and tile-zero dimensions.</param>
    /// <param name="original">The decoded low-pass band.</param>
    /// <param name="wavelet">Whether to apply the independent low-only synthesis.</param>
    /// <param name="token">Cancels pixel comparisons.</param>
    /// <returns>Whether the entire image matches.</returns>
    private static bool MatchesCanvas(ReadOnlySpan<byte> pixels, in Jpeg2000TileInputSample sample, RedGreenBlueAlphaImage original, bool wavelet, CancellationToken token)
    {
        for (var y = 0; y < sample.Size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (var x = 0; x < sample.Size.Width; x++)
            {
                var sampleValue = x < sample.TileSize.Width && y < sample.TileSize.Height ? ExpectedGray(original, x, y, wavelet) : Midpoint;
                var pixel = pixels.Slice(((y * sample.Size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                if (!pixel.SequenceEqual([sampleValue, sampleValue, sampleValue, byte.MaxValue]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Synthesizes a pixel from only the even-coordinate low-pass samples, with no update needed.</summary>
    /// <param name="image">The low-pass grayscale image.</param>
    /// <param name="x">The tile-relative column.</param>
    /// <param name="y">The tile-relative row.</param>
    /// <param name="wavelet">Whether the tile starts on an odd coordinate and needs synthesis.</param>
    /// <returns>The expected byte value.</returns>
    private static byte ExpectedGray(RedGreenBlueAlphaImage image, int x, int y, bool wavelet)
    {
        if (!wavelet)
        {
            return Gray(image, x, y);
        }

        var left = Math.Max(0, (x - 1) >> 1);
        var top = Math.Max(0, (y - 1) >> 1);
        var upper = (Gray(image, left, top) + Gray(image, x >> 1, top)) >> 1;
        var lower = (Gray(image, left, y >> 1) + Gray(image, x >> 1, y >> 1)) >> 1;
        return (byte)((upper + lower) >> 1);
    }

    /// <summary>Reads one stored grayscale sample from an RGBA image.</summary>
    /// <param name="image">The source image.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The sample value.</returns>
    private static byte Gray(RedGreenBlueAlphaImage image, int x, int y) => image.Pixels.Span[((y * image.Size.Width) + x) * ImageSize.PixelBytes];

    /// <summary>Reads the released zero-decomposition source fixture.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The complete codestream.</returns>
    private static Task<byte[]> ReadFixtureAsync(CancellationToken token) => File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", SourceFile), token);

    /// <summary>A one-byte perturbation to a tile-part header.</summary>
    /// <param name="Offset">The byte position.</param>
    /// <param name="Mask">The bits to flip.</param>
    private readonly record struct Mutation(int Offset, byte Mask);
}
