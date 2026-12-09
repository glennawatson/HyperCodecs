// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Djvu;

namespace HyperCodecs.Tests;

/// <summary>Checks that every vector width packs bilevel rows the same way and refuses other colours.</summary>
public sealed class DjvuBilevelPixelsTests
{
    /// <summary>The seed for the row patterns.</summary>
    private const int Seed = 0x4A56;

    /// <summary>The widest row tested, past two full vectors and a partial byte.</summary>
    private const int MaximumWidth = 41;

    /// <summary>The number of colours in a bilevel row.</summary>
    private const int BlackOrWhite = 2;

    /// <summary>The number of pixels in a packed byte.</summary>
    private const int PixelsPerByte = 8;

    /// <summary>The number of complete packed bytes in the refusal test row.</summary>
    private const int TwoBytes = 2;

    /// <summary>The number of pixels after those bytes.</summary>
    private const int PartialByte = 3;

    /// <summary>A colour that is neither black nor white.</summary>
    private const uint Gray = 0xFF808080;

    /// <summary>Checks the native word of opaque black is memory-order red, green, blue, alpha.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Black_NativeWord_HoldsOpaqueBlackBytes()
    {
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        System.Runtime.InteropServices.MemoryMarshal.Write(bytes, DjvuMaskPixels.Black);

        await Assert.That(bytes.SequenceEqual<byte>([0, 0, 0, byte.MaxValue])).IsTrue();
    }

    /// <summary>Packs rows of every width with each vector width and compares with a plain loop.</summary>
    /// <param name="wide">Whether eight-lane vectors are allowed.</param>
    /// <param name="narrow">Whether four-lane vectors are allowed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task PackRow_AllWidths_MatchesPlainPacking(bool wide, bool narrow)
    {
        var random = new SeededRandom(Seed);
        for (var width = 1; width <= MaximumWidth; width++)
        {
            var pixels = new uint[width];
            for (var index = 0; index < width; index++)
            {
                pixels[index] = random.Next(BlackOrWhite) == 0 ? uint.MaxValue : DjvuMaskPixels.Black;
            }

            var stride = DjvuCcittGroupFour.GetStride(width);
            var actual = new byte[stride];
            DjvuBilevelPixels.PackRow(pixels, actual, wide, narrow);

            await Assert.That(actual.AsSpan().SequenceEqual(Expected(pixels, stride))).IsTrue();
        }
    }

    /// <summary>Refuses a pixel that is neither opaque black nor opaque white, wherever it sits in the row.</summary>
    /// <param name="wide">Whether eight-lane vectors are allowed.</param>
    /// <param name="narrow">Whether four-lane vectors are allowed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task PackRow_NonBilevelPixel_ThrowsArgumentException(bool wide, bool narrow)
    {
        const int Width = (TwoBytes * PixelsPerByte) + PartialByte;
        for (var position = 0; position < Width; position++)
        {
            var pixels = new uint[Width];
            pixels.AsSpan().Fill(uint.MaxValue);
            pixels[position] = Gray;
            var destination = new byte[DjvuCcittGroupFour.GetStride(Width)];

            await Assert.That(() => DjvuBilevelPixels.PackRow(pixels, destination, wide, narrow)).Throws<ArgumentException>();
        }
    }

    /// <summary>Builds the expected packed row, black as one, leftmost pixel in the high bit.</summary>
    /// <param name="pixels">The row.</param>
    /// <param name="stride">The packed byte count.</param>
    /// <returns>The packed bytes.</returns>
    private static byte[] Expected(uint[] pixels, int stride)
    {
        var packed = new byte[stride];
        for (var index = 0; index < pixels.Length; index++)
        {
            if (pixels[index] == DjvuMaskPixels.Black)
            {
                packed[index / PixelsPerByte] |= (byte)(0x80 >> (index % PixelsPerByte));
            }
        }

        return packed;
    }
}
