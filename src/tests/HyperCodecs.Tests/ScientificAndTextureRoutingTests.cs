// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks extension selection for writing and signature detection for reading.</summary>
public sealed class ScientificAndTextureRoutingTests
{
    /// <summary>Round trips opaque grayscale pixels through the generic API.</summary>
    /// <param name="extension">The extension used to select the writer.</param>
    /// <param name="format">The expected format identifier.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after checking both dispatch paths.</returns>
    [Test]
    [Arguments(".FITS", ImageFileFormat.Fits)]
    [Arguments("fit", ImageFileFormat.Fits)]
    [Arguments("fts", ImageFileFormat.Fits)]
    [Arguments(".DdS", ImageFileFormat.Dds)]
    [Arguments(".KTX", ImageFileFormat.Ktx)]
    [Arguments("ktx2", ImageFileFormat.Ktx2)]
    public async Task ImageEncoders_HandleScientificAndTextureExtensions(string extension, ImageFileFormat format, CancellationToken cancellationToken)
    {
        const int Height = 2;
        const int Width = 3;
        var size = new ImageSize(Width, Height);
        byte[] pixels = [23, 23, 23, 255, 41, 41, 41, 255, 99, 99, 99, 255, 0, 0, 0, 255, 255, 255, 255, 255, 226, 226, 226, 255];
        await Assert.That(ImageEncoders.TryGetFormat(extension, out var actual)).IsTrue();
        await Assert.That(actual).IsEqualTo(format);

        var output = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(extension, pixels, size, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.GetSize(output.WrittenSpan, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }
}
