// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks bounded generated GIF rasters and unrepresentable palette indices.</summary>
public sealed class GifEncoderFuzzTests
{
    /// <summary>The repeatable CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of cases per property.</summary>
    private const int Samples = 80;

    /// <summary>The largest width, spanning image-data sub-block boundaries.</summary>
    private const int MaximumWidth = 263;

    /// <summary>The largest number of rows in a generated image.</summary>
    private const int MaximumHeight = 11;

    /// <summary>Compares both encoding entry points with an independent palette expansion.</summary>
    /// <param name="cancellationToken">Cancels sampling and codec work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedPalettesAndShapes_Roundtrips(CancellationToken cancellationToken)
    {
        var generated = Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[1, MaximumHeight],
            Gen.Int[1, GifColours.MaximumColours],
            Gen.Int,
            static (width, height, colours, seed) => new RasterCase(new(width, height), colours, (seed & 1) != 0, seed));
        await generated.SampleAsync(image => AssertRoundtripAsync(image, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks an undefined palette index never writes bytes, regardless of its position.</summary>
    /// <param name="cancellationToken">Cancels sampling and validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeIndexed_MutatedIndex_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        const int Width = MaximumWidth;
        var generated = Gen.Select(Gen.Int[0, Width - 1], Gen.Int[1, byte.MaxValue], static (offset, count) => new IndexCase(offset, count));
        await generated.SampleAsync(sample => AssertRejectionAsync(sample, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Encodes a generated image with both source layouts and checks all pixels.</summary>
    /// <param name="image">The bounded dimensions and palette configuration.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertRoundtripAsync(RasterCase image, CancellationToken cancellationToken)
    {
        var indices = new byte[image.Size.Width * image.Size.Height];
        var palette = new byte[image.Colours * GifColours.EntryBytes];
        var pixels = new byte[image.Size.RedGreenBlueAlphaByteCount];
        var transparent = image.Transparency ? image.Colours - 1 : -1;
        WriteRaster(image, transparent, palette, indices, pixels);
        var output = new ArrayBufferWriter<byte>();
        var decoded = new byte[pixels.Length];
        GifEncoder.EncodeIndexed(indices, palette, transparent, image.Size, output, cancellationToken);
        await Assert.That(GifImage.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(image.Size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
        await Assert.That(MatchesNativePixels(output.WrittenSpan, palette, indices, transparent, cancellationToken)).IsTrue();

        output.ResetWrittenCount();
        decoded.AsSpan().Fill(byte.MaxValue);
        GifEncoder.Encode(pixels, image.Size, output, cancellationToken);
        await Assert.That(GifImage.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(image.Size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks import pixel values using the original RGB table independently of playback.</summary>
    /// <param name="source">The encoded GIF.</param>
    /// <param name="palette">The source RGB palette.</param>
    /// <param name="indices">The original palette indices.</param>
    /// <param name="transparent">The transparent index, or -1.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every decoded channel matches the input.</returns>
    private static bool MatchesNativePixels(ReadOnlySpan<byte> source, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> indices, int transparent, CancellationToken cancellationToken)
    {
        var image = GifImages.OpenFirstImage(source, cancellationToken);
        if (image.IsOpaque)
        {
            var redGreenBlue = new byte[image.RedGreenBlue24ByteCount];
            image.DecodeRedGreenBlue24(redGreenBlue, cancellationToken);
            return MatchesRedGreenBlue(redGreenBlue, palette, indices);
        }

        var blueGreenRedAlpha = new byte[image.Size.RedGreenBlueAlphaByteCount];
        image.DecodeBlueGreenRedAlpha32(blueGreenRedAlpha, cancellationToken);
        return MatchesBlueGreenRedAlpha(blueGreenRedAlpha, palette, indices, transparent);
    }

    /// <summary>Compares packed RGB bytes with the original palette entries.</summary>
    /// <param name="redGreenBlue">The decoded bytes.</param>
    /// <param name="palette">The source palette.</param>
    /// <param name="indices">The original palette indices.</param>
    /// <returns>Whether the opaque colour of every pixel matches.</returns>
    private static bool MatchesRedGreenBlue(ReadOnlySpan<byte> redGreenBlue, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> indices)
    {
        foreach (var index in indices)
        {
            var colour = palette.Slice(index * GifColours.EntryBytes, GifColours.EntryBytes);
            if (!redGreenBlue[..GifColours.EntryBytes].SequenceEqual(colour))
            {
                return false;
            }

            redGreenBlue = redGreenBlue[GifColours.EntryBytes..];
        }

        return true;
    }

    /// <summary>Compares straight BGRA pixels with the source palette and transparency index.</summary>
    /// <param name="blueGreenRedAlpha">The decoded bytes.</param>
    /// <param name="palette">The source palette.</param>
    /// <param name="indices">The original palette indices.</param>
    /// <param name="transparent">The transparent palette entry, or -1.</param>
    /// <returns>Whether each colour and alpha value matches.</returns>
    private static bool MatchesBlueGreenRedAlpha(ReadOnlySpan<byte> blueGreenRedAlpha, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> indices, int transparent)
    {
        const int LastColour = GifColours.EntryBytes - 1;
        foreach (var index in indices)
        {
            var colour = palette[(index * GifColours.EntryBytes)..];
            if (blueGreenRedAlpha[0] != colour[LastColour] || blueGreenRedAlpha[1] != colour[1] || blueGreenRedAlpha[LastColour] != colour[0]
                || blueGreenRedAlpha[GifColours.EntryBytes] != (index == transparent ? (byte)0 : byte.MaxValue))
            {
                return false;
            }

            blueGreenRedAlpha = blueGreenRedAlpha[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Creates a unique palette, its generated indices and their expected RGBA expansion.</summary>
    /// <param name="image">The dimensions, palette size and random seed.</param>
    /// <param name="transparent">The transparent index, or -1.</param>
    /// <param name="palette">The RGB colour table to fill.</param>
    /// <param name="indices">The byte raster to fill.</param>
    /// <param name="pixels">The expected visible colour for each pixel.</param>
    private static void WriteRaster(RasterCase image, int transparent, Span<byte> palette, Span<byte> indices, Span<byte> pixels)
    {
        for (var index = 0; index < image.Colours; index++)
        {
            palette[index * GifColours.EntryBytes] = (byte)index;
            palette[(index * GifColours.EntryBytes) + 1] = (byte)image.Seed;
        }

        var random = new SeededRandom(image.Seed);
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            var index = random.Next(image.Colours);
            indices[pixel] = (byte)index;
            if (index == transparent)
            {
                continue;
            }

            var offset = pixel * ImageSize.PixelBytes;
            palette.Slice(index * GifColours.EntryBytes, GifColours.EntryBytes).CopyTo(pixels[offset..]);
            pixels[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }
    }

    /// <summary>Checks the writer does not commit bytes when an index exceeds the palette.</summary>
    /// <param name="sample">The location and value of the invalid index.</param>
    /// <param name="cancellationToken">Cancels index validation.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertRejectionAsync(IndexCase sample, CancellationToken cancellationToken)
    {
        var palette = new byte[sample.Colours * GifColours.EntryBytes];
        var indices = new byte[MaximumWidth];
        indices[sample.Offset] = (byte)sample.Colours;
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => GifEncoder.EncodeIndexed(indices, palette, -1, new(MaximumWidth, 1), output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>A bounded generated image.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Colours">The number of palette entries.</param>
    /// <param name="Transparency">Whether the last palette entry is transparent.</param>
    /// <param name="Seed">The index pattern seed.</param>
    private readonly record struct RasterCase(ImageSize Size, int Colours, bool Transparency, int Seed);

    /// <summary>An index that references the first entry outside its palette.</summary>
    /// <param name="Offset">The location in the row.</param>
    /// <param name="Colours">The palette length.</param>
    private readonly record struct IndexCase(int Offset, int Colours);
}
