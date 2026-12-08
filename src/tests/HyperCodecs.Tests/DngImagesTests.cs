// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Digital Negative layouts, previews and unsigned raw samples.</summary>
public sealed class DngImagesTests
{
    /// <summary>The packed sample precision in the small fixtures.</summary>
    private const int PackedBits = 12;

    /// <summary>The orientation of the small fixtures.</summary>
    private const int Orientation = 6;

    /// <summary>The minor DNG specification version.</summary>
    private const int VersionMinor = 6;

    /// <summary>The width of the rendered preview.</summary>
    private const int PreviewWidth = 2;

    /// <summary>The expected blue plane index.</summary>
    private const byte BluePlane = 2;

    /// <summary>Reads DNG-specific metadata from a file with the raw image in a SubIFD.</summary>
    /// <param name="littleEndian">Whether the file uses little-endian TIFF integers.</param>
    /// <param name="bigTiff">Whether the file uses 64-bit TIFF offsets.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task ReadMetadata_SubImageFileDirectoryRaw_ReadsCameraAndActiveArea(bool littleEndian, bool bigTiff, CancellationToken cancellationToken)
    {
        var source = DngFixture.Create(littleEndian, bigTiff, false);
        await Assert.That(DngImages.Matches(source, cancellationToken)).IsTrue();
        var metadata = DngImages.ReadMetadata(source, cancellationToken);
        await Assert.That(metadata.Version).IsEqualTo(new(1, VersionMinor, 0, 0));
        await Assert.That(metadata.BackwardVersion).IsEqualTo(metadata.Version);
        await Assert.That(metadata.UniqueCameraModel).IsEqualTo("Test DNG!");
        await Assert.That(metadata.Orientation).IsEqualTo(Orientation);
        await Assert.That(metadata.Raw).IsEqualTo(new(
            new(DngFixture.Width, DngFixture.Height),
            1,
            PackedBits,
            false,
            true,
            1,
            0,
            new(PreviewWidth, DngFixture.Height)));
        await Assert.That(metadata.PreviewSize).IsEqualTo(new ImageSize(PreviewWidth, 1));
        await Assert.That(metadata.ColorFilterPatternSize).IsEqualTo(new(PreviewWidth, PreviewWidth));
        await Assert.That(metadata.ColorFilterPattern.Span.SequenceEqual<byte>([0, 1, 1, BluePlane])).IsTrue();
        await Assert.That(metadata.ColorFilterPlaneColors.Span.SequenceEqual<byte>([0, 1, BluePlane])).IsTrue();
    }

    /// <summary>Checks that camera lookup returns a view of image file directory 0 without the terminating null.</summary>
    /// <param name="littleEndian">Whether the file uses little-endian TIFF integers.</param>
    /// <param name="bigTiff">Whether the file uses 64-bit TIFF offsets.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task ReadUniqueCameraModel_ReturnsOriginalBytes(bool littleEndian, bool bigTiff, CancellationToken cancellationToken)
    {
        var source = DngFixture.Create(littleEndian, bigTiff, false);
        var camera = DngImages.ReadUniqueCameraModel(source, cancellationToken);
        var matches = camera.SequenceEqual("Test DNG!"u8);
        var overlaps = camera.Overlaps(source);
        await Assert.That(matches).IsTrue();
        await Assert.That(overlaps).IsTrue();
    }

    /// <summary>Rejects a camera field without its TIFF terminator.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task ReadUniqueCameraModel_NoTerminator_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = DngFixture.Create(true, false, false);
        var camera = "Test DNG!\0"u8;
        source[source.AsSpan().IndexOf(camera) + camera.Length - 1] = (byte)'!';
        await Assert.That(() => _ = DngImages.ReadUniqueCameraModel(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Observes cancellation before trying to parse a TIFF header.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task ReadUniqueCameraModel_Cancelled_ThrowsOperationCanceled(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        await Assert.That(() => _ = DngImages.ReadUniqueCameraModel([], cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks packed row padding and raw JPEG reshaping against exact sensor samples.</summary>
    /// <param name="littleEndian">Whether the file uses little-endian TIFF integers.</param>
    /// <param name="bigTiff">Whether the file uses 64-bit TIFF offsets.</param>
    /// <param name="jpeg">Whether the raw data uses a lossless JPEG frame.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(true, false, false)]
    [Arguments(false, true, false)]
    [Arguments(true, false, true)]
    public async Task DecodeRaw_StoresUnsignedSamplesInTiffRowOrder(bool littleEndian, bool bigTiff, bool jpeg, CancellationToken cancellationToken)
    {
        const uint Midpoint = 0x800;
        uint[] expected = jpeg
            ? [Midpoint, Midpoint, Midpoint, Midpoint, Midpoint, Midpoint]
            : [0x123, 0xABC, 0xFFF, 0, 1, Midpoint];
        var source = DngFixture.Create(littleEndian, bigTiff, jpeg);
        var layout = DngImages.GetRawLayout(source, cancellationToken);
        var samples = new uint[layout.SampleCount + 1];
        samples[^1] = uint.MaxValue;
        var decoded = DngImages.DecodeRaw(source, samples, cancellationToken);
        await Assert.That(decoded).IsEqualTo(layout);
        await Assert.That(samples.AsSpan(0, layout.SampleCount).SequenceEqual(expected)).IsTrue();
        await Assert.That(samples[^1]).IsEqualTo(uint.MaxValue);
    }

    /// <summary>Checks the common byte widening path including a non-vector-width tail.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeRaw_ByteSamples_PreservesVectorBodiesAndTail(CancellationToken cancellationToken)
    {
        const int Width = 257;
        const int Height = 5;
        var source = DngFixture.CreateByteImage(Width, Height);
        var samples = new uint[Width * Height];
        _ = DngImages.DecodeRaw(source, samples, cancellationToken);
        var exact = true;
        for (var index = 0; index < samples.Length; index++)
        {
            exact &= samples[index] == (byte)index;
        }

        await Assert.That(exact).IsTrue();
    }

    /// <summary>Checks that the preview uses stored red-green-blue order and leaves trailing output untouched.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodePreview_RedGreenBlueThumbnail_WritesOpaquePixels(CancellationToken cancellationToken)
    {
        var source = DngFixture.Create(false, true, false);
        var size = new ImageSize(PreviewWidth, 1);
        var preview = new byte[size.RedGreenBlueAlphaByteCount + 1];
        var decoded = DngImages.DecodePreview(source, preview, cancellationToken);
        await Assert.That(DngImages.GetPreviewSize(source, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(preview.AsSpan().SequenceEqual<byte>([0x10, 0x20, 0x30, 0xFF, 0x40, 0x50, 0x60, 0xFF, 0x00])).IsTrue();
    }

    /// <summary>Checks that decoding honors cancellation before processing directories.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeRaw_Cancelled_ThrowsOperationCanceled(CancellationToken cancellationToken)
    {
        var source = DngFixture.Create(true, false, false);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        await Assert.That(() => DngImages.DecodeRaw(source, [], cancelled.Token)).Throws<OperationCanceledException>();
    }
}
