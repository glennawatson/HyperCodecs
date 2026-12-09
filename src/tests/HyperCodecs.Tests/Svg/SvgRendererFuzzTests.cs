// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks that altered and cut-short SVG documents are rejected or rendered inside their output.</summary>
public sealed class SvgRendererFuzzTests
{
    /// <summary>The number of generated cases per test.</summary>
    private const int Samples = 2048;

    /// <summary>The marker written around the output.</summary>
    private const byte Canary = 0x5A;

    /// <summary>The number of guard bytes after the output.</summary>
    private const int Guard = 0x08;

    /// <summary>The side of the canvas.</summary>
    private const int Side = 16;

    /// <summary>Changes one byte of a valid document and renders it.</summary>
    /// <param name="cancellationToken">Cancels generation and rendering.</param>
    [Test]
    public void Render_AlteredByte_RejectsOrStaysInsideTheOutput(CancellationToken cancellationToken)
    {
        var seeds = Seeds();
        Gen.Select(Gen.Int[0, seeds.Length - 1], Gen.Int[0, int.MaxValue], Gen.Byte, static (seed, position, value) => new Alteration(seed, position, value))
            .Sample(alteration => RendersSafely(Altered(seeds, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid document short and renders it.</summary>
    /// <param name="cancellationToken">Cancels generation and rendering.</param>
    [Test]
    public void Render_CutShort_RejectsOrStaysInsideTheOutput(CancellationToken cancellationToken)
    {
        var seeds = Seeds();
        Gen.Select(Gen.Int[0, seeds.Length - 1], Gen.Int[0, int.MaxValue], static (seed, position) => new Alteration(seed, position, 0))
            .Sample(alteration => RendersSafely(seeds[alteration.Seed][..(alteration.Position % seeds[alteration.Seed].Length)], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Builds valid documents that reach shapes, strokes, dashes, gradients, clips, styles and references.</summary>
    /// <returns>The seed documents.</returns>
    private static byte[][] Seeds()
    {
        const string Shapes =
            "<rect width=\"8\" height=\"8\" rx=\"2\" fill=\"red\" stroke=\"blue\" stroke-width=\"2\"/><circle cx=\"8\" cy=\"8\" r=\"4\" fill=\"url(#g)\" opacity=\"0.5\"/>"
            + "<path d=\"M1 1L9 1Q9 9 1 9C2 2 3 3 4 4A2 2 0 0 1 8 8Z\" stroke=\"black\" stroke-dasharray=\"2 1\" stroke-linecap=\"round\" fill=\"none\"/>";
        const string Defs =
            "<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/></linearGradient>"
            + "<clipPath id=\"c\"><rect width=\"8\" height=\"8\"/></clipPath><symbol id=\"s\" viewBox=\"0 0 2 2\"><rect width=\"2\" height=\"2\"/></symbol></defs>";
        const string Styled = "<style>.a{fill:green}rect{stroke:red}</style><g class=\"a\" clip-path=\"url(#c)\" transform=\"rotate(10)\"><use href=\"#s\" width=\"6\" height=\"6\"/></g>";
        var plain = Document($"{Defs}{Shapes}{Styled}");
        var image = Document("<image width=\"4\" height=\"4\" href=\"data:image/png;base64,iVBORw0KGgo=\"/>");
        return [plain, image, SvgTestFile.Compress(Encoding.UTF8.GetString(plain)), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray()];
    }

    /// <summary>Wraps markup in a root element and encodes it.</summary>
    /// <param name="body">The child markup.</param>
    /// <returns>The document bytes.</returns>
    private static byte[] Document(string body) => Encoding.UTF8.GetBytes(SvgTestFile.Document(body));

    /// <summary>Applies an alteration to a copy of its seed document.</summary>
    /// <param name="seeds">The valid documents.</param>
    /// <param name="alteration">The change.</param>
    /// <returns>The altered copy.</returns>
    private static byte[] Altered(byte[][] seeds, Alteration alteration)
    {
        var copy = seeds[alteration.Seed].ToArray();
        copy[alteration.Position % copy.Length] = alteration.Value;
        return copy;
    }

    /// <summary>Renders into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="source">The document bytes.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <exception cref="InvalidOperationException">The renderer wrote past the output.</exception>
    private static void RendersSafely(byte[] source, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        var length = size.RedGreenBlueAlphaByteCount;
        var output = new byte[length + Guard];
        Array.Fill(output, Canary, length, Guard);
        try
        {
            SvgRenderer.Render(source, size, output.AsSpan(0, length), cancellationToken);
        }
        catch (InvalidDataException)
        {
            // A damaged document is allowed to fail as long as nothing is written outside the output.
        }

        if (output.AsSpan(length).ContainsAnyExcept(Canary))
        {
            throw new InvalidOperationException("The renderer wrote past the output.");
        }
    }

    /// <summary>One changed byte.</summary>
    /// <param name="Seed">The index of the seed document.</param>
    /// <param name="Position">The position, wrapped to the document length.</param>
    /// <param name="Value">The new value.</param>
    private readonly record struct Alteration(int Seed, int Position, byte Value);
}
