// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Wmf;
using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the placeable and standard WMF headers.</summary>
public sealed class WmfHeaderTests
{
    /// <summary>The offset of the metafile type word.</summary>
    private const int TypeOffset = 0;

    /// <summary>The offset of the header size word.</summary>
    private const int HeaderSizeOffset = 2;

    /// <summary>The offset of the version word.</summary>
    private const int VersionOffset = 4;

    /// <summary>The smallest declared metafile size that still holds an end record.</summary>
    private const uint SmallestWords = 12;

    /// <summary>The declared size that exceeds the input.</summary>
    private const uint OversizedWords = 0x7FFF;

    /// <summary>The number of header bytes needed to recognize a standard header.</summary>
    private const int RecognizableBytes = 6;

    /// <summary>The number of logical units per inch in a half-resolution frame.</summary>
    private const int HalfResolution = 48;

    /// <summary>The number of logical units per inch that rounds a tiny frame down to nothing.</summary>
    private const int FineResolution = 1000;

    /// <summary>Reads the size of files that use each supported type and version.</summary>
    /// <param name="offset">The offset of the changed word.</param>
    /// <param name="value">The new value.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TypeOffset, 0x0001)]
    [Arguments(TypeOffset, 0x0002)]
    [Arguments(VersionOffset, 0x0100)]
    [Arguments(VersionOffset, 0x0300)]
    public async Task ReadSize_SupportedTypeAndVersion_ReadsTheWindow(int offset, int value, CancellationToken cancellationToken)
    {
        var file = With(Simple(), offset, value);

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(Side, Side));
        await Assert.That(WmfImage.IsMatch(file)).IsTrue();
    }

    /// <summary>Rejects headers with an unknown type, header size or version.</summary>
    /// <param name="offset">The offset of the changed word.</param>
    /// <param name="value">The new value.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TypeOffset, 0x0000)]
    [Arguments(TypeOffset, 0x0003)]
    [Arguments(HeaderSizeOffset, 0x0008)]
    [Arguments(VersionOffset, 0x0200)]
    public async Task ReadSize_UnsupportedHeaderWord_ThrowsInvalidData(int offset, int value, CancellationToken cancellationToken)
    {
        var file = With(Simple(), offset, value);

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(WmfImage.IsMatch(file)).IsFalse();
    }

    /// <summary>Recognizes a standard header only when enough bytes are present.</summary>
    /// <param name="length">The number of bytes offered.</param>
    /// <param name="expected">Whether the bytes are recognized.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0x03, false)]
    [Arguments(RecognizableBytes - 1, false)]
    [Arguments(RecognizableBytes, true)]
    public async Task IsMatch_ShortPrefix_NeedsTheTypeSizeAndVersion(int length, bool expected)
    {
        var prefix = Simple().AsSpan(0, length).ToArray();

        await Assert.That(WmfImage.IsMatch(prefix)).IsEqualTo(expected);
    }

    /// <summary>Rejects a file that is too short for the standard header.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_ShorterThanTheHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Simple().AsSpan(0, HeaderBytes - 1).ToArray();

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a declared size that is too small for an end record or larger than the input.</summary>
    /// <param name="words">The declared size in words.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SmallestWords - 1)]
    [Arguments(OversizedWords)]
    public async Task ReadSize_DeclaredSizeOutOfRange_ThrowsInvalidData(uint words, CancellationToken cancellationToken)
    {
        var file = WithLong(Simple(), SizeOffset, words);

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Converts a placeable frame to pixels at 96 units per inch.</summary>
    /// <param name="units">The logical units per inch.</param>
    /// <param name="expected">The expected width and height in pixels.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x60, Side)]
    [Arguments(HalfResolution, Side * 0x02)]
    [Arguments(FineResolution, 1)]
    public async Task ReadSize_PlaceableFrame_ScalesToNinetySixDotsPerInch(int units, int expected, CancellationToken cancellationToken)
    {
        byte[] file = [.. PlaceableHeader(0, 0, Side, Side, units, 0), .. Simple()];

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(expected, expected));
        await Assert.That(WmfImage.IsMatch(file)).IsTrue();
    }

    /// <summary>Rejects a placeable header with an empty frame, no units, or reserved bits.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="units">The units per inch.</param>
    /// <param name="reserved">The reserved word.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Side, 0x60, 0U)]
    [Arguments(Side, 0, 0x60, 0U)]
    [Arguments(Side, Side, 0, 0U)]
    [Arguments(Side, Side, 0x60, 1U)]
    public async Task ReadSize_InvalidPlaceableFields_ThrowsInvalidData(int width, int height, int units, uint reserved, CancellationToken cancellationToken)
    {
        byte[] file = [.. PlaceableHeader(0, 0, width, height, units, reserved), .. Simple()];

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a placeable signature that is not followed by the whole header.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_TruncatedPlaceableHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = PlaceableHeader(0, 0, Side, Side, 0x60, 0).AsSpan(0, PlaceableBytes - 1).ToArray();

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<InvalidDataException>();
    }
}
