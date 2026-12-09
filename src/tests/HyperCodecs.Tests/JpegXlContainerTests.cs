// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XL container box framing around the codestream.</summary>
public sealed class JpegXlContainerTests
{
    /// <summary>The number of bytes before the codestream that the partial box test keeps in its first part.</summary>
    private const int FirstPartBytes = 3;

    /// <summary>A box length shorter than the box header.</summary>
    private const uint TinyLength = 4;

    /// <summary>A box length longer than the file.</summary>
    private const uint HugeLength = 0x7FFFFFFF;

    /// <summary>The length field that makes a box extend to the end of the file.</summary>
    private const uint ToEnd = 0;

    /// <summary>Supplies files that are rejected as invalid.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlBoxCase>> InvalidFiles()
    {
        yield return static () => new("two codestream boxes", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), Full(), Full()));
        yield return static () => new("partial then full codestream box", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Part(0, Codestream().AsSpan(0, FirstPartBytes)), Full()));
        yield return static () => new("full then partial codestream box", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), Full(), JpegXlTestBoxes.Part(JpegXlTestBoxes.FinalPart, Codestream())));
        yield return static () => new("partial box without an index", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Box("jxlp"u8, [0, 0])));
        yield return static () => new("partial boxes out of order", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Part(JpegXlTestBoxes.FinalPart | 1, Codestream())));
        yield return static () => new("only a partial box that is not the last", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Part(0, Codestream())));
        yield return static () => new("no codestream box", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType()));
        yield return static () => new("empty codestream box", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Box("jxlc"u8, [])));
        yield return static () => new("first box is not the file type", JpegXlTestBoxes.File(Full()));
        yield return static () => new("file type with another brand", JpegXlTestBoxes.File(JpegXlTestBoxes.Box("ftyp"u8, "jp2 \0\0\0\0jp2 "u8), Full()));
        yield return static () => new("file type that is too short", JpegXlTestBoxes.File(JpegXlTestBoxes.Box("ftyp"u8, "jxl "u8), Full()));
        yield return static () => new("truncated box header", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), [0, 0, 0]));
        yield return static () => new("truncated extended box header", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), [0, 0, 0, 1, (byte)'j', (byte)'x', (byte)'l', (byte)'c']));
        yield return static () => new("box shorter than its header", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.BoxWithLength("free"u8, [], TinyLength)));
        yield return static () => new("codestream with a wrong signature", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Box("jxlc"u8, JpegXlTestBoxes.BadSignature())));
        yield return static () => new("codestream wider than an image can be", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.Box("jxlc"u8, JpegXlTestBoxes.WideHeader())));
        yield return static () => new("box longer than the file", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.BoxWithLength("free"u8, [], HugeLength)));
    }

    /// <summary>Supplies files whose codestream is found in valid boxes.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlBoxCase>> ValidFiles()
    {
        yield return static () => new("regular codestream box", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), Full()));
        yield return static () => new("extended length codestream box", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.ExtendedBox("jxlc"u8, Codestream())));
        yield return static () => new("codestream box that runs to the end", JpegXlTestBoxes.File(JpegXlTestBoxes.FileType(), JpegXlTestBoxes.BoxWithLength("jxlc"u8, Codestream(), ToEnd)));
    }

    /// <summary>Rejects files with invalid boxes.</summary>
    /// <param name="file">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidFiles))]
    public async Task GetSize_InvalidBoxes_ThrowsInvalidData(JpegXlBoxCase file, CancellationToken cancellationToken) =>
        await Assert.That(() => ImageDecoders.GetSize(file.File, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Finds the codestream in valid boxes.</summary>
    /// <param name="file">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(ValidFiles))]
    public async Task Decode_ValidBoxes_ReturnsTheImage(JpegXlBoxCase file, CancellationToken cancellationToken)
    {
        var size = new ImageSize(JpegXlTestBoxes.Side, JpegXlTestBoxes.Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(file.File, pixels, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
    }

    /// <summary>Gets a codestream box holding the whole codestream.</summary>
    /// <returns>The box.</returns>
    private static byte[] Full() => JpegXlTestBoxes.Box("jxlc"u8, Codestream());

    /// <summary>Gets the small codestream.</summary>
    /// <returns>The bytes.</returns>
    private static byte[] Codestream() => JpegXlTestBoxes.Codestream(CancellationToken.None);
}
