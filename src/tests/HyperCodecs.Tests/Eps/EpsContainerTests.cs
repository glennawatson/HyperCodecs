// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Eps;
using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks the text and DOS binary EPS container rules.</summary>
public sealed class EpsContainerTests
{
    /// <summary>The length of the zero-filled files used for range checks.</summary>
    private const int FileLength = 0x80;

    /// <summary>The offset of the first byte after the DOS header.</summary>
    private const uint Body = DosHeaderLength;

    /// <summary>Recognizes the three kinds of EPS start and refuses other starts.</summary>
    /// <param name="text">The first bytes of the file.</param>
    /// <param name="expected">Whether the file is EPS.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", false)]
    [Arguments("%!PS-Adobe-3.0 EPSF-3.0", true)]
    [Arguments("%!PS-Adobe-3.0 NOTEPS", false)]
    [Arguments("%!PS-Adobe-3.0", false)]
    [Arguments("not postscript", false)]
    public async Task Matches_TextStart_ReportsTheSignature(string text, bool expected) =>
        await Assert.That(EpsContainer.Matches(Text(text))).IsEqualTo(expected);

    /// <summary>Recognizes the binary identifier even when nothing follows it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_BinaryIdentifier_ReturnsTrue() =>
        await Assert.That(EpsContainer.Matches(Dos([], DosHeaderLength))).IsTrue();

    /// <summary>Treats a text file as one PostScript section covering all of it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TextDocument_ReturnsTheWholeFile()
    {
        var source = Artwork(1, 1);

        var container = EpsContainer.Read(source);

        await Assert.That(container.PostScript).IsEqualTo(new(0, source.Length));
    }

    /// <summary>Refuses a binary header that is cut short.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TruncatedBinaryHeader_ThrowsInvalidData() =>
        await Assert.That(static () => EpsContainer.Read(Dos([], DosHeaderLength - 1))).Throws<InvalidDataException>();

    /// <summary>Accepts the all-ones checksum that means no checksum.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoChecksum_SkipsTheCheck()
    {
        var source = Dos([Body, 1], FileLength, ushort.MaxValue);

        var container = EpsContainer.Read(source);

        await Assert.That(container.PostScript).IsEqualTo(new((int)Body, 1));
    }

    /// <summary>Refuses a checksum that does not match the header words.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WrongChecksum_ThrowsInvalidData() =>
        await Assert.That(static () => EpsContainer.Read(Dos([Body, 1], FileLength, 1))).Throws<InvalidDataException>();

    /// <summary>Accepts previews placed before or after the PostScript section.</summary>
    /// <param name="postScriptOffset">The PostScript offset.</param>
    /// <param name="metafileOffset">The metafile offset.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x1E, 0x30)]
    [Arguments(0x40, 0x1E)]
    public async Task Read_PreviewBesidePostScript_ReturnsBothRanges(uint postScriptOffset, uint metafileOffset)
    {
        var container = EpsContainer.Read(Dos([postScriptOffset, 0x10, metafileOffset, 0x10], FileLength));

        await Assert.That(container.Metafile.Length).IsEqualTo(0x10);
        await Assert.That(container.PostScript.Offset).IsEqualTo((int)postScriptOffset);
    }

    /// <summary>Refuses sections that conflict or leave out the PostScript stream.</summary>
    /// <param name="postScriptOffset">The PostScript offset.</param>
    /// <param name="postScriptLength">The PostScript length.</param>
    /// <param name="metafileOffset">The metafile offset.</param>
    /// <param name="metafileLength">The metafile length.</param>
    /// <param name="tiffOffset">The TIFF offset.</param>
    /// <param name="tiffLength">The TIFF length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00, 0x00, 0x30, 0x10, 0x00, 0x00)]
    [Arguments(0x1E, 0x10, 0x30, 0x10, 0x40, 0x10)]
    [Arguments(0x1E, 0x20, 0x2E, 0x10, 0x00, 0x00)]
    [Arguments(0x1E, 0x20, 0x00, 0x00, 0x2E, 0x10)]
    public async Task Read_ConflictingSections_ThrowsInvalidData(uint postScriptOffset, uint postScriptLength, uint metafileOffset, uint metafileLength, uint tiffOffset, uint tiffLength)
    {
        var source = Dos([postScriptOffset, postScriptLength, metafileOffset, metafileLength, tiffOffset, tiffLength], FileLength);

        await Assert.That(() => EpsContainer.Read(source)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a range that starts inside the header, runs past the file, or is empty.</summary>
    /// <param name="offset">The offset word.</param>
    /// <param name="length">The length word.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00, 0x01)]
    [Arguments(0x01, 0x01)]
    [Arguments(0x81, 0x01)]
    [Arguments(0x1E, 0x00)]
    [Arguments(0x1E, 0x70)]
    public async Task Read_RangeOutsideTheFile_ThrowsInvalidData(uint offset, uint length)
    {
        var source = Dos([Body, 0x10, 0, 0, offset, length], FileLength);

        await Assert.That(() => EpsContainer.Read(source)).Throws<InvalidDataException>();
    }
}
