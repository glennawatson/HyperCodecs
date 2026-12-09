// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using static HyperCodecs.Tests.Svg.SvgTestFile;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks which style elements and rules reach the shapes.</summary>
public sealed class SvgCssSheetTests
{
    /// <summary>Renders one red-or-black rectangle under a style element and reports whether the rule applied.</summary>
    /// <param name="style">The complete style element markup.</param>
    /// <param name="expected">The pixel color of the rectangle.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<style>.a{fill:red}</style>", Red)]
    [Arguments("<style type=\"text/css\">.a{fill:red}</style>", Red)]
    [Arguments("<style type=\"TEXT/CSS\">.a{fill:red}</style>", Red)]
    [Arguments("<style type=\"text/less\">.a{fill:red}</style>", Black)]
    [Arguments("<style media=\"print\">.a{fill:red}</style>", Black)]
    [Arguments("<style media=\"screen\">.a{fill:red}</style>", Red)]
    [Arguments("<style media=\"print, all\">.a{fill:red}</style>", Red)]
    [Arguments("<style media=\"only screen\">.a{fill:red}</style>", Red)]
    [Arguments("<style media=\"  \">.a{fill:red}</style>", Red)]
    [Arguments("<style>.a{fill:red}<b/></style>", Red)]
    [Arguments("<style><![CDATA[.a{fill:red}]]></style>", Red)]
    [Arguments("<style>.a{fill:blue} <![CDATA[.a{fill:red}]]></style>", Red)]
    [Arguments("<style xml:space=\"preserve\"> </style><style>.a{fill:red}</style>", Red)]
    [Arguments("<style/><style>.a{fill:red}</style>", Red)]
    [Arguments("<style>@import url(x.css); .a{fill:red}</style>", Red)]
    [Arguments("<style>@charset \"utf-8\"; .a{fill:red}</style>", Red)]
    [Arguments("<style>.a{fill:red</style>", Red)]
    [Arguments("<style>.a{fill:red}.b</style>", Red)]
    [Arguments("<style>.a{x:1}.a{fill:red}</style>", Red)]
    [Arguments("<style>.a{x:1}</style>", Black)]
    [Arguments("<style>@media screen{.a{fill:red}}</style>", Red)]
    [Arguments("<style>@media print{.a{fill:red}}</style>", Black)]
    [Arguments("<style>@MEDIA screen{.a{fill:red}}</style>", Red)]
    [Arguments("<style>@mediafoo{.a{fill:red}}</style>", Black)]
    [Arguments("<style>@media{.a{fill:red}}</style>", Black)]
    [Arguments("<style>@font-face{src:x}.a{fill:red}</style>", Red)]
    [Arguments("<style>.a,.b{fill:red}</style>", Red)]
    [Arguments("<style>.a,:hover{fill:red}</style>", Black)]
    [Arguments("<style>.a,,.b{fill:red}</style>", Black)]
    [Arguments("<style>{fill:red}</style>", Black)]
    [Arguments("<style>rect{fill:red}</style>", Red)]
    [Arguments("<style>svg > rect{fill:red}</style>", Red)]
    [Arguments("<style>:root rect{fill:red}</style>", Red)]
    [Arguments("<style>.a{fill:blue}.a{fill:red}</style>", Red)]
    [Arguments("<style>.a{fill:red !important}</style>", Red)]
    [Arguments("<style>.a{fill:red;fill:blue}</style>", Blue)]
    [Arguments("<style>.a{ fill : red ; }</style>", Red)]
    [Arguments("<style>/* c */.a/* d */{/* e */fill:red/* f */}</style>", Red)]
    public async Task Render_Stylesheet_AppliesOnlyUsableRules(string style, uint expected, CancellationToken cancellationToken)
    {
        var body = $"{style}<rect class=\"a b\" width=\"16\" height=\"16\"/>";

        await Assert.That(At(Render(body, cancellationToken), 1, 1)).IsEqualTo(expected);
    }

    /// <summary>Stops reading rules that nest media blocks beyond the supported depth.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DeeplyNestedMedia_IgnoresTheRule(CancellationToken cancellationToken)
    {
        const int Depth = 400;
        var css = new StringBuilder();
        for (var level = 0; level < Depth; level++)
        {
            _ = css.Append("@media screen{");
        }

        _ = css.Append(".a{fill:red}").Append('}', Depth);
        var body = $"<style>{css}</style><rect class=\"a\" width=\"16\" height=\"16\"/>";

        await Assert.That(At(Render(body, cancellationToken), 1, 1)).IsEqualTo(Black);
    }
}
