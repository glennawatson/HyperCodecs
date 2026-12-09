// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Flac;

/// <summary>Reads the residual of a subframe: the differences between the samples and what the predictor guessed, coded in partitions with Rice codes.</summary>
internal static class FlacResidual
{
    /// <summary>The bits of the coding method.</summary>
    private const int MethodBits = 2;

    /// <summary>The bits of the partition order.</summary>
    private const int PartitionOrderBits = 4;

    /// <summary>The highest coding method defined.</summary>
    private const uint LastMethod = 1;

    /// <summary>The bits of the Rice parameter of the first method.</summary>
    private const int ParameterBits = 4;

    /// <summary>The bits of the Rice parameter of the second method.</summary>
    private const int LongParameterBits = 5;

    /// <summary>The bits that say how many bits each sample of an unencoded partition has.</summary>
    private const int EscapedWidthBits = 5;

    /// <summary>Reads the residual.</summary>
    /// <typeparam name="T">The integer type of the receiving sample plane.</typeparam>
    /// <param name="reader">The bits, positioned at the start of the residual.</param>
    /// <param name="blockSize">The samples in the block, counting those the predictor takes as warm-up.</param>
    /// <param name="order">The samples at the start of the block that are warm-up and have no residual.</param>
    /// <param name="residual">Receives <c>blockSize - order</c> values.</param>
    /// <returns><see langword="false"/> when the residual is badly coded or runs past the end of the data.</returns>
    internal static bool Read<T>(ref MostSignificantBitReader reader, int blockSize, int order, Span<T> residual)
        where T : unmanaged, IBinaryInteger<T>
    {
        var method = reader.Read(MethodBits);
        var partitionOrder = (int)reader.Read(PartitionOrderBits);
        var partitions = 1 << partitionOrder;
        var partitionSize = blockSize >> partitionOrder;
        if (method > LastMethod || (blockSize & (partitions - 1)) != 0 || partitionSize < order)
        {
            return false;
        }

        var parameterBits = method == 0 ? ParameterBits : LongParameterBits;
        var escape = (1 << parameterBits) - 1;
        var written = 0;
        for (var partition = 0; partition < partitions; partition++)
        {
            var count = partition == 0 ? partitionSize - order : partitionSize;
            var parameter = (int)reader.Read(parameterBits);
            var target = residual.Slice(written, count);
            if (parameter == escape)
            {
                ReadEscaped(ref reader, target);
            }
            else if (!ReadRice(ref reader, parameter, target))
            {
                return false;
            }

            if (reader.IsOverrun)
            {
                return false;
            }

            written += count;
        }

        return true;
    }

    /// <summary>Reads a partition of Rice codes: a unary quotient, then the low bits of the remainder, folded so small numbers of both signs are short.</summary>
    /// <typeparam name="T">The signed integer type of the receiving sample plane.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="parameter">The number of low bits.</param>
    /// <param name="target">Receives the values.</param>
    /// <returns>Whether every folded symbol fits the range in RFC 9639 §9.2.7.3.</returns>
    private static bool ReadRice<T>(ref MostSignificantBitReader reader, int parameter, Span<T> target)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var index = 0; index < target.Length; index++)
        {
            var folded = reader.ReadRice(parameter);
            if (folded >= uint.MaxValue)
            {
                return false;
            }

            target[index] = T.CreateTruncating((int)(folded >> 1) ^ -(int)(folded & 1));
        }

        return true;
    }

    /// <summary>Reads a partition stored without coding, every value with the same number of bits.</summary>
    /// <typeparam name="T">The signed integer type of the receiving sample plane.</typeparam>
    /// <param name="reader">The bits.</param>
    /// <param name="target">Receives the values.</param>
    private static void ReadEscaped<T>(ref MostSignificantBitReader reader, Span<T> target)
        where T : unmanaged, IBinaryInteger<T>
    {
        var width = (int)reader.Read(EscapedWidthBits);
        if (width == 0)
        {
            target.Clear();
            return;
        }

        for (var index = 0; index < target.Length; index++)
        {
            target[index] = T.CreateTruncating(reader.ReadSigned(width));
        }
    }
}
