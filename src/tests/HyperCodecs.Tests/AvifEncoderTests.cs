// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks AVIF container structure and lossless monochrome coding.</summary>
public sealed class AvifEncoderTests
{
    /// <summary>The largest palette block exponent generated in the property test.</summary>
    private const int LargestExponent = 3;

    /// <summary>The fixed iteration count for each generated property.</summary>
    private const int Cases = 64;

    /// <summary>The reproducible CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Gets the expected file-type box from the AVIF v1.2 Baseline Profile brand list.</summary>
    private static ReadOnlySpan<byte> FileType =>
    [
        0x00, 0x00, 0x00, 0x20, 0x66, 0x74, 0x79, 0x70,
        0x61, 0x76, 0x69, 0x66, 0x00, 0x00, 0x00, 0x00,
        0x61, 0x76, 0x69, 0x66, 0x6D, 0x69, 0x66, 0x31,
        0x6D, 0x69, 0x61, 0x66, 0x4D, 0x41, 0x31, 0x42,
    ];

    /// <summary>Gets the AV1 §5.5 sequence OBU for a 16 by 16 full-range eight-bit monochrome frame.</summary>
    private static ReadOnlySpan<byte> SequenceHeader => [0x0A, 0x06, 0x18, 0x15, 0x4F, 0x3C, 0x05, 0x40];

    /// <summary>Checks the first box and a uniform white frame surviving the encode and decode path.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WhiteFrame_WritesExpectedBrandsAndPixels(CancellationToken cancellationToken)
    {
        const int Side = Av1StillHeaderWriter.MinimumLevelDimension;
        var writer = new ArrayBufferWriter<byte>();
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        AvifEncoder.Encode(pixels, size, writer, cancellationToken);

        await Assert.That(writer.WrittenSpan[..FileType.Length].SequenceEqual(FileType)).IsTrue();
        var packet = new byte[AvifImages.GetPrimaryAv1ByteCount(writer.WrittenSpan, cancellationToken)];
        _ = AvifImages.CopyPrimaryAv1(writer.WrittenSpan, packet, cancellationToken);
        await Assert.That(packet.AsSpan(0, SequenceHeader.Length).SequenceEqual(SequenceHeader)).IsTrue();
        var decoded = new byte[pixels.Length];
        await Assert.That(ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks a short arithmetic sequence directly against the interval and marker in AV1 §8.2.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Finish_ThreeEquiprobableSymbols_WritesExpectedArithmeticByte()
    {
        const int Bits = 3;
        const int Symbols = 0b101;
        const byte Expected = 0xB0;
        var output = new byte[1];
        var writer = new Av1SymbolWriter(output);
        writer.WriteLiteral(Symbols, Bits);
        await Assert.That(writer.Finish()).IsEqualTo(output.Length);
        await Assert.That(output[0]).IsEqualTo(Expected);
    }

    /// <summary>Checks round trips of opaque binary palettes, including blocks with padded edges.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous property test.</returns>
    [Test]
    public Task Encode_GeneratedMonochromeFrames_PreserveAllSamples(CancellationToken cancellationToken) =>
        Gen.Int[1, LargestExponent]
            .SelectMany(GenerateSize)
            .SelectMany(static size => Gen.Select(
                Gen.Byte,
                Gen.Byte,
                Gen.Bool.Array[size.Width * size.Height],
                (first, second, indices) => new PaletteSample(size, MakePixels(first, second, indices))))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Checks arbitrary maps for every larger standard luma palette, including near-white deltas.</summary>
    /// <param name="colors">The exact number of distinct target luma values.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The pending property test.</returns>
    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    public Task Encode_GeneratedLargerPalettes_PreserveAllSamples(int colors, CancellationToken cancellationToken) =>
        Gen.Int[1, LargestExponent]
            .SelectMany(GenerateSize)
            .SelectMany(size => Gen.Select(
                Gen.Int[1, byte.MaxValue / (colors - 1)],
                Gen.Byte.Array[size.Width * size.Height],
                (delta, indices) => new PaletteSample(size, MakePalettePixels(colors, delta, indices))))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Rejects a ninth opaque grayscale value before committing the AVIF container.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending test.</returns>
    [Test]
    public async Task Encode_NineGrays_RejectsWithoutOutput(CancellationToken cancellationToken)
    {
        const int Side = Av1StillHeaderWriter.MinimumLevelDimension;
        var size = new ImageSize(Side, Side);
        var pixels = MakePalettePixels(Av1Palette.MaximumColors + 1, 1, new byte[size.Width * size.Height]);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => AvifEncoder.Encode(pixels, size, writer, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that arbitrary nonopaque samples are rejected before writing any file bytes.</summary>
    /// <param name="cancellationToken">Cancels the property test.</param>
    /// <returns>A task representing the asynchronous property test.</returns>
    [Test]
    public Task Encode_GeneratedTransparency_RejectsWithoutOutput(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Byte[0, byte.MaxValue - 1], static (luma, alpha) => new PixelSample(luma, alpha))
            .SampleAsync(sample => AssertRejectsTransparencyAsync(sample, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Checks exact grid pixels when a direct AV1 prediction block cannot hold the raster.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(15, 16)]
    [Arguments(16, 15)]
    [Arguments(17, 16)]
    [Arguments(65, 64)]
    [Arguments(64, 65)]
    [Arguments(131, 129)]
    public async Task Encode_GridDimensions_PreservePixelsAndClipEdges(int width, int height, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var size = new ImageSize(width, height);
        var pixels = MakeGridPixels(size);
        AvifEncoder.Encode(pixels, size, writer, cancellationToken);

        await Assert.That(AvifImages.GetSize(writer.WrittenSpan, cancellationToken)).IsEqualTo(size);
        await Assert.That(() => AvifImages.GetPrimaryAv1ByteCount(writer.WrittenSpan, cancellationToken)).Throws<NotSupportedException>();
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks that repeated references reconstruct the same tile in the listed positions.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_GridWithRepeatedItem_ReusesTheReferencedTile(CancellationToken cancellationToken)
    {
        const int Side = AvifGridLayout.TileSide;
        var size = new ImageSize(Side + Side, Side);
        var encoded = EncodeGrid(size, cancellationToken);
        var references = encoded.AsSpan(FindGridReferences(encoded));
        references[..sizeof(ushort)].CopyTo(references[sizeof(ushort)..]);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(encoded, decoded, cancellationToken);

        const int TileRowBytes = Side * ImageSize.PixelBytes;
        for (var row = 0; row < size.Height; row++)
        {
            var offset = row * (TileRowBytes + TileRowBytes);
            await Assert.That(decoded.AsSpan(offset, TileRowBytes).SequenceEqual(decoded.AsSpan(offset + TileRowBytes, TileRowBytes))).IsTrue();
        }
    }

    /// <summary>Checks that malformed generated reference lists do not reach tile output.</summary>
    /// <param name="cancellationToken">Cancels the property test.</param>
    /// <returns>The pending property test.</returns>
    [Test]
    public Task Decode_GridWithIncorrectReferenceCount_LeavesOutputUntouched(CancellationToken cancellationToken)
    {
        const int Side = AvifGridLayout.TileSide;
        const int RealCount = 2;
        var size = new ImageSize(Side + 1, Side);
        var encoded = EncodeGrid(size, cancellationToken);
        var referenceCountOffset = FindGridReferences(encoded) - sizeof(ushort);
        return Gen.Int[0, ushort.MaxValue].Where(static count => count != RealCount)
            .SampleAsync(count => AssertInvalidGridAsync(encoded, size, referenceCountOffset, (ushort)count, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that scalar and vector mapping agree across a vector group and a scalar tail.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MapRow_VectorAndScalarKernels_ProduceIdenticalIndices()
    {
        var choices = new bool[Vector128<byte>.Count + 1];
        for (var index = 0; index < choices.Length; index++)
        {
            choices[index] = (index & 1) != 0;
        }

        var packed = MakePixels(0, byte.MaxValue, choices);
        var pixels = MemoryMarshal.Cast<byte, uint>(packed.AsSpan());
        var fallback = new byte[pixels.Length];
        var accelerated = new byte[packed.Length / ImageSize.PixelBytes];
        Av1PaletteInput.MapRow(pixels, pixels[0], fallback, vectorize: false);
        Av1PaletteInput.MapRow(pixels, pixels[0], accelerated, vectorize: Vector128.IsHardwareAccelerated);
        await Assert.That(accelerated.AsSpan().SequenceEqual(fallback)).IsTrue();
    }

    /// <summary>Generates widths and heights whose rounded mode grids select the same square partition.</summary>
    /// <param name="exponent">The increase in log2 size from the eight-pixel block.</param>
    /// <returns>The generator for a legal visible size.</returns>
    private static Gen<ImageSize> GenerateSize(int exponent)
    {
        var upper = Av1Palette.MinimumBlock << exponent;
        var lower = Math.Max(Av1StillHeaderWriter.MinimumLevelDimension, (upper >> 1) + 1);
        return Gen.Select(Gen.Int[lower, upper], Gen.Int[lower, upper], static (width, height) => new ImageSize(width, height));
    }

    /// <summary>Creates different local palettes so a multi-tile grid uses more than eight lumas overall.</summary>
    /// <param name="size">The visible grid dimensions.</param>
    /// <returns>The packed opaque pixels.</returns>
    private static byte[] MakeGridPixels(ImageSize size)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        const int LocalColors = Av1Palette.MaximumColors;
        const int TileSide = AvifGridLayout.TileSide;
        var layout = AvifGridLayout.Create(size);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                var tile = ((row / TileSide) * layout.Columns) + (column / TileSide);
                var luma = (byte)((tile * LocalColors) + ((row + column) & (LocalColors - 1)));
                var offset = ((row * size.Width) + column) * ImageSize.PixelBytes;
                pixels.AsSpan(offset, Alpha).Fill(luma);
                pixels[offset + Alpha] = byte.MaxValue;
            }
        }

        return pixels;
    }

    /// <summary>Encodes a derived grid using tile-local palettes.</summary>
    /// <param name="size">The visible grid dimensions.</param>
    /// <param name="cancellationToken">Cancels tile encoding.</param>
    /// <returns>The writable encoded bytes.</returns>
    private static byte[] EncodeGrid(ImageSize size, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        AvifEncoder.Encode(MakeGridPixels(size), size, writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Finds the first ID after the version-zero derived reference box type, owner and count.</summary>
    /// <param name="encoded">The encoder's grid container.</param>
    /// <returns>The file offset of the first input item ID.</returns>
    private static int FindGridReferences(ReadOnlySpan<byte> encoded) => encoded.IndexOf("dimg"u8) + sizeof(uint) + sizeof(uint);

    /// <summary>Checks a malformed reference count before any tile is written.</summary>
    /// <param name="grid">The valid grid bytes.</param>
    /// <param name="size">The visible grid dimensions.</param>
    /// <param name="offset">The reference count offset.</param>
    /// <param name="count">The generated invalid count.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task AssertInvalidGridAsync(byte[] grid, ImageSize size, int offset, ushort count, CancellationToken cancellationToken)
    {
        var encoded = grid.AsSpan().ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(encoded.AsSpan(offset), count);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(encoded, decoded, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(decoded.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Converts generated palette choices into opaque RGBA samples.</summary>
    /// <param name="first">The first luma value.</param>
    /// <param name="second">The second luma value.</param>
    /// <param name="indices">One palette choice per pixel.</param>
    /// <returns>The tightly packed RGBA pixels.</returns>
    private static byte[] MakePixels(byte first, byte second, bool[] indices)
    {
        var pixels = new byte[indices.Length * ImageSize.PixelBytes];
        const int Channels = ImageSize.PixelBytes - 1;
        for (var index = 0; index < indices.Length; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            pixels.AsSpan(offset, Channels).Fill(indices[index] ? second : first);
            pixels[offset + Channels] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Uses every generated palette entry, including the maximum luma, then fills the rest of the image.</summary>
    /// <param name="colors">The number of luma values.</param>
    /// <param name="delta">The step between adjacent luma values.</param>
    /// <param name="indices">Unbounded choices to map into the palette.</param>
    /// <returns>The packed opaque RGBA samples.</returns>
    private static byte[] MakePalettePixels(int colors, int delta, ReadOnlySpan<byte> indices)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        var pixels = new byte[indices.Length * ImageSize.PixelBytes];
        for (var index = 0; index < indices.Length; index++)
        {
            var selected = index < colors ? index : indices[index] % colors;
            var luma = (byte)(byte.MaxValue - (selected * delta));
            var pixel = pixels.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel[..Alpha].Fill(luma);
            pixel[Alpha] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Encodes and decodes one generated raster and compares every sample.</summary>
    /// <param name="sample">The generated dimensions and pixels.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertRoundTripAsync(PaletteSample sample, CancellationToken cancellationToken)
    {
        var (size, pixels) = sample;
        var writer = new ArrayBufferWriter<byte>();
        AvifEncoder.Encode(pixels, size, writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        await Assert.That(ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Verifies that an arbitrary transparent pixel leaves the writer untouched.</summary>
    /// <param name="sample">The generated grayscale and alpha values.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertRejectsTransparencyAsync(PixelSample sample, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        const int Side = Av1StillHeaderWriter.MinimumLevelDimension;
        const int Alpha = ImageSize.PixelBytes - 1;
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan(0, Alpha).Fill(sample.Luma);
        pixels[Alpha] = sample.Alpha;
        await Assert.That(() => AvifEncoder.Encode(pixels, size, writer, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>One generated grayscale and alpha sample.</summary>
    /// <param name="Luma">The shared red, green and blue value.</param>
    /// <param name="Alpha">The nonopaque alpha value.</param>
    private readonly record struct PixelSample(byte Luma, byte Alpha);

    /// <summary>One generated AVIF-compatible shape and raster.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The packed RGBA8 source.</param>
    private sealed record PaletteSample(ImageSize Size, byte[] Pixels);
}
