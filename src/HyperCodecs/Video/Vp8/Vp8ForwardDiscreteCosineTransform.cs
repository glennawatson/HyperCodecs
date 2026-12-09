// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Projects one 4×4 residual onto the separable RFC 6386 §14.4 inverse DCT basis.</summary>
internal static class Vp8ForwardDiscreteCosineTransform
{
    /// <summary>The base-index-zero quantizer shared by DC and AC luma and chroma coefficients.</summary>
    internal const int Quantizer = 4;

    /// <summary>The four-point transform's edge length.</summary>
    private const int Edge = Vp8Coefficients.Edge;

    /// <summary>The zero-based position of the third element.</summary>
    private const int ThirdSample = 2;

    /// <summary>The zero-based position of the last element.</summary>
    private const int Last = Edge - 1;

    /// <summary>The precision of each trigonometric pass.</summary>
    private const int FactorBits = 8;

    /// <summary>The rounded fixed-point value of sqrt(2) × cos(pi / 8).</summary>
    private const int Cosine = 334;

    /// <summary>The rounded fixed-point value of sqrt(2) × sin(pi / 8).</summary>
    private const int Sine = 139;

    /// <summary>Both fixed-point passes, the forward scale of one half, and division by four.</summary>
    private const int QuantizedShift = FactorBits + FactorBits + 1 + 2;

    /// <summary>The half-step bias before quantization.</summary>
    private const int Rounding = 1 << (QuantizedShift - 1);

    /// <summary>Writes the raster-ordered coefficients of the source block minus its constant prediction.</summary>
    /// <param name="pixels">The unpadded source plane.</param>
    /// <param name="block">The source position and plane stride.</param>
    /// <param name="height">The source height used to replicate edge samples.</param>
    /// <param name="predictor">The spatial DC prediction.</param>
    /// <param name="quantized">The sixteen signed coefficient outputs.</param>
    internal static void Transform(ReadOnlySpan<byte> pixels, Vp8Block block, int height, byte predictor, Span<short> quantized)
    {
        var firstRow = ReadRow(pixels, block, height, 0);
        var secondRow = ReadRow(pixels, block, height, 1);
        var thirdRow = ReadRow(pixels, block, height, ThirdSample);
        var fourthRow = ReadRow(pixels, block, height, Last);
        var constant = Vector128.Create(firstRow.GetElement(0));
        if (Vector128.EqualsAll((firstRow ^ constant) | (secondRow ^ constant) | (thirdRow ^ constant) | (fourthRow ^ constant), Vector128<int>.Zero))
        {
            quantized.Clear();
            quantized[0] = (short)((firstRow.GetElement(0) - predictor) << 1);
            return;
        }

        var prediction = Vector128.Create((int)predictor);
        var columns = Pass(new(firstRow - prediction, secondRow - prediction, thirdRow - prediction, fourthRow - prediction));
        var result = Transpose(Pass(Transpose(columns)));
        Vector128.Narrow(Quantize(result.First), Quantize(result.Second)).CopyTo(quantized);
        Vector128.Narrow(Quantize(result.Third), Quantize(result.Fourth)).CopyTo(quantized[(Edge + Edge)..]);
    }

    /// <summary>Loads four samples, replicating the last visible column or row if needed.</summary>
    /// <param name="pixels">The unpadded source plane.</param>
    /// <param name="block">The source block.</param>
    /// <param name="height">The number of rows containing source samples.</param>
    /// <param name="rowIndex">The row relative to the start of the block.</param>
    /// <returns>The samples widened to four integer lanes.</returns>
    private static Vector128<int> ReadRow(ReadOnlySpan<byte> pixels, Vp8Block block, int height, int rowIndex)
    {
        var row = pixels.Slice(Math.Min(block.Y + rowIndex, height - 1) * block.Stride, block.Stride);
        if (block.X <= row.Length - Edge)
        {
            // A native-endian read keeps the four bytes in memory order inside the lane on any platform.
            var packed = Vector128.CreateScalar(MemoryMarshal.Read<uint>(row[block.X..])).AsByte();
            return Vector128.WidenLower(Vector128.WidenLower(packed)).AsInt32();
        }

        var last = row.Length - 1;
        return Vector128.Create(
            (int)row[Math.Min(last, block.X)],
            row[Math.Min(last, block.X + 1)],
            row[Math.Min(last, block.X + ThirdSample)],
            row[Math.Min(last, block.X + Last)]);
    }

    /// <summary>Applies the four-point forward transform independently in four lanes.</summary>
    /// <param name="value">Four spatial rows or transposed intermediate rows.</param>
    /// <returns>The four transformed frequency rows.</returns>
    private static Rows Pass(Rows value)
    {
        var outer = value.First + value.Fourth;
        var inner = value.Second + value.Third;
        var oddOuter = value.First - value.Fourth;
        var oddInner = value.Second - value.Third;
        var cosine = Vector128.Create(Cosine);
        var sine = Vector128.Create(Sine);
        return new(
            (outer + inner) << FactorBits,
            (oddOuter * cosine) + (oddInner * sine),
            (outer - inner) << FactorBits,
            (oddOuter * sine) - (oddInner * cosine));
    }

    /// <summary>Swaps the row and column axes without scalar extraction.</summary>
    /// <param name="value">The four rows to transpose.</param>
    /// <returns>The same coefficients organized by column.</returns>
    private static Rows Transpose(Rows value)
    {
        var firstSecondLow = VectorZip.LowerDoubleWords(value.First.AsByte(), value.Second.AsByte()).AsInt32();
        var firstSecondHigh = VectorZip.UpperDoubleWords(value.First.AsByte(), value.Second.AsByte()).AsInt32();
        var thirdFourthLow = VectorZip.LowerDoubleWords(value.Third.AsByte(), value.Fourth.AsByte()).AsInt32();
        var thirdFourthHigh = VectorZip.UpperDoubleWords(value.Third.AsByte(), value.Fourth.AsByte()).AsInt32();
        return new(
            Vector128.Create(firstSecondLow.GetLower(), thirdFourthLow.GetLower()),
            Vector128.Create(firstSecondLow.GetUpper(), thirdFourthLow.GetUpper()),
            Vector128.Create(firstSecondHigh.GetLower(), thirdFourthHigh.GetLower()),
            Vector128.Create(firstSecondHigh.GetUpper(), thirdFourthHigh.GetUpper()));
    }

    /// <summary>Rounds and removes the forward transform and quantizer scales.</summary>
    /// <param name="coefficients">Four transformed coefficients.</param>
    /// <returns>Four signed quantized values.</returns>
    private static Vector128<int> Quantize(Vector128<int> coefficients) => (coefficients + Vector128.Create(Rounding)) >> QuantizedShift;

    /// <summary>A four-by-four transform work block, with one vector in each row.</summary>
    /// <param name="First">The first row.</param>
    /// <param name="Second">The second row.</param>
    /// <param name="Third">The third row.</param>
    /// <param name="Fourth">The fourth row.</param>
    private readonly record struct Rows(Vector128<int> First, Vector128<int> Second, Vector128<int> Third, Vector128<int> Fourth);
}
