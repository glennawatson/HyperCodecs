// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Images.Jpeg.JpegInverseDiscreteCosineTransform;

namespace HyperCodecs.Images.Jpeg;

/// <summary>
/// Applies the inverse transform one lane at a time with exactly the operations, in exactly the order, that
/// <see cref="JpegInverseDiscreteCosineTransformVectors"/> applies four lanes at a time, so a machine without SIMD gives the same samples.
/// </summary>
internal static class JpegInverseDiscreteCosineTransformScalar
{
    /// <summary>The side of a frequency block.</summary>
    private const int Side = JpegDiscreteCosineTransformOrder.Side;

    /// <summary>The offset of the second half of a line.</summary>
    private const int Half = Side / 2;

    /// <summary>The index of the third value of a line.</summary>
    private const int Two = 2;

    /// <summary>The index of the fourth value of a line.</summary>
    private const int Three = 3;

    /// <summary>The index of the sixth value of a line.</summary>
    private const int Five = 5;

    /// <summary>The index of the seventh value of a line.</summary>
    private const int Six = 6;

    /// <summary>The index of the eighth value of a line.</summary>
    private const int Seven = 7;

    /// <summary>Reconstructs a nonconstant quantised block and writes its eight-pixel rows.</summary>
    /// <param name="coefficients">The coefficients in natural row order.</param>
    /// <param name="quantisation">The corresponding quantisation steps.</param>
    /// <param name="output">The block's first pixel in the padded sample plane.</param>
    /// <param name="stride">The sample plane's row stride.</param>
    /// <param name="midpoint">The unsigned midpoint at the coded precision.</param>
    /// <param name="maximum">The upper bound at the coded precision.</param>
    internal static void Write(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> quantisation, Span<byte> output, int stride, int midpoint, int maximum)
    {
        Span<float> block = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        for (var index = 0; index < block.Length; index++)
        {
            block[index] = (float)coefficients[index] * quantisation[index];
        }

        for (var column = 0; column < Side; column++)
        {
            Transform(block, column, Side);
        }

        for (var row = 0; row < Side; row++)
        {
            Transform(block, row * Side, 1);
        }

        for (var row = 0; row < Side; row++)
        {
            for (var column = 0; column < Side; column++)
            {
                output[(row * stride) + column] = Normalize(block[(row * Side) + column], midpoint, maximum);
            }
        }
    }

    /// <summary>Transforms the eight values of one line of the block in place.</summary>
    /// <param name="block">The block.</param>
    /// <param name="start">The index of the first value of the line.</param>
    /// <param name="step">The distance between two values of the line.</param>
    private static void Transform(Span<float> block, int start, int step)
    {
        var frequency0 = block[start];
        var frequency1 = block[start + step];
        var frequency2 = block[start + (Two * step)];
        var frequency3 = block[start + (Three * step)];
        var frequency4 = block[start + (Half * step)];
        var frequency5 = block[start + (Five * step)];
        var frequency6 = block[start + (Six * step)];
        var frequency7 = block[start + (Seven * step)];

        var sum04 = (frequency0 + frequency4) * Cosine4;
        var difference04 = (frequency0 - frequency4) * Cosine4;
        var rotate26 = (frequency2 * Cosine2) + (frequency6 * Cosine6);
        var rotate62 = (frequency2 * Cosine6) - (frequency6 * Cosine2);

        var odd0 = ((frequency1 * Cosine1) + (frequency3 * Cosine3)) + ((frequency5 * Cosine5) + (frequency7 * Cosine7));
        var odd1 = ((frequency1 * Cosine3) - (frequency3 * Cosine7)) - ((frequency5 * Cosine1) + (frequency7 * Cosine5));
        var odd2 = ((frequency1 * Cosine5) - (frequency3 * Cosine1)) + ((frequency5 * Cosine7) + (frequency7 * Cosine3));
        var odd3 = ((frequency1 * Cosine7) - (frequency3 * Cosine5)) + ((frequency5 * Cosine3) - (frequency7 * Cosine1));

        var even0 = sum04 + rotate26;
        var even1 = difference04 + rotate62;
        var even2 = difference04 - rotate62;
        var even3 = sum04 - rotate26;
        block[start] = even0 + odd0;
        block[start + (Seven * step)] = even0 - odd0;
        block[start + step] = even1 + odd1;
        block[start + (Six * step)] = even1 - odd1;
        block[start + (Two * step)] = even2 + odd2;
        block[start + (Five * step)] = even2 - odd2;
        block[start + (Three * step)] = even3 + odd3;
        block[start + (Half * step)] = even3 - odd3;
    }
}
