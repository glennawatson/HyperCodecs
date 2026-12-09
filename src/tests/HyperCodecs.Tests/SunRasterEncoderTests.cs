// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.SunRaster;

namespace HyperCodecs.Tests;

/// <summary>Checks the Sun rasterfile writer's on-wire layout and generated pixels.</summary>
public sealed class SunRasterEncoderTests
{
    /// <summary>Verifies header fields, channel order, top-down rows, zero padding and ignored alpha.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OddWidthRows_AppendsExactRasterfile(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 2;
        const int Capacity = 64;
        const byte DirtyByte = 0xA5;
        const byte Prefix = 0xFE;
        const string Expected = "FE59A66A950000000300000002000000180000001400000001000000000000000033221166554499887700C3B2A1F6E5D430201000";
        var source = Convert.FromHexString("1122330044556607778899FFA1B2C37FD4E5F60010203080");
        var output = new ArrayBufferWriter<byte>(Capacity);
        output.GetSpan(Capacity)[..Capacity].Fill(DirtyByte);
        output.GetSpan(1)[0] = Prefix;
        output.Advance(1);

        ImageEncoders.Encode(ImageFileFormat.SunRaster, source, new(Width, Height), output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Accepts the common Sun rasterfile extensions, including a leading dot and uppercase letters.</summary>
    /// <param name="extension">The filename suffix.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ras")]
    [Arguments(".SUN")]
    public async Task TryGetFormat_SunRasterExtension_SelectsWriter(string extension)
    {
        var found = ImageEncoders.TryGetFormat(extension, out var format);
        await Assert.That(found).IsTrue();
        await Assert.That(format).IsEqualTo(ImageFileFormat.SunRaster);
    }

    /// <summary>Checks the RGB samples and verifies scalar and SIMD packing across row boundaries.</summary>
    /// <param name="cancellationToken">Cancels sampling or codec work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRedGreenBlueAlpha_PreservesRedGreenBlueAndDropsAlpha(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 129;
        const int MaximumHeight = 17;
        const int Trials = 128;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var images = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await images.SampleAsync(image => AssertRoundTripAsync(image, cancellationToken), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Checks that cancellation before encoding leaves the output empty.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_DoesNotWriteHeader()
    {
        var pixels = new byte[ImageSize.PixelBytes];
        var output = new ArrayBufferWriter<byte>();
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => ImageEncoders.Encode(ImageFileFormat.SunRaster, pixels, new(1, 1), output, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares the decoded output against the original samples with independently forced opacity.</summary>
    /// <param name="image">The generated raster and layout.</param>
    /// <param name="cancellationToken">Cancels the codec calls.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(Raster image, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.SunRaster, image.Pixels, image.Size, output, cancellationToken);
        var decoded = new byte[image.Pixels.Length];
        var size = ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken);
        var expected = image.Pixels.ToArray();
        for (var index = ImageSize.PixelBytes - 1; index < expected.Length; index += ImageSize.PixelBytes)
        {
            expected[index] = byte.MaxValue;
        }

        await Assert.That(size).IsEqualTo(image.Size);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(PackedRowsAgree(image)).IsTrue();
    }

    /// <summary>Compares the accelerated and scalar BGR rows on the same generated input.</summary>
    /// <param name="image">The generated raster and layout.</param>
    /// <returns>Whether both packing paths agree.</returns>
    private static bool PackedRowsAgree(Raster image)
    {
        var row = image.Pixels.AsSpan(0, image.Size.Width * ImageSize.PixelBytes);
        var colorBytes = image.Size.Width * SunRasterHeader.ColorPlanes;
        var scalar = new byte[colorBytes];
        var vector = new byte[colorBytes];
        SunRasterEncoder.PackBlueGreenRed(row, scalar, vectorize: false);
        SunRasterEncoder.PackBlueGreenRed(row, vector, vectorize: Vector128.IsHardwareAccelerated);
        return scalar.AsSpan().SequenceEqual(vector);
    }

    /// <summary>One generated packed RGBA8 raster.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Pixels">The source pixels, including arbitrary alpha.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
