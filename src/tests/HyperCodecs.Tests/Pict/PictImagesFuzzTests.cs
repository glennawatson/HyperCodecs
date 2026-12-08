// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;
using static HyperCodecs.Tests.Pict.PictTestFile;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks that altered and cut-short QuickDraw pictures are rejected or drawn inside their output.</summary>
public sealed class PictImagesFuzzTests
{
    /// <summary>The number of generated cases per test.</summary>
    private const int Samples = 1024;

    /// <summary>The marker written around the output.</summary>
    private const byte Canary = 0x5A;

    /// <summary>The number of guard bytes after the output.</summary>
    private const int Guard = 0x08;

    /// <summary>The largest picture in pixels that the tests decode.</summary>
    private const int LargestPicture = 0x1000;

    /// <summary>The width and height of the seed picture.</summary>
    private const int Side = 0x08;

    /// <summary>Changes one byte of a valid picture and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_AlteredByte_RejectsOrStaysInsideTheFrame(CancellationToken cancellationToken)
    {
        var seed = Seed();
        Gen.Select(Gen.Int[0, seed.Length - 1], Gen.Byte, static (offset, value) => new Alteration(offset, value))
            .Sample(alteration => DecodesSafely(Altered(seed, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid picture short and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_CutShort_RejectsOrStaysInsideTheFrame(CancellationToken cancellationToken)
    {
        var seed = Seed();
        Gen.Int[0, seed.Length - 1]
            .Sample(length => DecodesSafely(seed[..length], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Builds a picture that uses shapes, patterns, a clip, an indexed bitmap and a direct bitmap.</summary>
    /// <returns>The picture.</returns>
    private static byte[] Seed()
    {
        var indexed = new PictBitmapSpec
        {
            OperationCode = 0x98,
            PixelMap = true,
            RowBytes = Side,
            Bounds = [0, 0, 1, Side],
            PixelSize = Side,
            ComponentSize = Side,
            Palette = [[0, 0xFF, 0, 0], [1, 0, 0xFF, 0]],
            Rows = [0x02, 0xF9, 0x01],
        };
        var direct = new PictBitmapSpec
        {
            OperationCode = 0x9A,
            PixelMap = true,
            RowBytes = 0x20,
            Bounds = [0, 0, 1, Side],
            PixelType = 0x10,
            PixelSize = 0x20,
            Components = 0x03,
            ComponentSize = Side,
            PackType = 0x04,
            Rows = [0x19, 0x17, .. new byte[0x18]],
        };
        return Picture(
            [0, 0, Side, Side],
            Color(RedGreenBlueForegroundCode, 0xFF, 0, 0),
            Color(RedGreenBlueBackgroundCode, 0, 0xFF, 0),
            Clip(0, 0, Side, Side),
            Operation(PenPatternCode, Pattern(0xAA55AA55AA55AA55)),
            PenSize(1, 0x02),
            Shape(FrameRectangle, 1, 1, 0x06, 0x06),
            Shape(PaintRectangle, 0x02, 0x02, 0x05, 0x05),
            Operation(OvalSizeCode, Words(0x04, 0x04)),
            Shape(PaintRectangle + RoundFamilyOffset, 0, 0, Side, Side),
            Shape(PaintRectangle + OvalFamilyOffset, 0, 0, Side, Side),
            Operation(PaintRectangle + RegionFamilyOffset, Region(1, 1, 0x04, 0x04)),
            Shape(InvertRectangle, 0, 0, 0x02, 0x02),
            Operation(0xA1, [.. Words(1, 0x02), 0x01, 0x02]),
            indexed.Build(),
            direct.Build());
    }

    /// <summary>Applies an alteration to a copy of the seed.</summary>
    /// <param name="seed">The valid picture.</param>
    /// <param name="alteration">The change.</param>
    /// <returns>The altered copy.</returns>
    private static byte[] Altered(byte[] seed, Alteration alteration)
    {
        var copy = seed.ToArray();
        copy[alteration.Offset] = alteration.Value;
        return copy;
    }

    /// <summary>Decodes into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <exception cref="InvalidOperationException">The decoder wrote past the frame.</exception>
    private static void DecodesSafely(byte[] picture, CancellationToken cancellationToken)
    {
        try
        {
            var size = PictImage.GetSize(picture, cancellationToken);
            if (size.Width * size.Height > LargestPicture)
            {
                return;
            }

            var output = new byte[size.RedGreenBlueAlphaByteCount + Guard];
            Array.Fill(output, Canary, size.RedGreenBlueAlphaByteCount, Guard);
            DecodeAndIgnoreDocumentedFailures(picture, output, cancellationToken);
            if (output.AsSpan(size.RedGreenBlueAlphaByteCount).ContainsAnyExcept(Canary))
            {
                throw new InvalidOperationException("The decoder wrote past the frame.");
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A damaged header is allowed to fail.
        }
    }

    /// <summary>Decodes a picture and swallows the documented failures of damaged records.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="output">The guarded output.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    private static void DecodeAndIgnoreDocumentedFailures(byte[] picture, byte[] output, CancellationToken cancellationToken)
    {
        try
        {
            _ = PictImage.Decode(picture, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A damaged record is allowed to fail as long as nothing is written outside the frame.
        }
    }

    /// <summary>One changed byte.</summary>
    /// <param name="Offset">The position.</param>
    /// <param name="Value">The new value.</param>
    private readonly record struct Alteration(int Offset, byte Value);
}
