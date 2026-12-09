// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Reads coefficients using the decoding rules in SMPTE RDD 36 §7.1.1.</summary>
internal static class ProResTestCoefficients
{
    /// <summary>The signed map uses an even code for positive values and an odd code for negative values.</summary>
    private const int SignRadix = 2;

    /// <summary>The most zero padding bits allowed after the final code.</summary>
    private const int MaximumPaddingBits = 7;

    /// <summary>Reads the coefficient array without using any of the encoder's codebooks.</summary>
    /// <param name="bytes">One byte-aligned component stream.</param>
    /// <param name="blockCount">The number of blocks in the component.</param>
    /// <param name="coefficients">The reconstructed coefficient array.</param>
    /// <exception cref="InvalidDataException">The entropy data do not meet the component syntax.</exception>
    internal static void Read(ReadOnlySpan<byte> bytes, int blockCount, Span<int> coefficients)
    {
        coefficients.Clear();
        var reader = new MostSignificantBitReader(bytes);
        ReadAverage(ref reader, coefficients[..blockCount]);
        ReadDetail(ref reader, coefficients[blockCount..]);
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("The coefficient data ended inside a codeword.");
        }
    }

    /// <summary>Recovers the DC coefficients using SMPTE RDD 36 Table 9.</summary>
    /// <param name="reader">The component input bits.</param>
    /// <param name="output">The DC coefficient of each block.</param>
    private static void ReadAverage(scoped ref MostSignificantBitReader reader, scoped Span<int> output)
    {
        const int FirstOrder = 5;
        const int DefaultOrder = 3;
        const int CombinedCase = 2;
        var value = Signed(Decode(ref reader, 0, 0, FirstOrder));
        var previousDifference = DefaultOrder;
        output[0] = value;
        for (var index = 1; index < output.Length; index++)
        {
            var symbol = Math.Abs(previousDifference) switch
            {
                0 => Decode(ref reader, 0, 0, 0),
                1 => Decode(ref reader, 0, 0, 1),
                CombinedCase => Decode(ref reader, CombinedCase, CombinedCase, DefaultOrder),
                _ => Decode(ref reader, 0, 0, DefaultOrder),
            };
            var difference = Signed(symbol);
            previousDifference = previousDifference < 0 ? -difference : difference;
            value += previousDifference;
            output[index] = value;
        }
    }

    /// <summary>Recovers the AC coefficients using SMPTE RDD 36 Tables 10 and 11.</summary>
    /// <param name="reader">The component input bits.</param>
    /// <param name="output">The consecutive AC coefficients, including implicit zeroes.</param>
    /// <exception cref="InvalidDataException">A codeword overflows the available coefficient slots.</exception>
    private static void ReadDetail(scoped ref MostSignificantBitReader reader, scoped Span<int> output)
    {
        const int InitialRun = 4;
        var priorRun = InitialRun;
        var priorLevel = 1;
        var position = 0;
        while (reader.BitsLeft > 0 && (reader.BitsLeft > MaximumPaddingBits || reader.Peek((int)reader.BitsLeft) != 0))
        {
            priorRun = DecodeRun(ref reader, priorRun);
            priorLevel = DecodeLevel(ref reader, priorLevel);
            position += priorRun;
            if (reader.IsOverrun || (uint)position >= (uint)output.Length)
            {
                throw new InvalidDataException("A ProRes run extends past its slice component.");
            }

            var negative = reader.ReadBit();
            output[position] = negative ? -priorLevel - 1 : priorLevel + 1;
            position++;
        }
    }

    /// <summary>Reads the next zero run from Table 10.</summary>
    /// <param name="reader">The remaining bits.</param>
    /// <param name="previous">The last run length.</param>
    /// <returns>The next run length.</returns>
    private static int DecodeRun(scoped ref MostSignificantBitReader reader, int previous)
    {
        const int Twice = 2;
        const int Triple = 3;
        const int FourthRun = 4;
        const int LastSmallRun = 8;
        const int LastMediumRun = 14;
        return previous switch
        {
            <= 1 => Decode(ref reader, Triple, 0, 1),
            <= Triple => Decode(ref reader, Twice, 0, 1),
            FourthRun => Decode(ref reader, 0, 0, 0),
            <= LastSmallRun => Decode(ref reader, Twice, 1, Twice),
            <= LastMediumRun => Decode(ref reader, 0, 0, 1),
            _ => Decode(ref reader, 0, 0, Twice),
        };
    }

    /// <summary>Reads the next magnitude symbol from Table 11.</summary>
    /// <param name="reader">The remaining bits.</param>
    /// <param name="previous">The last magnitude symbol.</param>
    /// <returns>One less than the coefficient magnitude.</returns>
    private static int DecodeLevel(scoped ref MostSignificantBitReader reader, int previous)
    {
        const int Twice = 2;
        const int Triple = 3;
        const int LastMediumLevel = 7;
        return previous switch
        {
            0 => Decode(ref reader, Triple, 0, Twice),
            1 => Decode(ref reader, Twice, 0, 1),
            Twice => Decode(ref reader, Triple, 0, 1),
            Triple => Decode(ref reader, 0, 0, 0),
            <= LastMediumLevel => Decode(ref reader, 0, 0, 1),
            _ => Decode(ref reader, 0, 0, Twice),
        };
    }

    /// <summary>Recovers one Rice or exponential-Golomb combination symbol.</summary>
    /// <param name="reader">The remaining data.</param>
    /// <param name="riceLevels">The number of prefixes assigned to Rice symbols.</param>
    /// <param name="rice">The Rice order.</param>
    /// <param name="exponent">The exponential order.</param>
    /// <returns>The unsigned symbol.</returns>
    private static int Decode(scoped ref MostSignificantBitReader reader, int riceLevels, int rice, int exponent)
    {
        var prefix = reader.ReadUnary();
        if (prefix < riceLevels)
        {
            return (prefix << rice) + (int)reader.Read(rice);
        }

        var suffixBits = prefix - riceLevels + exponent;
        return (riceLevels << rice) + (1 << suffixBits) + (int)reader.Read(suffixBits) - (1 << exponent);
    }

    /// <summary>Inverts the signed coefficient map in SMPTE RDD 36 Table 8.</summary>
    /// <param name="symbol">The unsigned coefficient symbol.</param>
    /// <returns>The signed coefficient.</returns>
    private static int Signed(int symbol) => (symbol & 1) == 0 ? symbol / SignRadix : -(symbol + 1) / SignRadix;
}
