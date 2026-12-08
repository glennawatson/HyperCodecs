// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.ScreenVideo;

namespace HyperCodecs.Tests;

/// <summary>Checks reading the start of a Screen Video packet.</summary>
public sealed class ScreenVideoHeaderTests
{
    /// <summary>The largest block side.</summary>
    private const int LargestBlock = 256;

    /// <summary>The largest picture side the 12-bit size field holds.</summary>
    private const int LargestImage = 4095;

    /// <summary>A picture width that is not a whole number of blocks.</summary>
    private const int OddWidth = 100;

    /// <summary>A picture height that is not a whole number of blocks.</summary>
    private const int OddHeight = 50;

    /// <summary>The block side of the odd picture.</summary>
    private const int OddBlock = 32;

    /// <summary>The block columns of the odd picture, counting the narrow one.</summary>
    private const int OddColumns = 4;

    /// <summary>The block rows of the odd picture, counting the short one.</summary>
    private const int OddRows = 2;

    /// <summary>Checks the sizes of a version 1 header and the grid they make.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_VersionOneHeader_GivesSizesAndGrid()
    {
        var header = ScreenVideoHeader.Read(ScreenVideoPackets.Header(OddBlock, OddBlock, OddWidth, OddHeight), false);
        await Assert.That(header.BlockWidth).IsEqualTo(OddBlock);
        await Assert.That(header.BlockHeight).IsEqualTo(OddBlock);
        await Assert.That(header.ImageWidth).IsEqualTo(OddWidth);
        await Assert.That(header.ImageHeight).IsEqualTo(OddHeight);
        await Assert.That(header.Columns).IsEqualTo(OddColumns);
        await Assert.That(header.Rows).IsEqualTo(OddRows);
        await Assert.That(header.Length).IsEqualTo(ScreenVideoHeader.VersionOneLength);
        await Assert.That(header.HasPalette).IsFalse();
        await Assert.That(header.HasIntraFrameImage).IsFalse();
    }

    /// <summary>Checks the largest block and picture sizes the fields hold.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LargestSizes_AreRead()
    {
        var header = ScreenVideoHeader.Read(ScreenVideoPackets.Header(LargestBlock, LargestBlock, LargestImage, LargestImage), false);
        await Assert.That(header.BlockWidth).IsEqualTo(LargestBlock);
        await Assert.That(header.BlockHeight).IsEqualTo(LargestBlock);
        await Assert.That(header.ImageWidth).IsEqualTo(LargestImage);
        await Assert.That(header.ImageHeight).IsEqualTo(LargestImage);
    }

    /// <summary>Checks the flags of a version 2 header, and that a version 1 header ignores the byte after its sizes.</summary>
    /// <param name="flags">The flag byte.</param>
    /// <param name="hasPalette">Whether the palette flag is set.</param>
    /// <param name="hasIntraFrame">Whether the second set of blocks flag is set.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false, false)]
    [Arguments(ScreenVideoPackets.HasPalette, true, false)]
    [Arguments(ScreenVideoPackets.HasIntraFrame, false, true)]
    [Arguments(ScreenVideoPackets.HasPalette | ScreenVideoPackets.HasIntraFrame, true, true)]
    public async Task Read_VersionTwoHeader_GivesTheFlags(byte flags, bool hasPalette, bool hasIntraFrame)
    {
        var bytes = ScreenVideoPackets.HeaderVersionTwo(OddBlock, OddBlock, OddWidth, OddHeight, flags);
        var versionTwo = ScreenVideoHeader.Read(bytes, true);
        var versionOne = ScreenVideoHeader.Read(bytes, false);
        await Assert.That(versionTwo.HasPalette).IsEqualTo(hasPalette);
        await Assert.That(versionTwo.HasIntraFrameImage).IsEqualTo(hasIntraFrame);
        await Assert.That(versionTwo.Length).IsEqualTo(ScreenVideoHeader.VersionTwoLength);
        await Assert.That(versionOne.HasPalette).IsFalse();
        await Assert.That(versionOne.HasIntraFrameImage).IsFalse();
    }

    /// <summary>Checks the data that is too short for its header, and pictures with no pixels.</summary>
    /// <param name="length">The bytes of data.</param>
    /// <param name="isVersionTwo">Whether the data is read as version 2.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(ScreenVideoHeader.VersionOneLength - 1, false)]
    [Arguments(ScreenVideoHeader.VersionOneLength, true)]
    public async Task Read_DataTooShort_ThrowsInvalidData(int length, bool isVersionTwo)
    {
        var bytes = ScreenVideoPackets.HeaderVersionTwo(OddBlock, OddBlock, OddWidth, OddHeight, 0)[..length];
        await Assert.That(() => ScreenVideoHeader.Read(bytes, isVersionTwo)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with no width or no height is refused.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, OddHeight)]
    [Arguments(OddWidth, 0)]
    public async Task Read_PictureWithNoPixels_ThrowsInvalidData(int width, int height)
    {
        var bytes = ScreenVideoPackets.Header(OddBlock, OddBlock, width, height);
        await Assert.That(() => ScreenVideoHeader.Read(bytes, false)).Throws<InvalidDataException>();
    }

    /// <summary>Checks where a block lies, including the narrower and shorter blocks at the edges.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task At_BlocksAtTheEdges_AreClipped()
    {
        var header = ScreenVideoHeader.Read(ScreenVideoPackets.Header(OddBlock, OddBlock, OddWidth, OddHeight), false);
        var inside = ScreenVideoBlock.At(header, 1, 0);
        var corner = ScreenVideoBlock.At(header, header.Columns - 1, header.Rows - 1);
        await Assert.That(inside.X).IsEqualTo(OddBlock);
        await Assert.That(inside.Width).IsEqualTo(OddBlock);
        await Assert.That(inside.Height).IsEqualTo(OddBlock);
        await Assert.That(inside.Index(header.Columns)).IsEqualTo(1);
        await Assert.That(corner.Width).IsEqualTo(OddWidth % OddBlock);
        await Assert.That(corner.Height).IsEqualTo(OddHeight % OddBlock);
        await Assert.That(corner.BottomLine).IsEqualTo(OddBlock);
        await Assert.That(corner.Index(header.Columns)).IsEqualTo((header.Columns * header.Rows) - 1);
    }
}
