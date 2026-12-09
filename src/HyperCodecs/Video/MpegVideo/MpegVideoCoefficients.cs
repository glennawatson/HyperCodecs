// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Decodes a transform block's predicted DC, run/level codes and inverse quantization.</summary>
internal static class MpegVideoCoefficients
{
    /// <summary>The bits for an explicit MPEG AC run and the packed VLC level.</summary>
    private const int RunBits = 6;

    /// <summary>The low bits of an AC coefficient VLC.</summary>
    private const int LevelMask = (1 << RunBits) - 1;

    /// <summary>A VLC indicating the end of the block.</summary>
    private const int End = 0;

    /// <summary>A VLC followed by an explicit run and signed level.</summary>
    private const int Escape = 1 << RunBits;

    /// <summary>The difference between the DC level and the block's constant sample.</summary>
    private const int ConstantCoefficientShift = 3;

    /// <summary>The sign and magnitude limits of H.262 inverse quantization.</summary>
    private const int CoefficientLimit = 2048;

    /// <summary>The denominator of the H.262 intra AC inverse quantizer after cancelling the numerator's factor of two.</summary>
    private const int Mpeg2Divisor = 16;

    /// <summary>The denominator used with the original MPEG-1 scale codes.</summary>
    private const int Mpeg1Divisor = 8;

    /// <summary>The numerator and denominator multiplier for inter quantization.</summary>
    private const int InterScale = 2;

    /// <summary>The widths of the two escaped AC representations.</summary>
    private const int Mpeg2EscapeBits = 12;

    /// <summary>The first count of bits read for an MPEG-1 escape.</summary>
    private const int Mpeg1EscapeBits = VideoFrame.ByteSampleBits;

    /// <summary>Gets the alternate scan of H.262 Figure 7-3, which MPEG-4 Visual calls the alternate vertical scan.</summary>
    internal static ReadOnlySpan<byte> Alternate =>
    [
        0x00, 0x08, 0x10, 0x18, 0x01, 0x09, 0x02, 0x0A,
        0x11, 0x19, 0x20, 0x28, 0x30, 0x38, 0x39, 0x31,
        0x29, 0x21, 0x1A, 0x12, 0x03, 0x0B, 0x04, 0x0C,
        0x13, 0x1B, 0x22, 0x2A, 0x32, 0x3A, 0x23, 0x2B,
        0x33, 0x3B, 0x14, 0x1C, 0x05, 0x0D, 0x06, 0x0E,
        0x15, 0x1D, 0x24, 0x2C, 0x34, 0x3C, 0x25, 0x2D,
        0x35, 0x3D, 0x16, 0x1E, 0x07, 0x0F, 0x17, 0x1F,
        0x26, 0x2E, 0x36, 0x3E, 0x27, 0x2F, 0x37, 0x3F,
    ];

    /// <summary>Reconstructs a complete coefficient block in transform order.</summary>
    /// <param name="bits">The bounded slice data.</param>
    /// <param name="values">Receives the sixty-four coefficients before IDCT.</param>
    /// <param name="constantCoefficientPredictor">The running prediction for the block's zero-frequency coefficient.</param>
    /// <param name="isLumaBlock">Whether to use the luma code table.</param>
    /// <param name="plan">The active block parameters.</param>
    /// <exception cref="InvalidDataException">A coefficient run exceeds the block or a differential is truncated.</exception>
    internal static void ReadIntra(scoped ref MostSignificantBitReader bits, scoped Span<int> values, scoped ref int constantCoefficientPredictor, bool isLumaBlock, scoped MpegVideoBlockPlan plan)
    {
        values.Clear();
        constantCoefficientPredictor += ReadConstantCoefficientDifference(ref bits, isLumaBlock);
        if ((uint)constantCoefficientPredictor >= (1U << (VideoFrame.ByteSampleBits + plan.Picture.ExtraConstantCoefficientBits)))
        {
            throw new InvalidDataException("An MPEG intra DC prediction exceeds the picture precision.");
        }

        values[0] = constantCoefficientPredictor << (ConstantCoefficientShift - plan.Picture.ExtraConstantCoefficientBits);
        if (plan.HasOnlyConstantCoefficient)
        {
            return;
        }

        ReadRuns(ref bits, values, plan, true);
    }

    /// <summary>Reconstructs the residuals of a coded block with a motion-compensated prediction.</summary>
    /// <param name="bits">The slice bitstream at the first coefficient.</param>
    /// <param name="values">Receives the sixty-four coefficients before IDCT.</param>
    /// <param name="plan">The quantizer and scan order for the block.</param>
    internal static void ReadInter(scoped ref MostSignificantBitReader bits, scoped Span<int> values, scoped MpegVideoBlockPlan plan)
    {
        values.Clear();
        ReadRuns(ref bits, values, plan, false);
    }

    /// <summary>Reads runs until the end-of-block code and applies H.262 mismatch control.</summary>
    /// <param name="bits">The bounded slice bitstream.</param>
    /// <param name="values">The coefficient block with any intra DC value already set.</param>
    /// <param name="plan">The quantization and scan configuration.</param>
    /// <param name="intra">Whether the first coefficient was an intra DC.</param>
    /// <exception cref="InvalidDataException">A run extends past the block extent.</exception>
    private static void ReadRuns(scoped ref MostSignificantBitReader bits, scoped Span<int> values, scoped MpegVideoBlockPlan plan, bool intra)
    {
        var parity = values[0];
        var scan = plan.Picture.AlternateScan ? Alternate : JpegDiscreteCosineTransformOrder.Zigzag;
        var codebook = intra && plan.Picture.TableOne ? MpegVideoVariableLengthCodeTables.CoefficientsOne : MpegVideoVariableLengthCodeTables.CoefficientsZero;
        var previous = intra ? 0 : -1;
        for (var code = ReadFirstRun(ref bits, codebook, intra); code != End; code = MpegVideoVariableLengthCode.Read(ref bits, codebook))
        {
            var level = ReadLevel(ref bits, code, plan.UsesMpeg2, out var run);
            previous += run + 1;
            if (previous >= JpegDiscreteCosineTransformOrder.Coefficients)
            {
                throw new InvalidDataException("An MPEG AC run extends past the end of its block.");
            }

            var position = scan[previous];
            var coefficient = InverseQuantize(level, plan.QuantizerScale * plan.Matrix[position], plan.UsesMpeg2, intra);
            values[position] = coefficient;
            parity ^= coefficient;
        }

        if (plan.UsesMpeg2 && (parity & 1) == 0)
        {
            values[^1] ^= 1;
        }
    }

    /// <summary>Reads the first run, allowing the shorter run-zero, level-one code in an inter block.</summary>
    /// <param name="bits">The coefficient bitstream.</param>
    /// <param name="codebook">The active table for the remaining runs.</param>
    /// <param name="intra">Whether the block already has a DC coefficient.</param>
    /// <returns>The run/level symbol, before reading its sign.</returns>
    private static int ReadFirstRun(scoped ref MostSignificantBitReader bits, ReadOnlySpan<uint> codebook, bool intra)
    {
        if (!intra && bits.Peek(1) != 0)
        {
            bits.Skip(1);
            return 1;
        }

        return MpegVideoVariableLengthCode.Read(ref bits, codebook);
    }

    /// <summary>Reads the signed difference from the previous block's DC prediction.</summary>
    /// <param name="bits">The block bitstream.</param>
    /// <param name="isLumaBlock">Whether this is a luma block.</param>
    /// <returns>The DC difference.</returns>
    /// <exception cref="InvalidDataException">The DC differential bits are incomplete.</exception>
    private static int ReadConstantCoefficientDifference(scoped ref MostSignificantBitReader bits, bool isLumaBlock)
    {
        var differenceBitCount = MpegVideoVariableLengthCode.Read(
            ref bits,
            isLumaBlock ? MpegVideoVariableLengthCodeTables.LuminanceDifferenceSizes : MpegVideoVariableLengthCodeTables.ChrominanceDifferenceSizes);
        if (differenceBitCount == 0)
        {
            return 0;
        }

        var encodedDifference = (int)bits.Read(differenceBitCount);
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated MPEG DC differential.");
        }

        return (encodedDifference & (1 << (differenceBitCount - 1))) == 0
            ? encodedDifference - ((1 << differenceBitCount) - 1)
            : encodedDifference;
    }

    /// <summary>Reads an AC level and its preceding zero run, including explicit escape codes.</summary>
    /// <param name="bits">The run/level payload cursor.</param>
    /// <param name="code">The result of the prefix lookup.</param>
    /// <param name="mpeg2">Whether H.262 escape syntax applies.</param>
    /// <param name="run">Receives the zero run preceding the level.</param>
    /// <returns>The signed coefficient level.</returns>
    /// <exception cref="InvalidDataException">The payload is truncated or uses a prohibited escape level.</exception>
    private static int ReadLevel(scoped ref MostSignificantBitReader bits, int code, bool mpeg2, out int run)
    {
        var level = code & LevelMask;
        if (code != Escape)
        {
            run = code >> RunBits;
            return bits.ReadBit() ? -level : level;
        }

        run = (int)bits.Read(RunBits);
        level = mpeg2 ? bits.ReadSigned(Mpeg2EscapeBits) : ReadMpeg1Escape(ref bits);
        if (level is 0 or -CoefficientLimit || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid MPEG AC escape level.");
        }

        return level;
    }

    /// <summary>Reads the one- or two-byte escaped level used by MPEG-1.</summary>
    /// <param name="bits">The coefficient payload cursor.</param>
    /// <returns>The signed level.</returns>
    private static int ReadMpeg1Escape(scoped ref MostSignificantBitReader bits)
    {
        const int ExtensionMarker = 1 << (Mpeg1EscapeBits - 1);
        const int ExtensionRange = 1 << Mpeg1EscapeBits;
        return bits.Read(Mpeg1EscapeBits) switch
        {
            0 => (int)bits.Read(Mpeg1EscapeBits),
            ExtensionMarker => (int)bits.Read(Mpeg1EscapeBits) - ExtensionRange,
            var value => (sbyte)value,
        };
    }

    /// <summary>Scales a signed AC level and applies MPEG-1's oddification when needed.</summary>
    /// <param name="level">The transmitted signed level.</param>
    /// <param name="weight">The quantizer scale multiplied by the transform coefficient's matrix entry.</param>
    /// <param name="mpeg2">Whether to use H.262's coefficient reconstruction.</param>
    /// <param name="intra">Whether the coefficient belongs to an intra block.</param>
    /// <returns>The saturated coefficient.</returns>
    private static int InverseQuantize(int level, int weight, bool mpeg2, bool intra)
    {
        var divisor = mpeg2 ? Mpeg2Divisor : Mpeg1Divisor;
        var value = intra ? (level * weight) / divisor : (((InterScale * level) + Math.Sign(level)) * weight) / (InterScale * divisor);
        if (!mpeg2 && value != 0 && (value & 1) == 0)
        {
            value -= Math.Sign(value);
        }

        return Math.Clamp(value, -CoefficientLimit, CoefficientLimit - 1);
    }
}
