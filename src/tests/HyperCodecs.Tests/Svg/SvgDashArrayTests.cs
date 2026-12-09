// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks dash list and dash length reading.</summary>
public sealed class SvgDashArrayTests
{
    /// <summary>The count of the inherited list.</summary>
    private const int InheritedCount = 9;

    /// <summary>Counts the entries of valid lists and resets for the none keywords.</summary>
    /// <param name="text">The list text.</param>
    /// <param name="count">The expected entry count.</param>
    /// <param name="intervals">The expected painted interval count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("none", 0, 0)]
    [Arguments("initial", 0, 0)]
    [Arguments("5 3", 2, 1)]
    [Arguments("5,3,2", 3, 3)]
    [Arguments("5 , 3", 2, 1)]
    [Arguments("5px 10%", 2, 1)]
    [Arguments("4", 1, 1)]
    [Arguments("5 ", 1, 1)]
    public async Task Read_ValidList_CountsTheEntries(string text, int count, int intervals)
    {
        var array = SvgDashArray.Read(text.AsMemory(), new(default, InheritedCount));

        await Assert.That(array.Count).IsEqualTo(count);
        await Assert.That(array.IntervalCount).IsEqualTo(intervals);
    }

    /// <summary>Keeps the inherited list when the text is empty, negative or malformed.</summary>
    /// <param name="text">The list text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(",5")]
    [Arguments("5,")]
    [Arguments("5, ")]
    [Arguments("-1")]
    [Arguments("abc")]
    [Arguments("5 abc")]
    [Arguments("5 ,,3")]
    public async Task Read_InvalidList_KeepsTheInheritedList(string text) =>
        await Assert.That(SvgDashArray.Read(text.AsMemory(), new(default, InheritedCount)).Count).IsEqualTo(InheritedCount);

    /// <summary>Reads a dash offset, using initial for zero and the inherited value for bad text.</summary>
    /// <param name="text">The offset text.</param>
    /// <param name="expected">The expected value.</param>
    /// <param name="relative">Whether the offset is a percentage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("initial", 0F, false)]
    [Arguments("4", 4F, false)]
    [Arguments("50%", 0.5F, true)]
    [Arguments("bogus", 7F, false)]
    public async Task Read_Offset_ReturnsTheLength(string text, float expected, bool relative)
    {
        var length = SvgDashLength.Read(text, new(0x07, false));

        await Assert.That(length.Value).IsEqualTo(expected);
        await Assert.That(length.Relative).IsEqualTo(relative);
    }
}
