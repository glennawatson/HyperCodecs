// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Exercises XBM row boundaries, storage units and malformed initializer data with a fixed seed.</summary>
public sealed class XbmImagesFuzzTests
{
    /// <summary>The seed shared by both storage formats.</summary>
    private const int Seed = 8012;

    /// <summary>The highest width in the bounded sweep.</summary>
    private const int MaximumWidth = 65;

    /// <summary>The exclusive upper bound for image height.</summary>
    private const int HeightLimit = 7;

    /// <summary>The number of outcomes when choosing a black or white pixel.</summary>
    private const int ColorCount = 2;

    /// <summary>The number of bits in an X11 unit.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits in an X10 unit.</summary>
    private const int WordBits = 16;

    /// <summary>Checks deterministic random pixels at and around every row alignment.</summary>
    /// <param name="unitBits">The storage unit width to test.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ByteBits)]
    [Arguments(WordBits)]
    public async Task Decode_SeededBitmaps_PreservesPixelsAndRejectsCorruptedUnits(int unitBits, CancellationToken cancellationToken)
    {
        var random = new SeededRandom(Seed);
        for (var width = 1; width <= MaximumWidth; width++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var size = new ImageSize(width, random.Next(1, HeightLimit));
            var expected = new byte[size.RedGreenBlueAlphaByteCount];
            var source = CreateBitmap(size, unitBits, random, expected);
            var actual = new byte[expected.Length];
            var result = XbmImages.Decode(source, actual, cancellationToken);
            await Assert.That(result.Size).IsEqualTo(size);
            await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();

            var firstUnit = source.AsSpan().IndexOf((byte)'{') + 1;
            var lastUnit = source.AsSpan().LastIndexOf((byte)',');
            source[random.Next(firstUnit, lastUnit)] = (byte)'@';
            await Assert.That(() => XbmImages.Decode(source, actual, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Builds a bitmap while writing an independent byte-per-channel reference.</summary>
    /// <param name="size">The image size.</param>
    /// <param name="unitBits">The storage unit width.</param>
    /// <param name="random">The deterministic pixel generator.</param>
    /// <param name="expected">Receives the intended RGBA8 pixels.</param>
    /// <returns>The encoded image.</returns>
    private static byte[] CreateBitmap(ImageSize size, int unitBits, SeededRandom random, Span<byte> expected)
    {
        var type = unitBits == WordBits ? "short" : "char";
        var builder = new StringBuilder();
        _ = builder.Append(CultureInfo.InvariantCulture, $"#define f_width {size.Width}\n#define f_height {size.Height}\nstatic {type} f_bits[]={{");
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x += unitBits)
            {
                var offset = ((y * size.Width) + x) * ImageSize.PixelBytes;
                var count = Math.Min(unitBits, size.Width - x);
                var bits = CreateUnit(unitBits, random, expected.Slice(offset, count * ImageSize.PixelBytes));
                _ = builder.Append(CultureInfo.InvariantCulture, $"0x{bits:x},");
            }
        }

        _ = builder.Append("};");
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    /// <summary>Composes one initializer unit from randomly chosen visible pixels and padding.</summary>
    /// <param name="unitBits">The storage unit width.</param>
    /// <param name="random">The deterministic pixel generator.</param>
    /// <param name="expected">Receives the visible pixels for this unit.</param>
    /// <returns>The corresponding XBM literal.</returns>
    private static int CreateUnit(int unitBits, SeededRandom random, Span<byte> expected)
    {
        var width = expected.Length / ImageSize.PixelBytes;
        var padding = random.Next(1 << (unitBits - width)) << width;
        var bits = padding;
        for (var bit = 0; bit < width; bit++)
        {
            var black = random.Next(ColorCount) == 0;
            bits |= (black ? 1 : 0) << bit;
            var pixel = expected.Slice(bit * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel[..^1].Fill(black ? (byte)0 : byte.MaxValue);
            pixel[^1] = byte.MaxValue;
        }

        return bits;
    }
}
