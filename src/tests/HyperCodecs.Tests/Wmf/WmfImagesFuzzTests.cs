// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Wmf;
using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks that altered and cut-short WMF files are rejected or drawn inside their output.</summary>
public sealed class WmfImagesFuzzTests
{
    /// <summary>The number of generated cases per test.</summary>
    private const int Samples = 1024;

    /// <summary>The marker written around the page in the output buffer.</summary>
    private const byte Canary = 0x5A;

    /// <summary>The number of guard bytes on each side of the page.</summary>
    private const int Guard = 0x04;

    /// <summary>The width and height of the bitmap in the seed.</summary>
    private const int BitmapSide = 0x02;

    /// <summary>Changes one byte of a valid file and renders it.</summary>
    /// <param name="cancellationToken">Cancels generation and rendering.</param>
    [Test]
    public void Render_AlteredByte_RejectsOrStaysInsidePage(CancellationToken cancellationToken)
    {
        var seed = Seed();
        Gen.Select(Gen.Int[0, seed.Length - 1], Gen.Byte, static (offset, value) => new Alteration(offset, value))
            .Sample(alteration => RendersSafely(Altered(seed, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid file short and renders it.</summary>
    /// <param name="cancellationToken">Cancels generation and rendering.</param>
    [Test]
    public void Render_CutShort_RejectsOrStaysInsidePage(CancellationToken cancellationToken)
    {
        var seed = Seed();
        Gen.Int[0, seed.Length - 1]
            .Sample(length => RendersSafely(seed[..length], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Reads the size of an altered or cut-short file.</summary>
    /// <param name="cancellationToken">Cancels generation and reading.</param>
    [Test]
    public void ReadSize_AlteredOrCutShort_RejectsOrReturnsAPositiveSize(CancellationToken cancellationToken)
    {
        var seed = Seed();
        Gen.Select(Gen.Int[0, seed.Length], Gen.Int[0, seed.Length - 1], Gen.Byte, static (length, offset, value) => new Cut(length, new Alteration(offset, value)))
            .Sample(cut => ReadsSafely(Altered(seed, cut.Change)[..cut.Length], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Builds a file that uses most record types.</summary>
    /// <returns>The file.</returns>
    private static byte[] Seed() =>
        Create(
            0x04,
            WindowExtent(Side, Side),
            Pen(0, 1, RedColor),
            Brush(0, BlueColor),
            Record(SelectObject, 0),
            Record(SelectObject, 1),
            Record(Save),
            Shape(IntersectClip, 0, 0, Side, Side),
            Shape(Rectangle, 1, 1, 0x05, 0x05),
            Shape(Ellipse, 0, 0, Side, Side),
            Points(Polygon, 1, 1, 0x06, 0x02, 0x03, 0x07),
            Points(Polyline, 0, 0, 0x07, 0x05, 0x02, 0x07),
            Move(0, 0),
            Line(0x07, 0x03),
            Pixel(GreenColor, 0x04, 0x04),
            Record(SetFillMode, 0x02),
            Record(Restore, -1),
            Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0x02, 0x02, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, 0x20, new byte[BitmapSide * BitmapSide * ImageSize.PixelBytes])),
            Record(DeleteObject, 0));

    /// <summary>Applies an alteration to a copy of a file.</summary>
    /// <param name="seed">The valid file.</param>
    /// <param name="alteration">The change.</param>
    /// <returns>The altered copy.</returns>
    private static byte[] Altered(byte[] seed, Alteration alteration)
    {
        var copy = seed.ToArray();
        copy[alteration.Offset] = alteration.Value;
        return copy;
    }

    /// <summary>Renders into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <exception cref="InvalidOperationException">The renderer wrote outside the page.</exception>
    private static void RendersSafely(byte[] file, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        var buffer = new byte[size.RedGreenBlueAlphaByteCount + (Guard * 0x02)];
        Array.Fill(buffer, Canary);
        try
        {
            WmfImage.RenderRedGreenBlueAlpha32(file, Side, Side, buffer.AsSpan(Guard, size.RedGreenBlueAlphaByteCount), cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A damaged record is allowed to fail as long as nothing is written outside the page.
        }

        if (buffer.AsSpan(0, Guard).ContainsAnyExcept(Canary) || buffer.AsSpan(buffer.Length - Guard).ContainsAnyExcept(Canary))
        {
            throw new InvalidOperationException("The renderer wrote outside the page.");
        }
    }

    /// <summary>Reads a size, accepting only the documented failures.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The size is not positive.</exception>
    private static void ReadsSafely(byte[] file, CancellationToken cancellationToken)
    {
        try
        {
            var size = WmfImage.ReadSize(file, cancellationToken);
            if (size.Width < 1 || size.Height < 1)
            {
                throw new InvalidOperationException("The size is not positive.");
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A damaged file is allowed to fail.
        }
    }

    /// <summary>One changed byte.</summary>
    /// <param name="Offset">The position.</param>
    /// <param name="Value">The new value.</param>
    private readonly record struct Alteration(int Offset, byte Value);

    /// <summary>A change followed by a cut.</summary>
    /// <param name="Length">The length to keep.</param>
    /// <param name="Change">The changed byte.</param>
    private readonly record struct Cut(int Length, Alteration Change);
}
