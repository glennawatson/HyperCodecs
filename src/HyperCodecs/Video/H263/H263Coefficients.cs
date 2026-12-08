// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and dequantizes the coefficients in an H.263 transform block.</summary>
internal static class H263Coefficients
{
    /// <summary>The number of bits in the escape run field.</summary>
    private const int RunBits = 6;

    /// <summary>The width of an intra constant value or escape level.</summary>
    private const int ByteBits = 8;

    /// <summary>The middle unsigned sample value.</summary>
    private const int Midpoint = 1 << (ByteBits - 1);

    /// <summary>The magnitude bound of a baseline dequantized coefficient.</summary>
    private const int CoefficientLimit = 2_048;

    /// <summary>Reads the nonzero coefficients selected by the macroblock's coding pattern.</summary>
    /// <param name="bits">The reader at the start of the coded block.</param>
    /// <param name="coefficients">A zeroed block receiving coefficients in raster order.</param>
    /// <param name="quantizer">The macroblock quantizer.</param>
    /// <param name="position">The first position available to coded runs in zigzag order.</param>
    /// <param name="modifiedQuantization">Whether levels follow Annex T.</param>
    /// <returns>The final nonzero position in zigzag order.</returns>
    /// <exception cref="InvalidDataException">A code is unknown, truncated, or runs past the block.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Read(scoped ref MostSignificantBitReader bits, scoped Span<int> coefficients, int quantizer, int position, bool modifiedQuantization) =>
        ReadBlock(ref bits, coefficients, quantizer, position, JpegDiscreteCosineTransformOrder.Zigzag, modifiedQuantization, H263CoefficientMode.Standard);

    /// <summary>Reads a block whose escapes use the Sorenson Spark version 1 layout in the SWF specification.</summary>
    /// <param name="bits">The reader at the start of the coded block.</param>
    /// <param name="coefficients">A zeroed block receiving coefficients in raster order.</param>
    /// <param name="quantizer">The macroblock quantizer.</param>
    /// <param name="position">The first position available to coded runs in zigzag order.</param>
    /// <returns>The final nonzero position in zigzag order.</returns>
    /// <exception cref="InvalidDataException">A code is unknown, truncated, or runs past the block.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadSorenson(scoped ref MostSignificantBitReader bits, scoped Span<int> coefficients, int quantizer, int position) =>
        ReadBlock(ref bits, coefficients, quantizer, position, JpegDiscreteCosineTransformOrder.Zigzag, false, H263CoefficientMode.SorensonEscapes);

    /// <summary>Reads an Annex S inter block, retrying with Table I.2 only if Table 16 runs leave the block.</summary>
    /// <param name="bits">The reader at the first coefficient code.</param>
    /// <param name="coefficients">A cleared block receiving dequantized coefficients.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="modifiedQuantization">Whether Annex T level constraints apply.</param>
    /// <returns>The last nonzero position in zigzag order.</returns>
    internal static int ReadAlternativeInter(scoped ref MostSignificantBitReader bits, scoped Span<int> coefficients, int quantizer, bool modifiedQuantization)
    {
        var start = bits;
        var scan = JpegDiscreteCosineTransformOrder.Zigzag;
        var last = ReadBlock(ref bits, coefficients, quantizer, 0, scan, modifiedQuantization, H263CoefficientMode.ProbeStandardInter);
        if (last >= 0)
        {
            return last;
        }

        bits = start;
        coefficients.Clear();
        return ReadBlock(ref bits, coefficients, quantizer, 0, scan, modifiedQuantization, H263CoefficientMode.AlternativeInter);
    }

    /// <summary>Reads the coded Annex I residuals before coefficient prediction and clipping.</summary>
    /// <param name="bits">The reader at the coded block.</param>
    /// <param name="coefficients">The cleared block receiving residuals in natural order.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="prediction">The mode selecting the scan order.</param>
    /// <param name="modifiedQuantization">Whether Annex T allows extended levels.</param>
    internal static void ReadAdvancedIntra(
        scoped ref MostSignificantBitReader bits,
        scoped Span<int> coefficients,
        int quantizer,
        H263IntraPrediction prediction,
        bool modifiedQuantization) =>
        _ = ReadBlock(ref bits, coefficients, quantizer, 0, H263AdvancedIntraCodes.GetScan(prediction), modifiedQuantization, H263CoefficientMode.AdvancedIntra);

    /// <summary>Reads the separately coded constant coefficient of an intra block.</summary>
    /// <param name="bits">The reader at the start of the eight-bit value.</param>
    /// <returns>The scaled coefficient used by the inverse transform.</returns>
    /// <exception cref="InvalidDataException">A reserved code or truncation was encountered.</exception>
    internal static int ReadConstant(scoped ref MostSignificantBitReader bits)
    {
        var sample = (int)bits.Read(ByteBits);
        if (sample is 0 or Midpoint || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid H.263 intra constant coefficient.");
        }

        return (sample == byte.MaxValue ? Midpoint : sample) * JpegDiscreteCosineTransformOrder.Side;
    }

    /// <summary>Restores the transform coefficient for a nonzero level (6.2.1 and 6.2.2).</summary>
    /// <param name="level">The signed nonzero level.</param>
    /// <param name="quantizer">The macroblock quantizer.</param>
    /// <returns>The signed coefficient clipped to the transform range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int DequantizeNonzero(int level, int quantizer) => ClipCoefficient(level, InverseMagnitude(level, quantizer));

    /// <summary>Finds the assigned nonescape code in the selected coefficient table.</summary>
    /// <param name="run">The number of preceding zeros.</param>
    /// <param name="level">The signed coefficient level.</param>
    /// <param name="last">Whether this is the last event in the block.</param>
    /// <param name="usesIntraTable">Whether the codes come from Table I.2.</param>
    /// <returns>The packed code or zero for an escape.</returns>
    internal static uint FindCode(int run, int level, bool last, bool usesIntraTable) =>
        usesIntraTable ? H263AdvancedIntraCodes.Find(run, level, last) : H263CoefficientCodes.Find(run, level, last);

    /// <summary>Reads and scales one block of run-level events using the selected table and scan.</summary>
    /// <param name="bits">The reader at the coded block.</param>
    /// <param name="coefficients">The destination in natural order.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="position">The scan index at which events begin.</param>
    /// <param name="scan">The scan order.</param>
    /// <param name="modifiedQuantization">Whether Annex T level constraints apply.</param>
    /// <param name="mode">The selected coefficient table, quantization and overflow behavior.</param>
    /// <returns>The last position in scan order, or -1 if an Annex S probe runs out of the block.</returns>
    /// <exception cref="InvalidDataException">An event is invalid or truncated.</exception>
    private static int ReadBlock(
        scoped ref MostSignificantBitReader bits,
        scoped Span<int> coefficients,
        int quantizer,
        int position,
        scoped ReadOnlySpan<byte> scan,
        bool modifiedQuantization,
        H263CoefficientMode mode)
    {
        var usesIntraTable = mode is H263CoefficientMode.AdvancedIntra or H263CoefficientMode.AlternativeInter;
        var hasRedundantEscape = false;
        while (true)
        {
            var coefficient = ReadEvent(ref bits, quantizer, modifiedQuantization, mode);
            position += coefficient.Run;
            if (coefficient.Level == 0 || bits.IsOverrun)
            {
                throw new InvalidDataException("Invalid H.263 coefficient event.");
            }

            if (position >= JpegDiscreteCosineTransformOrder.Coefficients)
            {
                return mode == H263CoefficientMode.ProbeStandardInter ? -1 : throw new InvalidDataException("An H.263 coefficient run leaves its block.");
            }

            // An escape can duplicate a code in one table but not the other. Validate only after the whole block selects its table.
            hasRedundantEscape |= IsRedundantEscape(coefficient, modifiedQuantization, usesIntraTable);
            coefficients[scan[position]] = RestoreCoefficient(coefficient.Level, quantizer, modifiedQuantization, mode == H263CoefficientMode.AdvancedIntra);
            if (coefficient.IsLast)
            {
                return !hasRedundantEscape ? position : throw new InvalidDataException("An H.263 modified escape duplicates a variable-length code.");
            }

            position++;
        }
    }

    /// <summary>Checks whether an escape has an assigned variable-length code in an Annex T picture.</summary>
    /// <param name="coefficient">The decoded event.</param>
    /// <param name="modifiedQuantization">Whether Annex T forbids redundant escapes.</param>
    /// <param name="usesIntraTable">Whether to check Table I.2 instead of Table 16.</param>
    /// <returns>Whether the escape is forbidden under this table.</returns>
    private static bool IsRedundantEscape(H263CoefficientEvent coefficient, bool modifiedQuantization, bool usesIntraTable) =>
        modifiedQuantization && coefficient.WasEscaped && FindCode(coefficient.Run, coefficient.Level, coefficient.IsLast, usesIntraTable) != 0;

    /// <summary>Scales a coded level, delaying clipping for Annex I coefficient prediction.</summary>
    /// <param name="level">The signed level from the bitstream.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="modifiedQuantization">Whether to apply the Annex T reconstruction bound.</param>
    /// <param name="advancedIntra">Whether to leave a signed residual for Annex I prediction.</param>
    /// <returns>The transform coefficient or prediction residual.</returns>
    /// <exception cref="InvalidDataException">The level exceeds the reconstruction bound.</exception>
    private static int RestoreCoefficient(int level, int quantizer, bool modifiedQuantization, bool advancedIntra)
    {
        var magnitude = advancedIntra ? (Math.Abs(level) * quantizer) << 1 : InverseMagnitude(level, quantizer);
        if (modifiedQuantization && magnitude >= H263ModifiedQuantization.ReconstructionLimit)
        {
            throw new InvalidDataException("An H.263 modified coefficient exceeds its reconstruction range.");
        }

        return advancedIntra ? level * (quantizer << 1) : ClipCoefficient(level, magnitude);
    }

    /// <summary>Calculates the coefficient magnitude before clipping.</summary>
    /// <param name="level">The signed nonzero level.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <returns>The unclipped magnitude.</returns>
    private static int InverseMagnitude(int level, int quantizer) => (quantizer * ((Math.Abs(level) << 1) + 1)) - (1 - (quantizer & 1));

    /// <summary>Applies the level's sign and clips the transform coefficient.</summary>
    /// <param name="level">The signed level.</param>
    /// <param name="magnitude">The inverse-quantized magnitude.</param>
    /// <returns>The clipped coefficient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClipCoefficient(int level, int magnitude) => Math.Clamp(level < 0 ? -magnitude : magnitude, -CoefficientLimit, CoefficientLimit - 1);

    /// <summary>Reads one variable-length coefficient event or its fixed-width escape.</summary>
    /// <param name="bits">The reader at the start of a coefficient.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="modifiedQuantization">Whether the picture uses Annex T.</param>
    /// <param name="mode">The coefficient table and escape layout.</param>
    /// <returns>The run, level and final-coefficient flag.</returns>
    /// <exception cref="InvalidDataException">The codeword has no assigned event.</exception>
    private static H263CoefficientEvent ReadEvent(scoped ref MostSignificantBitReader bits, int quantizer, bool modifiedQuantization, H263CoefficientMode mode)
    {
        var index = H263CoefficientCodes.Events.Decode(ref bits);
        if (index == PrefixCodeTable.Invalid)
        {
            throw new InvalidDataException("Unknown H.263 coefficient codeword.");
        }

        if (index == H263CoefficientCodes.Escape)
        {
            return mode == H263CoefficientMode.SorensonEscapes ? ReadSorensonEscape(ref bits) : ReadEscape(ref bits, quantizer, modifiedQuantization);
        }

        var usesIntraTable = mode is H263CoefficientMode.AdvancedIntra or H263CoefficientMode.AlternativeInter;
        var packedRun = (usesIntraTable ? H263AdvancedIntraCodes.Runs : H263CoefficientCodes.Runs)[index];
        var magnitude = (usesIntraTable ? H263AdvancedIntraCodes.Levels : H263CoefficientCodes.Levels)[index];
        return new(packedRun & (H263CoefficientCodes.Last - 1), bits.ReadBit() ? -magnitude : magnitude, (packedRun & H263CoefficientCodes.Last) != 0);
    }

    /// <summary>Reads the fixed-width escape and validates the extended level syntax.</summary>
    /// <param name="bits">The reader after the escape code.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="modifiedQuantization">Whether the picture uses Annex T.</param>
    /// <returns>The escaped coefficient event.</returns>
    /// <exception cref="InvalidDataException">The escape is not permitted for the event.</exception>
    private static H263CoefficientEvent ReadEscape(scoped ref MostSignificantBitReader bits, int quantizer, bool modifiedQuantization)
    {
        var last = bits.ReadBit();
        var run = (int)bits.Read(RunBits);
        var level = bits.ReadSigned(ByteBits);
        if (level == sbyte.MinValue)
        {
            if (!modifiedQuantization || quantizer >= H263ModifiedQuantization.ExtendedLevelQuantizerLimit)
            {
                throw new InvalidDataException("An H.263 extended level is not allowed for this quantizer or coding mode.");
            }

            level = H263ModifiedQuantization.ReadExtendedLevel(ref bits);
            if (Math.Abs(level) <= sbyte.MaxValue)
            {
                throw new InvalidDataException("An H.263 extended escape must represent a level outside the ordinary range.");
            }
        }

        return new(run, level, last) { WasEscaped = true };
    }

    /// <summary>Reads the Sorenson Spark version 1 escape: a format bit, LAST, a 6-bit RUN, then a 7-bit or 11-bit signed LEVEL.</summary>
    /// <param name="bits">The reader after the escape code.</param>
    /// <returns>The escaped coefficient event.</returns>
    /// <exception cref="InvalidDataException">The level is one of the forbidden codes, the most negative value of its width.</exception>
    private static H263CoefficientEvent ReadSorensonEscape(scoped ref MostSignificantBitReader bits)
    {
        const int ShortLevelBits = 7;
        const int LongLevelBits = 11;
        var levelBits = bits.ReadBit() ? LongLevelBits : ShortLevelBits;
        var last = bits.ReadBit();
        var run = (int)bits.Read(RunBits);
        var level = bits.ReadSigned(levelBits);
        return level != -(1 << (levelBits - 1))
            ? new(run, level, last) { WasEscaped = true }
            : throw new InvalidDataException("A Sorenson Spark escape uses a forbidden level.");
    }
}
