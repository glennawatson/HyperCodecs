// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads a Modular asymmetric numeral system probability distribution from ISO/IEC 18181-1 Annex C.</summary>
internal static class JpegXlAsymmetricNumeralSystemHistogram
{
    /// <summary>The fixed precision of the entropy state distribution.</summary>
    internal const int LogRange = 12;

    /// <summary>The normalised total frequency.</summary>
    internal const int Range = 1 << LogRange;

    /// <summary>The largest count including any trailing zero frequencies.</summary>
    private const int MaximumEncodedAlphabet = 258;

    /// <summary>The code for repeating the previous count.</summary>
    private const int Repeat = LogRange + 1;

    /// <summary>The minimum alphabet size in the general encoding.</summary>
    private const int AlphabetBase = 3;

    /// <summary>Reads an asymmetric numeral system probability distribution under ISO/IEC 18181-1:2024 clause C.2.5.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="alphabetSize">The number of alias buckets.</param>
    /// <returns>The symbol frequencies.</returns>
    /// <exception cref="InvalidDataException">A nonzero frequency lies outside the permitted alphabet.</exception>
    internal static int[] Read(ref JpegXlBits bits, int alphabetSize)
    {
        Span<int> counts = stackalloc int[MaximumEncodedAlphabet];
        counts.Clear();
        if (bits.Flag())
        {
            ReadSimple(ref bits, counts);
        }
        else if (bits.Flag())
        {
            ReadFlat(ref bits, counts);
        }
        else
        {
            ReadGeneral(ref bits, counts);
        }

        if (counts[alphabetSize..].ContainsAnyExcept(0))
        {
            throw new InvalidDataException("A JPEG XL ANS frequency lies outside the symbol alphabet.");
        }

        return counts[..alphabetSize].ToArray();
    }

    /// <summary>Reads a histogram with one or two symbols.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="counts">The destination for the frequencies.</param>
    /// <exception cref="InvalidDataException">The same symbol appears twice.</exception>
    private static void ReadSimple(ref JpegXlBits bits, scoped Span<int> counts)
    {
        var two = bits.Flag();
        var first = ReadVariableByte(ref bits);
        if (!two)
        {
            counts[first] = Range;
            return;
        }

        var second = ReadVariableByte(ref bits);
        if (first == second)
        {
            throw new InvalidDataException("A JPEG XL ANS distribution repeats a symbol.");
        }

        counts[first] = (int)bits.Read(LogRange);
        counts[second] = Range - counts[first];
    }

    /// <summary>Builds the uniform distribution across the specified alphabet.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="counts">The destination for the frequencies.</param>
    private static void ReadFlat(ref JpegXlBits bits, scoped Span<int> counts)
    {
        var length = ReadVariableByte(ref bits) + 1;
        var common = Range / length;
        var extra = Range % length;
        counts[..extra].Fill(common + 1);
        counts[extra..length].Fill(common);
    }

    /// <summary>Reads a logarithmic histogram, including its implied largest count.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="counts">The destination for the frequencies.</param>
    /// <exception cref="InvalidDataException">The represented frequencies do not fit the available probability.</exception>
    private static void ReadGeneral(ref JpegXlBits bits, scoped Span<int> counts)
    {
        var shift = ReadShift(ref bits);
        var length = ReadVariableByte(ref bits) + AlphabetBase;
        Span<int> logarithms = stackalloc int[MaximumEncodedAlphabet];
        var omit = ReadLogarithms(ref bits, logarithms[..length]);
        var total = ReadCounts(ref bits, counts[..length], logarithms[..length], omit, shift);
        if (total >= Range)
        {
            throw new InvalidDataException("A JPEG XL ANS histogram exceeds the normalised frequency.");
        }

        counts[omit] = Range - total;
    }

    /// <summary>Reads the mantissa precision of a logarithmic histogram.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The encoded precision shift.</returns>
    /// <exception cref="InvalidDataException">The precision shift is out of range.</exception>
    private static int ReadShift(ref JpegXlBits bits)
    {
        const int MaximumUnary = 3;
        var log = 0;
        while (log < MaximumUnary && bits.Flag())
        {
            log++;
        }

        var shift = ((int)bits.Read(log) | (1 << log)) - 1;
        if (shift > Repeat)
        {
            throw new InvalidDataException("Invalid JPEG XL ANS histogram precision.");
        }

        return shift;
    }

    /// <summary>Reads the count categories and chooses the first maximum category to omit.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="logarithms">The destination for the count categories.</param>
    /// <returns>The index of the omitted count.</returns>
    /// <exception cref="InvalidDataException">A repeat exceeds the alphabet or depends on the omitted count.</exception>
    private static int ReadLogarithms(ref JpegXlBits bits, scoped Span<int> logarithms)
    {
        const int RepeatBase = 4;
        var index = 0;
        var greatest = -1;
        var omit = -1;
        while (index < logarithms.Length)
        {
            var code = ReadLogarithm(ref bits);
            if (code == Repeat)
            {
                var count = ReadVariableByte(ref bits) + RepeatBase;
                if (count > logarithms.Length - index)
                {
                    throw new InvalidDataException("A JPEG XL ANS count repeat exceeds the alphabet.");
                }

                logarithms.Slice(index, count).Fill(Repeat);
                index += count;
                continue;
            }

            logarithms[index] = code;
            if (code > greatest)
            {
                greatest = code;
                omit = index;
            }

            index++;
        }

        if (omit < 0 || (omit + 1 < logarithms.Length && logarithms[omit + 1] == Repeat))
        {
            throw new InvalidDataException("A JPEG XL ANS histogram omits a repeated count.");
        }

        return omit;
    }

    /// <summary>Reads the explicit count bits after the logarithmic categories.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="counts">The destination for the frequencies.</param>
    /// <param name="logarithms">The count categories.</param>
    /// <param name="omit">The position whose frequency is implied.</param>
    /// <param name="shift">The mantissa precision.</param>
    /// <returns>The sum of the explicitly represented frequencies.</returns>
    private static int ReadCounts(ref JpegXlBits bits, scoped Span<int> counts, scoped ReadOnlySpan<int> logarithms, int omit, int shift)
    {
        var total = 0;
        var last = 0;
        for (var index = 0; index < logarithms.Length; index++)
        {
            if (index == omit)
            {
                continue;
            }

            if (logarithms[index] != Repeat)
            {
                last = ReadCount(ref bits, logarithms[index], shift);
            }

            counts[index] = last;
            total += last;
        }

        return total;
    }

    /// <summary>Reads the mantissa of one count.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="code">The count category.</param>
    /// <param name="shift">The mantissa precision.</param>
    /// <returns>The represented frequency.</returns>
    private static int ReadCount(ref JpegXlBits bits, int code, int shift)
    {
        if (code <= 1)
        {
            return code;
        }

        var log = code - 1;
        var precision = Math.Clamp(shift - ((LogRange - log) >> 1), 0, log);
        return (1 << log) + ((int)bits.Read(precision) << (log - precision));
    }

    /// <summary>Reads the standard variable-length integer for an eight-bit field.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The decoded value.</returns>
    private static int ReadVariableByte(ref JpegXlBits bits)
    {
        const int LengthBits = 3;
        if (!bits.Flag())
        {
            return 0;
        }

        var length = (int)bits.Read(LengthBits);
        return (1 << length) + (int)bits.Read(length);
    }

    /// <summary>Reads the static Huffman code for histogram logarithms.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The logarithmic count category.</returns>
    private static int ReadLogarithm(ref JpegXlBits bits)
    {
        const int ShortLength = 3;
        var code = bits.Read(ShortLength);
        return code switch
        {
            0x00 => 0x0A,
            0x02 => 0x07,
            0x04 => 0x06,
            0x05 => 0x08,
            0x06 => 0x09,
            _ => ReadLongLogarithm(ref bits, code),
        };
    }

    /// <summary>Reads the remainder of a long histogram category code.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="code">The low three bits of the category code.</param>
    /// <returns>The logarithmic count category.</returns>
    private static int ReadLongLogarithm(ref JpegXlBits bits, uint code)
    {
        const int ShortLength = 3;
        var extended = code | (bits.Read(1) << ShortLength);
        return extended switch
        {
            0x03 => 0x03,
            0x07 => 0x05,
            0x09 => 0x04,
            0x0B => 0x01,
            0x0F => 0x02,
            _ => ReadExtendedLogarithm(ref bits),
        };
    }

    /// <summary>Reads the final branch of the histogram category code.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The logarithmic count category.</returns>
    private static int ReadExtendedLogarithm(ref JpegXlBits bits)
    {
        const int Eleven = 11;
        if (bits.Flag())
        {
            return 0;
        }

        return bits.Flag() ? Eleven : LogRange + (int)bits.Read(1);
    }
}
