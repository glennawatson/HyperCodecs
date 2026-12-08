// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Exif;

namespace HyperCodecs.Tests;

/// <summary>Checks the lookup of Exif directory offsets.</summary>
public sealed class ExifDirectoryOffsetsTests
{
    /// <summary>Returns the stored offset of each defined directory.</summary>
    /// <param name="directory">The directory to look up.</param>
    /// <param name="expected">The offset stored for that directory.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ExifDirectory.Primary, 1U)]
    [Arguments(ExifDirectory.Exif, 2U)]
    [Arguments(ExifDirectory.GlobalPositioningSystem, 3U)]
    [Arguments(ExifDirectory.Interoperability, 4U)]
    [Arguments(ExifDirectory.Thumbnail, 5U)]
    public async Task GetOffset_DefinedDirectory_ReturnsItsOffset(ExifDirectory directory, uint expected)
    {
        var offsets = new ExifDirectoryOffsets(0x01, 0x02, 0x03, 0x04, 0x05);
        await Assert.That(offsets.GetOffset(directory)).IsEqualTo(expected);
    }

    /// <summary>Rejects a directory that is not defined.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetOffset_UndefinedDirectory_Throws()
    {
        var offsets = new ExifDirectoryOffsets(0x01, 0x02, 0x03, 0x04, 0x05);
        await Assert.That(() => offsets.GetOffset((ExifDirectory)byte.MaxValue)).Throws<ArgumentOutOfRangeException>();
    }
}
