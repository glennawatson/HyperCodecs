// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Writes one lossless Modular group with a single gradient predictor and prefix distribution.</summary>
internal static class JpegXlEncodeModular
{
    /// <summary>The largest number of prefix and raw bits per eight-bit residual.</summary>
    internal const int MaximumResidualBits = 13;

    /// <summary>Capacity for the global tree, entropy metadata and final zero padding.</summary>
    internal const int GroupOverhead = 32;

    /// <summary>The bit width of one byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The four-bit split exponent field for a prefix alphabet in clause C.2.3.</summary>
    private const int SplitExponentBits = 4;

    /// <summary>The four-bit length exponent for a prefix alphabet in clause C.2.1.</summary>
    private const int AlphabetExponentBits = 4;

    /// <summary>Gets the residual token codes with their bits in write order.</summary>
    private static ReadOnlySpan<byte> TokenCodes => [0x00, 0x01, 0x05, 0x03, 0x0B, 0x1B, 0x07, 0x17, 0x0F, 0x1F];

    /// <summary>Gets the lengths of the residual token codes.</summary>
    private static ReadOnlySpan<byte> TokenWidths => [0x01, 0x03, 0x03, 0x04, 0x05, 0x05, 0x05, 0x05, 0x05, 0x05];

    /// <summary>Writes the global tree, entropy metadata and four lossless sample planes.</summary>
    /// <param name="bits">The frame group writer.</param>
    /// <param name="pixels">The packed straight-alpha RGBA samples.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="cancellationToken">Cancels residual encoding.</param>
    internal static void Write(ref JpegXlBitWriter bits, scoped ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        bits.Write(1, 1); // Default LfGlobal dequantization.
        bits.Write(1, 1); // A global Modular prediction tree follows.
        WriteGradientTree(ref bits);
        WriteResidualDistribution(ref bits);
        bits.Write(1, 1); // Use the global prediction tree and distributions.
        bits.Write(1, 1); // Default self-correcting predictor parameters.
        bits.Write(0, JpegXlBits.Selector); // No channel transformations.
        for (var channel = 0; channel < ImageSize.PixelBytes; channel++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WritePlane(ref bits, pixels[channel..], size, cancellationToken);
        }

        bits.Align();
    }

    /// <summary>Writes a one-leaf tree with the gradient predictor in clause H.4.2.</summary>
    /// <param name="bits">The frame group writer.</param>
    private static void WriteGradientTree(ref JpegXlBitWriter bits)
    {
        const uint DirectTokenSplit = 15;
        const int TreeAlphabetLog = 2;
        const int TreeSymbolBits = 3;
        const uint GradientLeaf = 0b00010;
        const int LeafBits = 5;
        bits.Write(0, 1); // No LZ77.
        bits.Write(1, 1); // The six contexts cluster into a single distribution.
        bits.Write(0, JpegXlBits.Selector); // Zero bits per context.
        bits.Write(1, 1); // Prefix coding.
        bits.Write(DirectTokenSplit, SplitExponentBits);
        WriteAlphabet(ref bits, TreeAlphabetLog, 1); // The alphabet contains symbols 0 through 5.
        bits.Write(1, JpegXlBits.Selector); // RFC 7932 simple prefix code.
        bits.Write(1, JpegXlBits.Selector); // Two symbols with one bit each.
        bits.Write(0, TreeSymbolBits);
        bits.Write((uint)JpegXlPredictor.Gradient, TreeSymbolBits);
        bits.Write(GradientLeaf, LeafBits); // Leaf, gradient, zero offset, unit multiplier.
    }

    /// <summary>Writes the fixed ten-token residual distribution in clauses C.2.1 and C.2.4.</summary>
    /// <param name="bits">The frame group writer.</param>
    private static void WriteResidualDistribution(ref JpegXlBitWriter bits)
    {
        const int AlphabetLog = 3;
        bits.Write(0, 1); // No LZ77.
        bits.Write(1, 1); // Prefix coding, with no cluster map for one context.
        bits.Write(0, SplitExponentBits); // Hybrid configuration (0, 0, 0).
        WriteAlphabet(ref bits, AlphabetLog, 1);
        WriteResidualLengths(ref bits);
    }

    /// <summary>Signals an alphabet of 1 + 2 to the exponent + remainder tokens.</summary>
    /// <param name="bits">The frame group writer.</param>
    /// <param name="exponent">The binary exponent.</param>
    /// <param name="remainder">The count beyond 1 plus the implicit power of two.</param>
    private static void WriteAlphabet(ref JpegXlBitWriter bits, int exponent, uint remainder)
    {
        bits.Write(1, 1);
        bits.Write((uint)exponent, AlphabetExponentBits);
        bits.Write(remainder, exponent);
    }

    /// <summary>Writes the RFC 7932 section 3.5 complex prefix description for the residual tokens.</summary>
    /// <param name="bits">The frame group writer.</param>
    private static void WriteResidualLengths(ref JpegXlBitWriter bits)
    {
        const uint LengthTwoCode = 0b011;
        const int LengthTwoBits = 3;
        const int Three = 3;
        const int Four = 4;
        const int Five = 5;
        bits.Write(0, JpegXlBits.Selector); // Complex code, no initial lengths skipped.
        bits.Write(LengthTwoCode, LengthTwoBits); // Length alphabet symbol 1.
        bits.Write(0, JpegXlBits.Selector); // Length alphabet symbol 2 is absent.
        bits.Write(LengthTwoCode, LengthTwoBits); // Symbol 3.
        bits.Write(LengthTwoCode, LengthTwoBits); // Symbol 4.
        bits.Write(0, JpegXlBits.Selector); // Symbol 0 is absent.
        bits.Write(LengthTwoCode, LengthTwoBits); // Symbol 5 completes the length alphabet.
        foreach (var length in TokenWidths)
        {
            var code = length switch
            {
                1 => 0U,
                Three => (uint)JpegXlBits.Selector,
                Four => 1U,
                Five => (uint)Three,
                _ => 0U,
            };
            bits.Write(code, JpegXlBits.Selector);
        }
    }

    /// <summary>Writes one channel in raster order under clause H.3.</summary>
    /// <param name="bits">The frame group writer.</param>
    /// <param name="samples">RGB or alpha samples starting at this channel and spaced four bytes apart.</param>
    /// <param name="size">The dimensions of the sample plane.</param>
    /// <param name="cancellationToken">Cancels per scanline.</param>
    private static void WritePlane(ref JpegXlBitWriter bits, scoped ReadOnlySpan<byte> samples, ImageSize size, CancellationToken cancellationToken)
    {
        var rowStride = size.Width * ImageSize.PixelBytes;
        var lastColumn = rowStride - ImageSize.PixelBytes;
        WriteResidual(ref bits, samples[0]);
        for (var offset = ImageSize.PixelBytes; offset <= lastColumn; offset += ImageSize.PixelBytes)
        {
            WriteResidual(ref bits, samples[offset] - samples[offset - ImageSize.PixelBytes]);
        }

        for (var row = 1; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteRow(ref bits, samples[((row * rowStride) - rowStride)..], rowStride, lastColumn);
        }
    }

    /// <summary>Writes a row whose previous row is available for gradient prediction.</summary>
    /// <param name="bits">The frame group writer.</param>
    /// <param name="rows">The previous row followed by the current row.</param>
    /// <param name="stride">The byte distance between rows.</param>
    /// <param name="lastColumn">The last column's byte offset within a row.</param>
    private static void WriteRow(ref JpegXlBitWriter bits, scoped ReadOnlySpan<byte> rows, int stride, int lastColumn)
    {
        var left = rows[stride];
        var diagonal = rows[0];
        WriteResidual(ref bits, left - diagonal);
        for (var offset = ImageSize.PixelBytes; offset <= lastColumn; offset += ImageSize.PixelBytes)
        {
            var current = rows[stride + offset];
            var top = rows[offset];
            var prediction = Math.Clamp(left + top - diagonal, Math.Min(left, top), Math.Max(left, top));
            WriteResidual(ref bits, current - prediction);
            left = current;
            diagonal = top;
        }
    }

    /// <summary>Writes a packed signed residual and its hybrid integer bits under clause C.3.3.</summary>
    /// <param name="bits">The frame group writer.</param>
    /// <param name="residual">The difference between the sample and its predictor.</param>
    private static void WriteResidual(ref JpegXlBitWriter bits, int residual)
    {
        const int SignBit = 31;
        var packed = (uint)((residual << 1) ^ (residual >> SignBit));
        if (packed == 0)
        {
            bits.Write(0, 1);
            return;
        }

        var extra = BitOperations.Log2(packed);
        var token = extra + 1;
        var width = TokenWidths[token];
        bits.Write(TokenCodes[token] | ((packed - (1U << extra)) << width), width + extra);
    }
}
