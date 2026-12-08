// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks that the BigTIFF stream encoders refuse streams that cannot do the job, and that an aligned strip layout is written.</summary>
public sealed class BigTiffStreamArgumentTests
{
    /// <summary>The JPEG quality used by the tests.</summary>
    private const int Quality = 90;

    /// <summary>The width of an image whose strips need no alignment padding.</summary>
    private const int EvenWidth = 2;

    /// <summary>The height of the aligned image.</summary>
    private const int Height = 3;

    /// <summary>Checks that the raw encoder refuses an unreadable source, an unwritable output, and the same stream twice.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeAsync_UnusableStreams_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        await using var unreadable = new BigTiffTestStream(false, true, true);
        await using var unwritable = new BigTiffTestStream(true, false, true);
        await using var usable = new BigTiffTestStream(true, true, true);
        await Assert.That(async () => await BigTiffEncoder.EncodeAsync(unreadable, size, usable, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeAsync(usable, size, unwritable, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeAsync(usable, size, usable, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Checks that the Deflate and JPEG encoders also refuse an output that cannot seek.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeSeekableAsync_UnusableStreams_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        await using var unreadable = new BigTiffTestStream(false, true, true);
        await using var unwritable = new BigTiffTestStream(true, false, true);
        await using var forwardOnly = new BigTiffTestStream(true, true, false);
        await using var usable = new BigTiffTestStream(true, true, true);
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(unreadable, size, usable, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(usable, size, unwritable, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(usable, size, forwardOnly, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(usable, size, usable, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegAsync(unreadable, size, usable, Quality, JpegChromaSubsampling.Yuv444, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegAsync(usable, size, unwritable, Quality, JpegChromaSubsampling.Yuv444, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegAsync(usable, size, forwardOnly, Quality, JpegChromaSubsampling.Yuv444, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegAsync(usable, size, usable, Quality, JpegChromaSubsampling.Yuv444, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Checks that an image whose strips are already eight-byte aligned is written and read back.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeAsync_AlignedStrips_RoundTrips(CancellationToken cancellationToken)
    {
        var size = new ImageSize(EvenWidth, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)index;
        }

        await using var source = new MemoryStream(pixels);
        await using var encoded = new MemoryStream();
        await BigTiffEncoder.EncodeAsync(source, size, encoded, cancellationToken);
        var decoded = new byte[pixels.Length];
        await Assert.That(TiffImages.Decode(encoded.ToArray(), 0, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded).IsEquivalentTo(pixels);
    }
}
