// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the CSS delimiter scanner.</summary>
public sealed class SvgCssSyntaxTests
{
    /// <summary>Finds a delimiter only outside comments, strings, escapes and nested groups.</summary>
    /// <param name="text">The CSS text.</param>
    /// <param name="expected">The expected offset of the first top-level semicolon.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a;b", 1)]
    [Arguments("(a;b);c", 5)]
    [Arguments("[a;b];c", 5)]
    [Arguments("{a;b};c", 5)]
    [Arguments("'a;b';c", 5)]
    [Arguments("\"a;b\";c", 5)]
    [Arguments("'a\\';b';c", 7)]
    [Arguments("'a\\", 3)]
    [Arguments("'a\nb;c", 4)]
    [Arguments("'a\rb;c", 4)]
    [Arguments("'a\fb;c", 4)]
    [Arguments("\\;;", 2)]
    [Arguments("\\", 1)]
    [Arguments("/*;*/;", 5)]
    [Arguments("/*;", 3)]
    [Arguments("/ ;", 2)]
    [Arguments(");", 1)]
    [Arguments("a", 1)]
    [Arguments("", 0)]
    public async Task Boundary_Semicolon_SkipsNestedText(string text, int expected) =>
        await Assert.That(SvgCssSyntax.Boundary(text, ";")).IsEqualTo(expected);

    /// <summary>Reports whether whitespace was skipped and leaves comments out of the answer.</summary>
    /// <param name="text">The CSS text.</param>
    /// <param name="spaced">Whether whitespace occurred.</param>
    /// <param name="expected">The cursor after skipping.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("  a", true, 2)]
    [Arguments("/*x*/a", false, 5)]
    [Arguments("/*x*/ /*y*/ a", true, 12)]
    [Arguments("/*open", false, 6)]
    [Arguments("a", false, 0)]
    [Arguments("", false, 0)]
    [Arguments("/a", false, 0)]
    public async Task SkipTrivia_Text_ReportsWhitespace(string text, bool spaced, int expected)
    {
        var index = 0;

        var actual = SvgCssSyntax.SkipTrivia(text, ref index);

        await Assert.That(actual).IsEqualTo(spaced);
        await Assert.That(index).IsEqualTo(expected);
    }

    /// <summary>Replaces comments with spaces and keeps comment-like text inside strings.</summary>
    /// <param name="text">The CSS text.</param>
    /// <param name="expected">The expected text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a", "a")]
    [Arguments("a/*x*/b", "a b")]
    [Arguments("'/*x*/'", "'/*x*/'")]
    [Arguments("a/*open", "a ")]
    [Arguments("a\\/*x", "a\\/*x")]
    public async Task WithoutComments_Text_ReplacesComments(string text, string expected) =>
        await Assert.That(SvgCssSyntax.WithoutComments(text.AsMemory()).ToString()).IsEqualTo(expected);
}
