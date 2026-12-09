// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks frame queries on data that is not an animated format, and on a GIF header.</summary>
public sealed class ImageFramesUnsupportedTests
{
    /// <summary>The name of the GIF fixture.</summary>
    private const string GifFixture = "image-gif89a.gif";

    /// <summary>Gets bytes that match no supported animated format.</summary>
    private static byte[] Unknown => [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C];

    /// <summary>Rejects an unknown format when counting frames.</summary>
    /// <param name="cancellationToken">Cancels counting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetCount_UnknownFormat_Throws(CancellationToken cancellationToken)
    {
        var source = Unknown;
        await Assert.That(() => ImageFrames.GetCount(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an unknown format when reading a delay.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetDelay_UnknownFormat_Throws(CancellationToken cancellationToken)
    {
        var source = Unknown;
        await Assert.That(() => ImageFrames.GetDelay(source, 0, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an unknown format when decoding a frame.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownFormat_Throws(CancellationToken cancellationToken)
    {
        var source = Unknown;
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageFrames.Decode(source, 0, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an unknown format when reading the canvas size.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_UnknownFormat_Throws(CancellationToken cancellationToken)
    {
        var source = Unknown;
        await Assert.That(() => ImageFrames.GetSize(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Reads the canvas size of a GIF.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_Gif_MatchesDecoder(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", GifFixture), cancellationToken);
        await Assert.That(ImageFrames.GetSize(source, cancellationToken)).IsEqualTo(ImageDecoders.GetSize(source, cancellationToken));
    }
}
