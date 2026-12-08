// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks local stylesheet matching and the author cascade through SVG rendering.</summary>
public sealed class SvgStylesheetTests
{
    /// <summary>The number of one-pixel columns in the test viewport.</summary>
    private const int Width = 8;

    /// <summary>An opaque red pixel in little-endian RGBA8 order.</summary>
    private const uint Red = 0xFF0000FF;

    /// <summary>An opaque lime pixel in little-endian RGBA8 order.</summary>
    private const uint Lime = 0xFF00FF00;

    /// <summary>An opaque blue pixel in little-endian RGBA8 order.</summary>
    private const uint Blue = 0xFFFF0000;

    /// <summary>An opaque yellow pixel in little-endian RGBA8 order.</summary>
    private const uint Yellow = 0xFF00FFFF;

    /// <summary>An opaque black pixel in little-endian RGBA8 order.</summary>
    private const uint Black = 0xFF000000;

    /// <summary>The generated flag that makes a candidate important.</summary>
    private const int ImportantBit = 2;

    /// <summary>The independent test model's priority boost for important declarations.</summary>
    private const int ImportantBoost = 8;

    /// <summary>The common viewport used to isolate each visible result into one pixel.</summary>
    private static readonly ImageSize Size = new(Width, 1);

    /// <summary>Checks a later stylesheet against presentation attributes, normal inline declarations and important declarations.</summary>
    /// <param name="gzip">Whether to pass the same XML through the SVGZ entry path.</param>
    /// <param name="cancellationToken">Cancels XML processing and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Render_LaterStylesheet_AppliesCascadeAndPriority(bool gzip, CancellationToken cancellationToken)
    {
        var source = """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:s="http://www.w3.org/2000/svg">
              <rect x="0" width="1" height="1" class="chip" fill="red"/>
              <rect x="1" width="1" height="1" class="chip" id="chosen"/>
              <rect x="2" width="1" height="1" class="chip" style="FILL:yellow"/>
              <rect x="3" width="1" height="1" class="urgent" style="fill:blue"/>
              <rect x="4" width="1" height="1" class="urgent" style="fill:yellow ! IMPORTANT;fill:blue"/>
              <rect x="5" width="1" height="1" class="valid" style="fill:unknown; fill:rebeccawrong !important"/>
              <rect x="6" width="1" height="1" class="chipset"/>
              <rect x="7" width="1" height="1" class="tie"/>
              <s:style><![CDATA[
                #chosen { fill: red; }
                rect { fill: lime; }
                .chip { fill: blue; }
                .urgent { fill: red ! /* CSS comment */ important; }
                .valid { fill: blue; fill: no-such-color; }
                .tie { fill: red; }
              ]]></s:style>
              <style>.tie { fill: yellow; }</style>
            </svg>
            """u8;
        var pixels = Render(gzip ? Compress(source) : source.ToArray(), cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Blue, Red, Yellow, Red, Yellow, Blue, Lime, Yellow])).IsTrue();
    }

    /// <summary>Resolves forward references by document order while applying a later stylesheet.</summary>
    /// <param name="gzip">Whether to use the compressed input path.</param>
    /// <param name="cancellationToken">Cancels parsing and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Render_StylesheetAndReferences_PreservesFirstDefinition(bool gzip, CancellationToken cancellationToken)
    {
        var xml = """
            <svg xmlns="http://www.w3.org/2000/svg">
              <use href="#sample"/>
              <use href="#sample" x="1"/>
              <use href="#sample" x="2"/>
              <use href="#other" x="3"/>
              <use href="#other" x="4"/>
              <use href="#other" x="5"/>
              <defs>
                <g id="sample"><rect class="ink" width="1" height="1"/></g>
                <g id="sample"><rect width="1" height="1" fill="red"/></g>
                <rect id="other" width="1" height="1" fill="blue"/>
              </defs>
              <style>.ink { <![CDATA[ fill: lime; ]]> }</style>
            </svg>
            """u8;
        byte[] source = [.. "\uFEFF"u8, .. xml];
        var pixels = Render(gzip ? Compress(source) : source, cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Lime, Lime, Lime, Blue, Blue, Blue, 0U, 0U])).IsTrue();
    }

    /// <summary>Matches compounds, child and descendant chains, escapes and unconditional screen rules.</summary>
    /// <param name="cancellationToken">Cancels CSS matching and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ComplexSelectors_MatchesSourceAncestry(CancellationToken cancellationToken)
    {
        var source = """
            <svg xmlns="http://www.w3.org/2000/svg">
              <style><![CDATA[
                @media print { rect { fill: blue; } }
                @media screen { :root > rect, .item { fill: red; }
                  g.outer > g.inner .target { fill: lime; }
                  .a/**/.b { fill: yellow; }
                  #\31 hero { \66 ill: blue; }
                }
                @supports (position: absolute) { rect { fill: blue } }
                .item, :unsupported { fill: yellow; }
              ]]></style>
              <rect width="1" height="1" x="0"/>
              <g class="outer"><g class="inner"><g class="inner"><rect class="item target" width="1" height="1" x="1"/></g></g></g>
              <g class="outer"><g><g class="inner"><rect class="item target" width="1" height="1" x="2"/></g></g></g>
              <g><rect class="a b" width="1" height="1" x="3"/></g>
              <g class="a"><rect class="b" width="1" height="1" x="4"/></g>
              <rect id="1hero" width="1" height="1" x="5"/>
            </svg>
            """u8;
        var pixels = Render(source.ToArray(), cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Red, Lime, Red, Yellow, Black, Blue, 0U, 0U])).IsTrue();
    }

    /// <summary>Resolves selector ancestry inside SVG 2 use instances without inheriting outside selector matches.</summary>
    /// <param name="cancellationToken">Cancels resolving references and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_UseInstance_UsesOnlyItsShadowAncestry(CancellationToken cancellationToken)
    {
        var source = """
            <svg xmlns="http://www.w3.org/2000/svg">
              <style>
                defs .from-source { fill: red; }
                .from-source { fill: blue; }
                g#tile > .inside { fill: lime; }
                .host { fill: yellow; }
              </style>
              <defs>
                <g id="tile">
                  <rect class="from-source" width="1" height="1"/>
                  <rect class="inside" x="1" width="1" height="1"/>
                  <rect x="2" width="1" height="1"/>
                </g>
              </defs>
              <use class="host" href="#tile"/>
            </svg>
            """u8;
        var pixels = Render(source.ToArray(), cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Blue, Lime, Yellow, 0U, 0U, 0U, 0U, 0U])).IsTrue();
    }

    /// <summary>Checks that a repeated rectangle keeps shadow selector scope, use translation, and local clipping.</summary>
    /// <param name="cancellationToken">Cancels source resolution and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RepeatedGroupedRectangle_UsesCurrentInstanceStyleAndClip(CancellationToken cancellationToken)
    {
        var source = """
            <svg xmlns="http://www.w3.org/2000/svg">
              <style>
                .outer .ink { fill: yellow !important; }
                .first > use, .later > use { color: red; }
                .blue > use { color: blue; }
                #tile > .ink { fill: currentColor; }
              </style>
              <defs>
                <g id="tile" transform="translate(1)"><rect class="ink" width="1" height="1"/></g>
                <clipPath id="clip"><rect x="5" width="1" height="1"/></clipPath>
              </defs>
              <g class="first outer"><use href="#tile" x="-1"/><use href="#tile"/></g>
              <g class="later outer"><use href="#tile" x="1"/></g>
              <g class="blue outer"><use href="#tile" x="2"/></g>
              <g class="later outer"><use href="#tile" x="3" clip-path="url(#clip)"/><use href="#tile" x="4"/></g>
            </svg>
            """u8;
        var pixels = Render(source.ToArray(), cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Red, Red, Red, Blue, 0U, Red, 0U, 0U])).IsTrue();
    }

    /// <summary>Checks geometry percentages across two viewport widths in the same render.</summary>
    /// <param name="cancellationToken">Cancels source resolution and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RepeatedRectangle_ResolvesPercentagesInEachViewport(CancellationToken cancellationToken)
    {
        var source = """
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs><rect id="tile" width="25%" height="1" fill="lime"/></defs>
              <use href="#tile"/>
              <use href="#tile" x="2"/>
              <svg x="4" width="4" height="1"><use href="#tile"/></svg>
              <use href="#tile" x="6"/>
            </svg>
            """u8;
        var pixels = Render(source.ToArray(), cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Lime, Lime, Lime, Lime, Lime, 0U, Lime, Lime])).IsTrue();
    }

    /// <summary>Verifies that CSS-wide values recover the original inheritance and initial presentation state.</summary>
    /// <param name="cancellationToken">Cancels CSS resolution and painting.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_WideKeywords_OverridePresentationAttributes(CancellationToken cancellationToken)
    {
        var source = """
            <svg xmlns="http://www.w3.org/2000/svg">
              <style>
                .inherited { fill: inherit; }
                .defaulted { fill: initial; }
                .fallback { fill: unset; }
                .reset { display: unset; }
              </style>
              <g fill="red">
                <rect class="inherited" fill="lime" width="1" height="1"/>
                <rect class="defaulted" fill="lime" x="1" width="1" height="1"/>
                <rect class="fallback" fill="lime" x="2" width="1" height="1"/>
                <rect class="reset" display="none" x="3" width="1" height="1"/>
              </g>
            </svg>
            """u8;
        var pixels = Render(source.ToArray(), cancellationToken);

        await Assert.That(pixels.AsSpan().SequenceEqual([Red, Black, Red, Red, 0U, 0U, 0U, 0U])).IsTrue();
    }

    /// <summary>Generates competing author declarations and checks the result against an independent priority calculation.</summary>
    /// <param name="cancellationToken">Cancels painting the generated rule sets.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Render_GeneratedCascade_PicksHighestPriority(CancellationToken cancellationToken)
    {
        const int Cases = 96;
        const int Arity = 5;
        const string Seed = "0N0XIzNsQ0O2";
        return Gen.Byte.Array[Arity].SampleAsync(bytes => CheckCascadeAsync(bytes, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks one generated stylesheet against separate priority weights for rule specificity and importance.</summary>
    /// <param name="flags">The generated importance and involvement flags.</param>
    /// <param name="cancellationToken">Cancels processing the generated document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task CheckCascadeAsync(byte[] flags, CancellationToken cancellationToken)
    {
        const int FirstClass = 2;
        const int Identifier = 3;
        var winner = 0;
        var xml = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg'><style>");
        Candidate[] candidates =
        [
            new("rect", "red", Red, 1),
            new(".target", "lime", Lime, FirstClass),
            new("#element", "blue", Blue, Identifier),
            new(".target", "yellow", Yellow, FirstClass),
        ];
        var expected = Black;
        for (var index = 0; index < candidates.Length; index++)
        {
            ref readonly var candidate = ref candidates[index];
            if ((flags[index] & 1) == 0)
            {
                continue;
            }

            var important = (flags[index] & ImportantBit) != 0;
            var priority = (important ? ImportantBoost : 0) + candidate.Specificity;
            _ = xml.Append(candidate.Selector).Append("{fill:").Append(candidate.Value).Append(important ? " !important}" : "}");
            if (priority < winner)
            {
                continue;
            }

            winner = priority;
            expected = candidate.Color;
        }

        _ = xml.Append("</style><rect id='element' class='target' width='1' height='1'");
        expected = AppendInline(xml, flags[^1], winner, expected);

        _ = xml.Append("/></svg>");
        await Assert.That(Render(xml.ToString(), cancellationToken)[0]).IsEqualTo(expected);
    }

    /// <summary>Adds the generated inline declaration and updates the independently predicted fill.</summary>
    /// <param name="xml">The document on the target's start tag.</param>
    /// <param name="flags">The presence and importance flags for the inline declaration.</param>
    /// <param name="winningPriority">The highest priority from the stylesheet.</param>
    /// <param name="fill">The fill chosen by the stylesheet.</param>
    /// <returns>The predicted inline or stylesheet fill.</returns>
    private static uint AppendInline(StringBuilder xml, byte flags, int winningPriority, uint fill)
    {
        const int Inline = 4;
        if ((flags & 1) == 0)
        {
            return fill;
        }

        var important = (flags & ImportantBit) != 0;
        _ = xml.Append(important ? " style='fill:black!important'" : " style='fill:black'");
        return (important ? ImportantBoost : 0) + Inline >= winningPriority ? Black : fill;
    }

    /// <summary>Renders UTF-8 XML into packed pixel words for comparison.</summary>
    /// <param name="xml">The SVG text.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The interpreted little-endian pixel words.</returns>
    private static uint[] Render(string xml, CancellationToken cancellationToken) => Render(Encoding.UTF8.GetBytes(xml), cancellationToken);

    /// <summary>Renders encoded SVG or SVGZ into packed pixel words for comparison.</summary>
    /// <param name="source">The encoded SVG or SVGZ.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The interpreted little-endian pixel words.</returns>
    private static uint[] Render(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(source, Size, pixels, cancellationToken);
        var words = new uint[Size.Width];
        for (var index = 0; index < words.Length; index++)
        {
            words[index] = BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(index * sizeof(uint)));
        }

        return words;
    }

    /// <summary>Creates an in-memory SVGZ fixture.</summary>
    /// <param name="source">The UTF-8 source document.</param>
    /// <returns>The gzip bytes.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> source)
    {
        using var destination = new MemoryStream();
        using (var gzip = new GZipStream(destination, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(source);
        }

        return destination.ToArray();
    }

    /// <summary>A possible source of the generated fill declaration.</summary>
    /// <param name="Selector">The CSS selector.</param>
    /// <param name="Value">The CSS colour spelling.</param>
    /// <param name="Color">The expected packed pixel value.</param>
    /// <param name="Specificity">Its independently ranked specificity.</param>
    private readonly record struct Candidate(string Selector, string Value, uint Color, int Specificity);
}
