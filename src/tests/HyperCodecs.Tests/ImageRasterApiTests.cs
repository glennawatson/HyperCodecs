// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Text;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the public raster writing, loading, and file APIs.</summary>
public sealed class ImageRasterApiTests
{
    /// <summary>Matches case-insensitive extensions, with the dot optional.</summary>
    /// <param name="extension">The suffix presented to the encoder.</param>
    /// <param name="expected">The format identified from the suffix.</param>
    /// <returns>A task that completes after the format assertions.</returns>
    [Test]
    [Arguments(".JpG", ImageFileFormat.Jpeg)]
    [Arguments("tiff", ImageFileFormat.Tiff)]
    [Arguments(".PNG", ImageFileFormat.Png)]
    [Arguments(".ppm", ImageFileFormat.Ppm)]
    [Arguments("", ImageFileFormat.Unknown)]
    [Arguments(".svg", ImageFileFormat.Svg)]
    [Arguments(".QOI", ImageFileFormat.Qoi)]
    [Arguments(".j2c", ImageFileFormat.J2k)]
    [Arguments(".dng", ImageFileFormat.Unknown)]
    public async Task TryGetFormat_UsesExtension(string extension, ImageFileFormat expected)
    {
        await Assert.That(ImageEncoders.TryGetFormat(extension, out var actual)).IsEqualTo(expected != ImageFileFormat.Unknown);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks UTF-8 aliases both with and without an initial dot.</summary>
    /// <returns>A task representing the checks.</returns>
    [Test]
    public async Task TryGetFormat_Utf8Alias_IgnoresAsciiCase()
    {
        var foundJpeg = ImageEncoders.TryGetFormat(".JpG"u8, out var jpeg);
        var foundBigTiff = ImageEncoders.TryGetFormat("BIGtiff"u8, out var bigTiff);
        await Assert.That(foundJpeg).IsTrue();
        await Assert.That(jpeg).IsEqualTo(ImageFileFormat.Jpeg);
        await Assert.That(foundBigTiff).IsTrue();
        await Assert.That(bigTiff).IsEqualTo(ImageFileFormat.BigTiff);
    }

    /// <summary>Checks that empty, long, unknown, and non-ASCII extensions do not resolve.</summary>
    /// <returns>A task representing the checks.</returns>
    [Test]
    public async Task TryGetFormat_InvalidUtf8Suffix_ReturnsUnknown()
    {
        var foundEmpty = ImageEncoders.TryGetFormat(""u8, out var empty);
        var foundLong = ImageEncoders.TryGetFormat(".unsupported"u8, out var longSuffix);
        var foundUnknown = ImageEncoders.TryGetFormat(".raw"u8, out var unknown);
        var foundNonAscii = ImageEncoders.TryGetFormat(".pñg"u8, out var nonAscii);
        await Assert.That(!foundEmpty && !foundLong && !foundUnknown && !foundNonAscii).IsTrue();
        await Assert.That(empty).IsEqualTo(ImageFileFormat.Unknown);
        await Assert.That(longSuffix).IsEqualTo(ImageFileFormat.Unknown);
        await Assert.That(unknown).IsEqualTo(ImageFileFormat.Unknown);
        await Assert.That(nonAscii).IsEqualTo(ImageFileFormat.Unknown);
    }

    /// <summary>Checks that generated ASCII suffixes resolve like their existing character-span equivalents.</summary>
    /// <param name="cancellationToken">Cancels generation.</param>
    [Test]
    public void TryGetFormat_GeneratedAsciiSuffix_MatchesCharLookup(CancellationToken cancellationToken)
    {
        const byte LastAscii = 0x7F;
        const int MaximumLength = 16;
        const int Cases = 256;
        Gen.Byte[0, LastAscii].Array[0, MaximumLength].Sample(
            extension =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fromBytes = ImageEncoders.TryGetFormat(extension, out var byteFormat);
                var fromChars = ImageEncoders.TryGetFormat(Encoding.ASCII.GetString(extension), out var charFormat);
                return fromBytes == fromChars && byteFormat == charFormat;
            },
            iter: Cases,
            threads: 1);
    }

    /// <summary>Round-trips a pixel through every straight-alpha file encoder.</summary>
    /// <param name="format">The encoder to call through public dispatch.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the restored pixels match.</returns>
    [Test]
    [Arguments(ImageFileFormat.Bmp)]
    [Arguments(ImageFileFormat.Png)]
    [Arguments(ImageFileFormat.Pam)]
    [Arguments(ImageFileFormat.Tiff)]
    [Arguments(ImageFileFormat.Tga)]
    [Arguments(ImageFileFormat.Psd)]
    [Arguments(ImageFileFormat.Psb)]
    [Arguments(ImageFileFormat.Qoi)]
    [Arguments(ImageFileFormat.Sgi)]
    [Arguments(ImageFileFormat.BigTiff)]
    [Arguments(ImageFileFormat.Jp2)]
    [Arguments(ImageFileFormat.JpegXl)]
    [Arguments(ImageFileFormat.Webp)]
    public async Task EncodeAndLoad_PreserveStraightAlpha(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        byte[] pixels = [0xA7, 0x30, 0x54, 0x31];
        ImageEncoders.Encode(format, pixels, new(1, 1), output, cancellationToken);
        var image = ImageDecoders.Load(output.WrittenMemory, cancellationToken);
        await Assert.That(image.Size).IsEqualTo(new(1, 1));
        await Assert.That(image.Pixels.Span.SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks that a malformed caller buffer does not touch the output.</summary>
    /// <param name="length">The supplied byte count for a single pixel.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after the argument contract assertions.</returns>
    [Test]
    [Arguments(ImageSize.PixelBytes - 1)]
    [Arguments(ImageSize.PixelBytes + 1)]
    public async Task WrongPixelCount_ThrowsBeforeEncoding(int length, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[length];
        await Assert.That(() => RedGreenBlueAlphaImage.CopyFrom(new(1, 1), pixels, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEncoders.Encode(ImageFileFormat.Png, pixels, new(1, 1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Writes by extension and rejects unknown extensions and invalid caller dimensions before appending.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the dispatch and guard checks finish.</returns>
    [Test]
    public async Task Encode_ExtensionWritesAndInvalidArgumentsDoNotAppend(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        byte[] pixels = [0xDE, 0x80, 0x51, 0x10];
        ImageEncoders.Encode(".QOI", pixels, new(1, 1), output, cancellationToken);
        var image = ImageDecoders.Load(output.WrittenMemory, cancellationToken);
        await Assert.That(image.Pixels.Span.SequenceEqual(pixels)).IsTrue();

        var length = output.WrittenCount;
        await Assert.That(() => ImageEncoders.Encode(".raw", pixels, new(1, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEncoders.Encode(ImageFileFormat.Qoi, pixels, new(1, 0), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageEncoders.Encode(ImageFileFormat.Unknown, pixels, new(1, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(length);
    }

    /// <summary>Checks writing by a UTF-8 extension and rejecting unsupported UTF-8 extensions before writing.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    public async Task Encode_Utf8Suffix_UsesTheSameWriter(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        byte[] pixels = [0xDE, 0x80, 0x51, 0x10];
        ImageSize size = new(1, 1);
        ImageEncoders.Encode(".CUR"u8, pixels, size, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        var frame = CursorImages.Decode(output.WrittenMemory, 0, decoded, cancellationToken);
        await Assert.That(frame).IsEqualTo(new(size, 0, 0));
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();

        var length = output.WrittenCount;
        await Assert.That(() => ImageEncoders.Encode(".raw"u8, pixels, new(1, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(length);
    }

    /// <summary>Checks that raw JBIG1 loading uses the extension to choose its decoder.</summary>
    /// <param name="cancellationToken">Cancels file reading and decoding.</param>
    /// <returns>A task that completes after comparing the decoded raster.</returns>
    [Test]
    public async Task LoadAsync_JbigExtensionSelectsRawJbig(CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jbig-three-line.jbg");
        var encoded = await File.ReadAllBytesAsync(path, cancellationToken);
        var size = JbigImages.GetSize(encoded, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _ = JbigImages.Decode(encoded, pixels, cancellationToken);
        var actual = await ImageFiles.LoadAsync(path, cancellationToken);
        await Assert.That(actual.Size).IsEqualTo(size);
        await Assert.That(actual.Pixels.Span.SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Uses the destination extension and keeps the last complete file on cancellation.</summary>
    /// <param name="cancellationToken">Cancels file operations.</param>
    /// <returns>A task that completes after the file assertions and cleanup.</returns>
    [Test]
    public async Task SaveAndLoad_UseExtensionAndPreserveFileOnCancellation(CancellationToken cancellationToken)
    {
        var directory = Directory.CreateTempSubdirectory("hypercodecs-raster-");
        try
        {
            var path = Path.Combine(directory.FullName, "sample.PnG");
            var image = RedGreenBlueAlphaImage.CopyFrom(new(1, 1), [0xA7, 0x30, 0x54, 0x31], cancellationToken);
            await ImageFiles.SaveAsync(path, image, cancellationToken);
            await Assert.That(() => ImageFiles.SaveAsync(path, image, new(canceled: true)).AsTask()).Throws<OperationCanceledException>();
            var loaded = await ImageFiles.LoadAsync(path, cancellationToken);
            await Assert.That(loaded.Pixels.Span.SequenceEqual(image.Pixels.Span)).IsTrue();
            await Assert.That(directory.GetFiles().Length).IsEqualTo(1);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
