// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks the file type box and box bookkeeping of JPEG XT images.</summary>
public sealed class JpegXtExtensionsTests
{
    /// <summary>The second box instance.</summary>
    private const ushort SecondInstance = 2;

    /// <summary>Supplies file type boxes that are not valid.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> InvalidFileTypes()
    {
        yield return static () => new("empty", []);
        yield return static () => new("only a brand", "jpxt"u8.ToArray());
        yield return static () => new("length not a multiple of four", "jpxt\0\0\0\0x"u8.ToArray());
    }

    /// <summary>Supplies file type boxes that name a profile the decoder does not support.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> UnsupportedFileTypes()
    {
        yield return static () => new("other major brand", "jp2 \0\0\0\0jpxt"u8.ToArray());
        yield return static () => new("unknown compatible brand below the known ones", "jpxt\0\0\0\0abcd"u8.ToArray());
        yield return static () => new("unknown compatible brand between the known ones", "jpxt\0\0\0\0eeee"u8.ToArray());
        yield return static () => new("unknown compatible brand close to the major brand", "jpxt\0\0\0\0kkkk"u8.ToArray());
        yield return static () => new("unknown compatible brand above the known ones", "jpxt\0\0\0\0zzzz"u8.ToArray());
    }

    /// <summary>Supplies file type boxes that name only supported brands.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> SupportedFileTypes()
    {
        yield return static () => new("no compatible brand", "jpxt\0\0\0\0"u8.ToArray());
        yield return static () => new("integer range", "jpxt\0\0\0\0irfpjpxt"u8.ToArray());
    }

    /// <summary>Rejects a file type box with an invalid length.</summary>
    /// <param name="fileType">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidFileTypes))]
    public async Task Decode_InvalidFileType_ThrowsInvalidData(JpegXtSpecificationCase fileType, CancellationToken cancellationToken)
    {
        var source = Codestream([JpegXtTestImages.Packet("ftyp"u8, fileType.Specification)], cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a file type box that names an unsupported profile.</summary>
    /// <param name="fileType">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedFileTypes))]
    public async Task Decode_UnsupportedFileType_ThrowsNotSupported(JpegXtSpecificationCase fileType, CancellationToken cancellationToken)
    {
        var source = Codestream([JpegXtTestImages.Packet("ftyp"u8, fileType.Specification)], cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts a file type box that names only supported brands.</summary>
    /// <param name="fileType">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(SupportedFileTypes))]
    public async Task Decode_SupportedFileType_ReturnsTheImage(JpegXtSpecificationCase fileType, CancellationToken cancellationToken)
    {
        var source = Codestream([JpegXtTestImages.Packet("ftyp"u8, fileType.Specification)], cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Rejects two colour specification boxes with different instance numbers.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RepeatedSpecificationBox_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var first = JpegXtTestImages.Packet("SPEC"u8, []);
        var second = JpegXtTestImages.Packet("SPEC"u8, [], 0, 1, SecondInstance);
        var source = Codestream([first, second], cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a grayscale image with the given application markers.</summary>
    /// <param name="markers">The markers.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Codestream(ReadOnlySpan<byte[]> markers, CancellationToken cancellationToken) =>
        JpegXtTestImages.Insert(JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken), markers);
}
