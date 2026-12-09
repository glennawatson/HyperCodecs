// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks that altered and cut-short EPS files are rejected or decoded inside their output.</summary>
public sealed class EpsImagesFuzzTests
{
    /// <summary>The number of generated cases per test.</summary>
    private const int Samples = 2048;

    /// <summary>The marker written around the output.</summary>
    private const byte Canary = 0x5A;

    /// <summary>The number of guard bytes after the output.</summary>
    private const int Guard = 0x08;

    /// <summary>The pixels in the output that the decoder may write.</summary>
    private const int OutputPixels = 0x400;

    /// <summary>The side of the artwork seed.</summary>
    private const int Side = 8;

    /// <summary>Changes one byte of a valid file and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_AlteredByte_RejectsOrStaysInsideTheOutput(CancellationToken cancellationToken)
    {
        var seeds = Seeds();
        Gen.Select(Gen.Int[0, seeds.Length - 1], Gen.Int[0, int.MaxValue], Gen.Byte, static (seed, position, value) => new Alteration(seed, position, value))
            .Sample(alteration => DecodesSafely(Altered(seeds, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid file short and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_CutShort_RejectsOrStaysInsideTheOutput(CancellationToken cancellationToken)
    {
        var seeds = Seeds();
        Gen.Select(Gen.Int[0, seeds.Length - 1], Gen.Int[0, int.MaxValue], static (seed, position) => new Alteration(seed, position, 0))
            .Sample(alteration => DecodesSafely(seeds[alteration.Seed][..(alteration.Position % seeds[alteration.Seed].Length)], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Builds valid files that reach artwork, previews and the DOS container.</summary>
    /// <returns>The seed files.</returns>
    private static byte[][] Seeds()
    {
        var artwork = Artwork(
            Side,
            Side,
            "gsave 1 0 0 setrgbcolor 2 2 4 4 rectfill grestore",
            "0.5 setgray 1 setlinewidth 1 setlinecap 1 setlinejoin 10 setmiterlimit",
            "1 1 moveto 7 1 lineto 7 7 rlineto 1 1 2 2 3 3 curveto closepath stroke",
            "2 2 translate 2 2 scale 45 rotate 0 0 1 1 rectstroke",
            "newpath 0 0 moveto 1 1 1 1 1 1 rcurveto eofill showpage");
        var preview = Preview(Side, 0x02, 0x08, "%00112233445566778899AABBCCDDEEFF");
        var packed = Preview(Side, 0x02, 0x02, "%E4E4", "%1B1B");
        var counted = Text(Header, "%%BoundingBox: 0 0 4 4", "%%EndComments", "%%BeginData: 2 Hex Lines", "%%BoundingBox: 9 9 9 9", "%%EndData", "%%Trailer", "%%EOF");
        var dos = DosWithPreview(artwork, [], 0);
        return [artwork, preview, packed, counted, dos];
    }

    /// <summary>Applies an alteration to a copy of its seed file.</summary>
    /// <param name="seeds">The valid files.</param>
    /// <param name="alteration">The change.</param>
    /// <returns>The altered copy.</returns>
    private static byte[] Altered(byte[][] seeds, Alteration alteration)
    {
        var copy = seeds[alteration.Seed].ToArray();
        copy[alteration.Position % copy.Length] = alteration.Value;
        return copy;
    }

    /// <summary>Decodes into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <exception cref="InvalidOperationException">The decoder wrote past the output.</exception>
    private static void DecodesSafely(byte[] source, CancellationToken cancellationToken)
    {
        var output = new byte[(OutputPixels * ImageSize.PixelBytes) + Guard];
        Array.Fill(output, Canary, OutputPixels * ImageSize.PixelBytes, Guard);
        DecodeAndIgnoreDocumentedFailures(source, output, cancellationToken);
        if (output.AsSpan(OutputPixels * ImageSize.PixelBytes).ContainsAnyExcept(Canary))
        {
            throw new InvalidOperationException("The decoder wrote past the output.");
        }
    }

    /// <summary>Reads the bounds, size and pixels and swallows the documented failures of damaged files.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="output">The guarded output.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    private static void DecodeAndIgnoreDocumentedFailures(byte[] source, byte[] output, CancellationToken cancellationToken)
    {
        try
        {
            _ = EpsImages.GetBoundingBox(source, cancellationToken);
            _ = EpsImages.GetSize(source, cancellationToken);
            _ = EpsImages.Decode(source, output.AsSpan(0, OutputPixels * ImageSize.PixelBytes), cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException)
        {
            // A damaged file is allowed to fail as long as nothing is written outside the output.
        }
    }

    /// <summary>One changed byte.</summary>
    /// <param name="Seed">The index of the seed file.</param>
    /// <param name="Position">The position, wrapped to the file length.</param>
    /// <param name="Value">The new value.</param>
    private readonly record struct Alteration(int Seed, int Position, byte Value);
}
