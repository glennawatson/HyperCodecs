// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests the source formats of H.263 and the sizes a custom picture may have.</summary>
public sealed class H263FormatTests
{
    /// <summary>The width of the custom pictures of the group tests.</summary>
    private const int Width = 64;

    /// <summary>A width that is not a multiple of 16.</summary>
    private const int PartialWidth = 20;

    /// <summary>A height that is not a multiple of 16.</summary>
    private const int PartialHeight = 36;

    /// <summary>The macroblock columns that cover the partial width.</summary>
    private const int PartialColumns = 2;

    /// <summary>The macroblock rows that cover the partial height.</summary>
    private const int PartialRows = 3;

    /// <summary>Checks that each standard size gives its source format code, and that a height that does not match gives none.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="expected">The source format code, or zero.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(128, 96, 1)]
    [Arguments(128, 97, 0)]
    [Arguments(176, 144, 2)]
    [Arguments(176, 145, 0)]
    [Arguments(352, 288, 3)]
    [Arguments(352, 289, 0)]
    [Arguments(704, 576, 4)]
    [Arguments(704, 577, 0)]
    [Arguments(1408, 1152, 5)]
    [Arguments(1408, 1153, 0)]
    [Arguments(100, 100, 0)]
    [Arguments(2_048, 1_152, 0)]
    [Arguments(160, 144, 0)]
    [Arguments(500, 288, 0)]
    [Arguments(1_000, 288, 0)]
    [Arguments(0, 0, 0)]
    public async Task FindCode_Size_GivesTheSourceFormatOrZero(int width, int height, int expected) => await Assert.That(H263Format.FindCode(width, height)).IsEqualTo(expected);

    /// <summary>Checks which custom sizes are valid.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="expected">Whether the size is valid.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(4, 4, true)]
    [Arguments(2_048, 1_152, true)]
    [Arguments(0, 4, false)]
    [Arguments(4, 0, false)]
    [Arguments(2_052, 4, false)]
    [Arguments(4, 1_156, false)]
    [Arguments(6, 4, false)]
    [Arguments(4, 6, false)]
    public async Task IsValidSize_Size_ChecksTheRangeAndTheMultipleOfFour(int width, int height, bool expected) =>
        await Assert.That(H263Format.IsValidSize(width, height)).IsEqualTo(expected);

    /// <summary>Checks the macroblock rows in a group for custom pictures of each height.</summary>
    /// <param name="height">The height.</param>
    /// <param name="rows">The rows in a group.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(400, 1)]
    [Arguments(404, 2)]
    [Arguments(800, 2)]
    [Arguments(804, 4)]
    public async Task FromCustomSize_Height_GivesTheRowsInAGroup(int height, int rows) => await Assert.That(H263Format.FromCustomSize(Width, height).RowsPerGroup).IsEqualTo(rows);

    /// <summary>Checks that a source format code that is reserved is refused.</summary>
    /// <param name="code">The code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(6)]
    public async Task FromCode_ReservedCode_ThrowsInvalidData(int code) => await Assert.That(() => H263Format.FromCode(code)).Throws<InvalidDataException>();

    /// <summary>Checks the macroblocks of a picture whose sides are not multiples of 16.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Columns_PictureWithPartialMacroblocks_RoundsUp()
    {
        var format = H263Format.FromCustomSize(PartialWidth, PartialHeight);
        await Assert.That(format.Columns).IsEqualTo(PartialColumns);
        await Assert.That(format.Rows).IsEqualTo(PartialRows);
        await Assert.That(format.RequiresCrop).IsTrue();
    }
}
