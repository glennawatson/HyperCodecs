// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that encoded vector and legacy formats are routed to their decoders by signature.</summary>
public sealed class ImageFormatDispatchTests
{
    /// <summary>The width of the encoded sample.</summary>
    private const int Width = 4;

    /// <summary>The height of the encoded sample.</summary>
    private const int Height = 3;

    /// <summary>Rejects data that no decoder recognizes, when reading the size and when decoding.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSizeAndDecode_UnrecognizedData_Throws(CancellationToken cancellationToken)
    {
        var source = new byte[0x40];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (byte)(0x80 | index);
        }

        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Reads the size and decodes a file written by each encoder.</summary>
    /// <param name="format">The format to encode.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageFileFormat.Emf)]
    [Arguments(ImageFileFormat.Pict)]
    [Arguments(ImageFileFormat.Wmf)]
    [Arguments(ImageFileFormat.Pcx)]
    public async Task GetSizeAndDecode_EncodedFile_ReturnsSize(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = ImageSize.PixelBytes - 1; index < pixels.Length; index += ImageSize.PixelBytes)
        {
            pixels[index] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(format, pixels, size, writer, cancellationToken);
        var encoded = writer.WrittenMemory;
        var output = new byte[pixels.Length];
        await Assert.That(ImageDecoders.GetSize(encoded.Span, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(encoded, output, cancellationToken)).IsEqualTo(size);
    }
}
