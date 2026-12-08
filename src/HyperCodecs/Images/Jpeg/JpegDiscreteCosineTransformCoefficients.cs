// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes the sequential and progressive Huffman coefficient operations in Annexes F and G.</summary>
internal static class JpegDiscreteCosineTransformCoefficients
{
    /// <summary>The number of zero coefficients represented by the ZRL symbol.</summary>
    private const int ZeroRun = 16;

    /// <summary>Decodes initial or refined average data for one block.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="tables">The active Huffman tables.</param>
    /// <param name="table">The selected average table.</param>
    /// <param name="spectral">The successive approximation position.</param>
    /// <param name="predictor">The preceding average value for this component.</param>
    /// <param name="coefficient">The block's current average coefficient.</param>
    /// <exception cref="InvalidDataException">The category or reconstructed average coefficient is out of range.</exception>
    internal static void ReadAverage(
        scoped ref JpegEntropyBits bits,
        in JpegHuffmanTables tables,
        int table,
        JpegDiscreteCosineTransformSpectral spectral,
        scoped ref int predictor,
        scoped ref int coefficient)
    {
        if (spectral.High != 0)
        {
            coefficient |= bits.Read(1) << spectral.Low;
            return;
        }

        var category = tables.ReadSymbol(ref bits, table);
        if (category < 0)
        {
            return;
        }

        if (category >= JpegHuffman.CodeLengths)
        {
            throw new InvalidDataException("Invalid JPEG DC category.");
        }

        var difference = JpegHuffman.ReadMagnitude(ref bits, category);
        if (bits.FailedAtEnd)
        {
            return;
        }

        predictor += difference;
        var value = (long)predictor << spectral.Low;
        if ((ulong)(value - short.MinValue) > ushort.MaxValue)
        {
            throw new InvalidDataException("JPEG DC coefficient exceeds its range.");
        }

        coefficient = (int)value;
    }

    /// <summary>Decodes the first values in an detail band, including runs of zeros and empty blocks.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="tables">The active Huffman tables.</param>
    /// <param name="table">The selected detail table.</param>
    /// <param name="spectral">The coefficient band and approximation.</param>
    /// <param name="block">The destination coefficients in row-major order.</param>
    /// <param name="emptyBlocks">The number of remaining blocks in an end-of-band run.</param>
    /// <param name="progressive">Whether end-of-band runs can span blocks.</param>
    internal static void ReadDetail(
        scoped ref JpegEntropyBits bits,
        in JpegHuffmanTables tables,
        int table,
        JpegDiscreteCosineTransformSpectral spectral,
        scoped Span<int> block,
        scoped ref int emptyBlocks,
        bool progressive)
    {
        if (emptyBlocks != 0)
        {
            emptyBlocks--;
            return;
        }

        var index = Math.Max(spectral.Start, 1);
        while (index <= spectral.End)
        {
            var symbol = tables.ReadSymbol(ref bits, table);
            if (symbol < 0)
            {
                return;
            }

            var run = symbol >> JpegHeader.NibbleBits;
            var category = symbol & JpegHeader.NibbleMask;
            if (category == 0)
            {
                if (run != ZeroRun - 1)
                {
                    emptyBlocks = ReadEndRun(ref bits, run, progressive) - 1;
                    return;
                }

                index += ZeroRun;
                CheckBandIndex(index - 1, spectral.End);
                continue;
            }

            index += run;
            CheckBandIndex(index, spectral.End);
            var value = ReadInitialDetail(ref bits, category, spectral.Low);
            if (bits.FailedAtEnd)
            {
                return;
            }

            block[JpegDiscreteCosineTransformOrder.Zigzag[index]] = value;
            index++;
        }
    }

    /// <summary>Refines existing values and inserts newly nonzero values in a progressive detail band.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="tables">The active Huffman tables.</param>
    /// <param name="table">The selected detail table.</param>
    /// <param name="spectral">The coefficient band and approximation.</param>
    /// <param name="block">The destination coefficients in row-major order.</param>
    /// <param name="emptyBlocks">The number of remaining blocks in an end-of-band run.</param>
    internal static void RefineDetail(
        scoped ref JpegEntropyBits bits,
        in JpegHuffmanTables tables,
        int table,
        JpegDiscreteCosineTransformSpectral spectral,
        scoped Span<int> block,
        scoped ref int emptyBlocks)
    {
        var index = spectral.Start;
        var increment = 1 << spectral.Low;
        while (index <= spectral.End && emptyBlocks == 0)
        {
            var symbol = tables.ReadSymbol(ref bits, table);
            if (symbol < 0)
            {
                return;
            }

            var run = symbol >> JpegHeader.NibbleBits;
            var category = symbol & JpegHeader.NibbleMask;
            if (category == 0 && run != ZeroRun - 1)
            {
                emptyBlocks = ReadEndRun(ref bits, run, progressive: true);
                break;
            }

            var value = ReadRefinedDetail(ref bits, category, increment);
            if (bits.FailedAtEnd)
            {
                return;
            }

            index = RefineUntilZero(ref bits, block, index, spectral.End, run, increment);
            if (index < 0)
            {
                return;
            }

            block[JpegDiscreteCosineTransformOrder.Zigzag[index]] = value;
            index++;
        }

        if (emptyBlocks == 0 || bits.FailedAtEnd)
        {
            return;
        }

        RefineRemaining(ref bits, block, index, spectral.End, increment);
        emptyBlocks--;
    }

    /// <summary>Ensures a run cannot advance beyond the scan's coefficient band.</summary>
    /// <param name="index">The current zigzag position.</param>
    /// <param name="end">The last position in the band.</param>
    /// <exception cref="InvalidDataException">The run extends beyond the scan's last coefficient.</exception>
    private static void CheckBandIndex(int index, int end)
    {
        if (index > end)
        {
            throw new InvalidDataException("JPEG coefficient run exceeds the scan band.");
        }
    }

    /// <summary>Reads the size of an end-of-band run.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="run">The extra bit count.</param>
    /// <param name="progressive">Whether the process allows runs across blocks.</param>
    /// <returns>The number of blocks including the current one.</returns>
    /// <exception cref="InvalidDataException">A sequential scan encodes an end-of-band run across multiple blocks.</exception>
    private static int ReadEndRun(scoped ref JpegEntropyBits bits, int run, bool progressive)
    {
        if (run != 0 && !progressive)
        {
            throw new InvalidDataException("A sequential JPEG block cannot use a progressive end run.");
        }

        return (1 << run) + bits.Read(run);
    }

    /// <summary>Reads an detail magnitude and places it at its successive approximation position.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="category">The magnitude category.</param>
    /// <param name="shift">The approximation position.</param>
    /// <returns>The signed coefficient.</returns>
    /// <exception cref="InvalidDataException">The coefficient exceeds the signed 16-bit range.</exception>
    private static int ReadInitialDetail(scoped ref JpegEntropyBits bits, int category, int shift)
    {
        var value = JpegHuffman.ReadMagnitude(ref bits, category) << shift;
        return (uint)(value - short.MinValue) <= ushort.MaxValue
            ? value
            : throw new InvalidDataException("JPEG AC coefficient exceeds its range.");
    }

    /// <summary>Reads the sign of a new progressive detail coefficient.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="category">Zero for a zero run or one for a new coefficient.</param>
    /// <param name="increment">The magnitude of a newly nonzero coefficient.</param>
    /// <returns>The newly inserted coefficient.</returns>
    /// <exception cref="InvalidDataException">The refinement symbol specifies a magnitude greater than one bit.</exception>
    private static int ReadRefinedDetail(scoped ref JpegEntropyBits bits, int category, int increment) => category switch
    {
        0 => 0,
        1 => bits.Read(1) == 0 ? -increment : increment,
        _ => throw new InvalidDataException("Invalid progressive JPEG refinement category."),
    };

    /// <summary>Refines nonzero coefficients while counting the zeros before a new value.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="block">The coefficients in row-major order.</param>
    /// <param name="start">The first zigzag position to inspect.</param>
    /// <param name="end">The last allowed position in the band.</param>
    /// <param name="zeros">The number of zero coefficients to skip.</param>
    /// <param name="increment">The approximation bit applied to nonzero coefficients.</param>
    /// <returns>The position of the zero following the run, or -1 when physical input ends.</returns>
    /// <exception cref="InvalidDataException">The run extends beyond the scan's last coefficient.</exception>
    private static int RefineUntilZero(scoped ref JpegEntropyBits bits, scoped Span<int> block, int start, int end, int zeros, int increment)
    {
        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        for (var index = start; index <= end; index++)
        {
            ref var coefficient = ref block[order[index]];
            if (coefficient == 0)
            {
                if (zeros == 0)
                {
                    return index;
                }

                zeros--;
            }
            else
            {
                Refine(ref bits, ref coefficient, increment);
                if (bits.FailedAtEnd)
                {
                    return -1;
                }
            }
        }

        throw new InvalidDataException("JPEG refinement run exceeds the scan band.");
    }

    /// <summary>Refines all nonzero coefficients covered by an end-of-band run.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="block">The coefficients in row-major order.</param>
    /// <param name="start">The first zigzag position in the run.</param>
    /// <param name="end">The last zigzag position in the run.</param>
    /// <param name="increment">The approximation bit applied to nonzero coefficients.</param>
    private static void RefineRemaining(scoped ref JpegEntropyBits bits, scoped Span<int> block, int start, int end, int increment)
    {
        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        for (var index = start; index <= end; index++)
        {
            ref var coefficient = ref block[order[index]];
            if (coefficient == 0)
            {
                continue;
            }

            Refine(ref bits, ref coefficient, increment);
            if (bits.FailedAtEnd)
            {
                return;
            }
        }
    }

    /// <summary>Adds the coded bit to the absolute magnitude of a nonzero coefficient.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="coefficient">The coefficient to refine.</param>
    /// <param name="increment">The current bit's magnitude.</param>
    private static void Refine(scoped ref JpegEntropyBits bits, ref int coefficient, int increment)
    {
        if (bits.Read(1) != 0)
        {
            coefficient += coefficient > 0 ? increment : -increment;
        }
    }
}
