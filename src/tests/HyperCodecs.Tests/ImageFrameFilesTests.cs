// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks reading and writing frames as image files.</summary>
public sealed class ImageFrameFilesTests
{
    /// <summary>The frame side.</summary>
    private const int Side = 23;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>A seed for the pixels.</summary>
    private const int Seed = 71;

    /// <summary>Checks the limit before the file reader rents a buffer or narrows the length.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task CheckedFileLength_AboveArrayLimit_Throws()
    {
        await Assert.That(ImageFrameFiles.CheckedFileLength(Array.MaxLength)).IsEqualTo(Array.MaxLength);
        await Assert.That(static () => ImageFrameFiles.CheckedFileLength((long)Array.MaxLength + 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a frame encoded as PNG decodes back to the same premultiplied pixels.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_Png_DecodesToTheSamePixels(CancellationToken cancellationToken)
    {
        using var frame = Opaque(cancellationToken);
        using var encoded = new FrameBufferWriter(0);
        ImageFrameFiles.Encode(frame, ImageFileFormat.Png, encoded, cancellationToken);
        using var decoded = ImageFrame.Decode(encoded.WrittenMemory, cancellationToken);
        await Assert.That(decoded.Size).IsEqualTo(frame.Size);
        await Assert.That(decoded.Pixels.SequenceEqual(frame.Pixels)).IsTrue();
    }

    /// <summary>Checks a frame written to a PNG file reads back the same.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAsync_ThenReadAsync_RoundTrips(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{nameof(ImageFrameFilesTests)}-{Guid.NewGuid():N}.png");
        try
        {
            using var frame = Opaque(cancellationToken);
            await ImageFrameFiles.WriteAsync(frame, path, cancellationToken);
            using var read = await ImageFrameFiles.ReadAsync(path, cancellationToken);
            await Assert.That(read.Pixels.ToArray()).IsEquivalentTo(frame.Pixels.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks an extension no encoder writes is refused.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAsync_UnknownExtension_Throws(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(1, 1));
        await Assert.That(async () => await ImageFrameFiles.WriteAsync(frame, "picture.unknown", cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks the writer keeps earlier bytes when it grows past its first array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FrameBufferWriter_Growing_KeepsEarlierBytes()
    {
        const int First = 4096;
        const int Second = 10_000;
        const byte Mark = 0x5A;
        using var writer = new FrameBufferWriter(0);
        writer.GetSpan(First)[..First].Fill(Mark);
        writer.Advance(First);
        writer.GetSpan(Second)[..Second].Clear();
        writer.Advance(Second);
        await Assert.That(writer.WrittenCount).IsEqualTo(First + Second);
        await Assert.That(writer.WrittenMemory.Span[First - 1]).IsEqualTo(Mark);
    }

    /// <summary>Makes an opaque frame, since PNG stores straight colour and a clear pixel's colour is lost.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Opaque(CancellationToken cancellationToken)
    {
        var straight = new byte[Side * Side * PixelBytes];
        for (var index = 0; index < straight.Length; index++)
        {
            straight[index] = (index & AlphaIndex) == AlphaIndex ? byte.MaxValue : (byte)(index * Seed);
        }

        return ImageFrame.FromStraight(straight, new(Side, Side), cancellationToken);
    }
}
