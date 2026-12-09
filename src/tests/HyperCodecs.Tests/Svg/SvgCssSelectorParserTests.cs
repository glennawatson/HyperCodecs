// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks which CSS selectors compile and which are refused.</summary>
public sealed class SvgCssSelectorParserTests
{
    /// <summary>Compiles the supported compound and combinator selectors.</summary>
    /// <param name="selector">The selector text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("rect")]
    [Arguments("#a")]
    [Arguments(".b")]
    [Arguments("rect.b#c")]
    [Arguments("*")]
    [Arguments(":root")]
    [Arguments(":ROOT")]
    [Arguments("a b")]
    [Arguments("a > b")]
    [Arguments("a>b")]
    [Arguments("  a  ")]
    [Arguments("a.b.c")]
    [Arguments("#a#a")]
    [Arguments("#a#b")]
    [Arguments("\\72 ect")]
    [Arguments("\\72\tect")]
    [Arguments("\\72\r\nect")]
    [Arguments("\\72\rect")]
    [Arguments("\\72")]
    [Arguments(".a\\:b")]
    [Arguments(".\\31 0")]
    [Arguments(".\\110000 ")]
    [Arguments(".\\0 ")]
    [Arguments(".\\D800 ")]
    [Arguments(".\\-x")]
    [Arguments(".\\6a ")]
    [Arguments(".\\/")]
    [Arguments(".\\:")]
    [Arguments(".\\@")]
    [Arguments(".\\G")]
    [Arguments(".\\`")]
    [Arguments(".\\g")]
    [Arguments(".\\4F ")]
    [Arguments(".\\6A0g")]
    [Arguments(".\\1234567")]
    [Arguments("é")]
    [Arguments("-a")]
    [Arguments("--a")]
    [Arguments("-\\a")]
    [Arguments("_a-1")]
    [Arguments("/* c */ a")]
    public async Task Read_SupportedSelector_Compiles(string selector) =>
        await Assert.That(SvgCssSelectorParser.Read(selector) is not null).IsTrue();

    /// <summary>Refuses selectors that use unsupported syntax or are incomplete.</summary>
    /// <param name="selector">The selector text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("a >")]
    [Arguments("> a")]
    [Arguments("a:hover")]
    [Arguments("a::before")]
    [Arguments(":not(a)")]
    [Arguments("#")]
    [Arguments(".")]
    [Arguments("a.")]
    [Arguments("a#")]
    [Arguments("a[b]")]
    [Arguments("a ~ b")]
    [Arguments("a+b")]
    [Arguments(".\\")]
    [Arguments(".a\\\n")]
    [Arguments(".a\\\r")]
    [Arguments(".a\\\f")]
    [Arguments("*x")]
    [Arguments("a/* c */b")]
    [Arguments("1a")]
    [Arguments("-1")]
    [Arguments("-")]
    [Arguments("a > > b")]
    public async Task Read_UnsupportedSelector_ReturnsNull(string selector) =>
        await Assert.That(SvgCssSelectorParser.Read(selector) is null).IsTrue();

    /// <summary>Tells identifier starts from other text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether an identifier can start.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", false)]
    [Arguments("a", true)]
    [Arguments("_", true)]
    [Arguments("é", true)]
    [Arguments("\\", true)]
    [Arguments("1", false)]
    [Arguments("-", false)]
    [Arguments("-a", true)]
    [Arguments("--", true)]
    [Arguments("-\\", true)]
    [Arguments("-1", false)]
    [Arguments(".", false)]
    public async Task StartsIdentifier_Text_ReportsTheStart(string text, bool expected) =>
        await Assert.That(SvgCssSelectorParser.StartsIdentifier(text)).IsEqualTo(expected);

    /// <summary>Reads names, decoding escapes and stopping at other characters.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">The decoded name, or null.</param>
    /// <param name="consumed">The number of characters consumed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", null, 0)]
    [Arguments("ab c", "ab", 2)]
    [Arguments("ab\\63 d e", "abcd", 7)]
    [Arguments("a\\", null, 2)]
    [Arguments(".x", null, 0)]
    [Arguments("a\\2e b", "a.b", 6)]
    public async Task ReadName_Text_DecodesTheName(string text, string? expected, int consumed)
    {
        var index = 0;

        var name = SvgCssSelectorParser.ReadName(text, ref index);

        await Assert.That(name).IsEqualTo(expected);
        await Assert.That(index).IsEqualTo(consumed);
    }
}
