// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the number list reader used by paths and point lists.</summary>
public sealed class SvgNumbersTests
{
    /// <summary>Measures the longest number at the start of the text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The number of characters in the number.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", 0)]
    [Arguments("12px", 2)]
    [Arguments("-1.5e+3x", 7)]
    [Arguments("+.5", 3)]
    [Arguments("1.", 2)]
    [Arguments("1e", 2)]
    [Arguments("1E-", 3)]
    [Arguments("e5", 2)]
    [Arguments("-", 1)]
    [Arguments("12e", 3)]
    public async Task NumberLength_Text_CoversTheNumber(string text, int expected) =>
        await Assert.That(SvgNumbers.NumberLength(text)).IsEqualTo(expected);

    /// <summary>Reads numbers that touch signs and points, with commas and spaces between them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PackedNumbers_SplitsAtSignsAndPoints() =>
        await Assert.That(ReadAll("1-2.5.5, 3e1  -4")).IsEqualTo("1|-2.5|0.5|30|-4");

    /// <summary>Refuses text that is not a finite number.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("x")]
    [Arguments("")]
    [Arguments("-")]
    [Arguments("1e39")]
    [Arguments("1,")]
    [Arguments("1 ,")]
    public async Task Read_NotANumber_ThrowsInvalidData(string text) =>
        await Assert.That(() => ReadTwo(text)).Throws<InvalidDataException>();

    /// <summary>Reads arc flags that sit next to each other and refuses other characters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flag_AdjacentFlags_ReadsEachCharacter() =>
        await Assert.That(ReadFlags("10")).IsEqualTo("True|False");

    /// <summary>Refuses a flag that is missing or is not zero or one.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("2")]
    [Arguments("x")]
    public async Task Flag_NotAFlag_ThrowsInvalidData(string text) =>
        await Assert.That(() => ReadFlags(text)).Throws<InvalidDataException>();

    /// <summary>Tells a command letter from a number.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether the next token is a command.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", false)]
    [Arguments("  M 1", true)]
    [Arguments("1", false)]
    public async Task AtCommand_Text_ReportsALetter(string text, bool expected) =>
        await Assert.That(new SvgNumbers(text).AtCommand).IsEqualTo(expected);

    /// <summary>Reads two coordinates at a time until the list ends.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The coordinates joined with bars.</returns>
    private static string ReadAll(string text)
    {
        var numbers = new SvgNumbers(text);
        var values = new List<string>();
        while (!numbers.Finished)
        {
            values.Add(numbers.Read().ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return string.Join('|', values);
    }

    /// <summary>Reads a coordinate pair.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The first coordinate.</returns>
    private static float ReadTwo(string text)
    {
        var numbers = new SvgNumbers(text);
        return numbers.Point().X;
    }

    /// <summary>Reads two flags.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The flags joined with a bar.</returns>
    private static string ReadFlags(string text)
    {
        var numbers = new SvgNumbers(text);
        var first = numbers.Flag();
        return $"{first}|{numbers.Flag()}";
    }
}
