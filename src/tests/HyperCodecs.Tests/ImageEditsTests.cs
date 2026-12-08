// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks coordinate mapping and pixel preservation for raster edits.</summary>
public sealed class ImageEditsTests
{
    /// <summary>Rejects missing or extra RGBA bytes before copying pixels or writing output.</summary>
    /// <param name="difference">The difference from the exact RGBA8 byte count.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes after checking both public entry points.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(1)]
    public async Task PackedRedGreenBlueAlpha_LengthDoesNotMatch_RejectsPixels(int difference, CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + difference];
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => RedGreenBlueAlphaImage.CopyFrom(size, pixels, cancellationToken))
            .Throws<ArgumentOutOfRangeException>().WithMessageContaining(nameof(pixels));
        await Assert.That(() => ImageEncoders.Encode(ImageFileFormat.Png, pixels, size, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>().WithMessageContaining(nameof(pixels));
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks non-square crop, flip and rotation against exact pixel positions.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when all pixel orders match.</returns>
    [Test]
    public async Task Edits_KeepRedGreenBlueAlphaBytesTogether(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 2;
        const int CroppedWidth = 3;
        var source = RedGreenBlueAlphaImage.CopyFrom(new(Width, Height), Raster("abcdefghij"u8), cancellationToken);
        var horizontal = ImageEdits.FlipHorizontal(source, cancellationToken);
        var vertical = ImageEdits.FlipVertical(source, cancellationToken);
        var rotated = ImageEdits.RotateClockwise(source, cancellationToken);
        var cropped = ImageEdits.Crop(source, 1, 0, new(CroppedWidth, Height), cancellationToken);
        await Assert.That(horizontal.Pixels.Span.SequenceEqual(Raster("edcbajihgf"u8))).IsTrue();
        await Assert.That(vertical.Pixels.Span.SequenceEqual(Raster("fghijabcde"u8))).IsTrue();
        await Assert.That(rotated.Size).IsEqualTo(new(Width: Height, Height: Width));
        await Assert.That(rotated.Pixels.Span.SequenceEqual(Raster("fagbhcidje"u8))).IsTrue();
        await Assert.That(cropped.Pixels.Span.SequenceEqual(Raster("bcdghi"u8))).IsTrue();
    }

    /// <summary>Checks centre-based sampling, a repeated row, and a no-op resize.</summary>
    /// <param name="cancellationToken">Cancels drawing.</param>
    /// <returns>A task that completes after the size and pixel assertions.</returns>
    [Test]
    public async Task ResizeNearest_UsesPixelCentres(CancellationToken cancellationToken)
    {
        const int SourceWidth = 4;
        const int ResultWidth = 2;
        const int ResultHeight = 3;
        var source = RedGreenBlueAlphaImage.CopyFrom(new(SourceWidth, 1), Raster("abcd"u8), cancellationToken);
        var resized = ImageEdits.ResizeNearest(source, new(ResultWidth, ResultHeight), cancellationToken);
        await Assert.That(resized.Pixels.Span.SequenceEqual(Raster("bdbdbd"u8))).IsTrue();
        await Assert.That(ReferenceEquals(ImageEdits.ResizeNearest(source, source.Size, cancellationToken), source)).IsTrue();
    }

    /// <summary>Checks scalar and vector lane order for generated scanline lengths and samples.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void ReverseRow_ScalarAndVectorAgree(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 128;
        const int Samples = 96;
        Gen.UInt.Array[1, MaximumWidth].Sample(
            pixels =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var vector = new uint[pixels.Length];
                var scalar = new uint[pixels.Length];
                ImageEdits.ReverseRow(pixels, vector, vectorize: true);
                ImageEdits.ReverseRow(pixels, scalar, vectorize: false);
                Array.Reverse(pixels);
                return vector.AsSpan().SequenceEqual(pixels) && scalar.AsSpan().SequenceEqual(pixels);
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>Compares the incremental sampler with the exact coordinate formula.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void ResizeNearest_GeneratedShapesMatchExactCoordinates(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 27;
        const int Samples = 96;
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumWidth], static (input, output) => new SampleWidths(input, output))
            .Sample(pair => CheckResize(pair, cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Checks the source pixel selected for each output column.</summary>
    /// <param name="widths">The source and output row lengths.</param>
    /// <param name="cancellationToken">Cancels the image transformation.</param>
    /// <returns>Whether every selected pixel matches.</returns>
    private static bool CheckResize(SampleWidths widths, CancellationToken cancellationToken)
    {
        const int Twice = 2;
        var labels = new byte[widths.Source];
        for (var index = 0; index < labels.Length; index++)
        {
            labels[index] = (byte)index;
        }

        var source = RedGreenBlueAlphaImage.CopyFrom(new(widths.Source, 1), Raster(labels), cancellationToken);
        var resized = ImageEdits.ResizeNearest(source, new(widths.Destination, 1), cancellationToken);
        for (var x = 0; x < widths.Destination; x++)
        {
            var nearest = (((Twice * x) + 1) * widths.Source) / (Twice * widths.Destination);
            if (resized.Pixels.Span[x * ImageSize.PixelBytes] != labels[nearest])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Creates input pixels with distinct channels so channel swaps cannot pass.</summary>
    /// <param name="identifiers">The expected red bytes in row order.</param>
    /// <returns>The packed synthetic RGBA8 raster.</returns>
    private static byte[] Raster(ReadOnlySpan<byte> identifiers)
    {
        const int Green = 1;
        const int Blue = 2;
        const int Alpha = 3;
        var output = new byte[identifiers.Length * ImageSize.PixelBytes];
        for (var index = 0; index < identifiers.Length; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            output[offset] = identifiers[index];
            output[offset + Green] = (byte)(identifiers[index] ^ 0x23);
            output[offset + Blue] = (byte)(identifiers[index] ^ 0xA1);
            output[offset + Alpha] = (byte)(identifiers[index] ^ 0x54);
        }

        return output;
    }

    /// <summary>Source and destination widths for a generated nearest-neighbour case.</summary>
    /// <param name="Source">The number of source columns.</param>
    /// <param name="Destination">The number of destination columns.</param>
    private readonly record struct SampleWidths(int Source, int Destination);
}
