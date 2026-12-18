// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Decodes the run and scalar codes defined in RFC 9043 §3.8.2.</summary>
internal static class Ffv1RiceDecoder
{
    /// <summary>The highest folded value that can be expressed by the escape suffix.</summary>
    private const int MaximumFolded = byte.MaxValue + Ffv1RiceModel.EscapeOffset;

    /// <summary>Reads a zero-difference run, leaving the following level unread.</summary>
    /// <param name="bits">The sample data reader.</param>
    /// <param name="available">The samples remaining in the row.</param>
    /// <param name="index">The current run exponent index for this plane.</param>
    /// <returns>The length and whether a differing sample follows.</returns>
    /// <exception cref="InvalidDataException">The run crosses the end of the row.</exception>
    internal static Ffv1RiceDecoderRun ReadRun(ref MostSignificantBitReader bits, int available, ref int index)
    {
        var remaining = available;
        while (bits.ReadBit())
        {
            var step = 1 << Ffv1RiceModel.RunExponents[index];
            if (step <= remaining)
            {
                index++;
            }

            if (step >= remaining)
            {
                return new(available, false);
            }

            remaining -= step;
        }

        var extra = (int)bits.Read(Ffv1RiceModel.RunExponents[index]);
        if (extra >= remaining)
        {
            throw new InvalidDataException("An FFV1 Rice run terminates outside its row.");
        }

        index = Math.Max(0, index - 1);
        return new(available - remaining + extra, true);
    }

    /// <summary>Reads a bias-adjusted sample difference and updates its context.</summary>
    /// <param name="bits">The sample data reader.</param>
    /// <param name="state">The selected context's adaptive statistics.</param>
    /// <returns>The signed, wrapped sample difference.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadDifference(ref MostSignificantBitReader bits, ref Ffv1RiceState state)
    {
        var (error, drift, bias, count) = state;
        var folded = ReadFolded(ref bits, Ffv1RiceModel.Order(error, count));
        var difference = Ffv1RiceModel.ApplySign((folded >> 1) ^ -(folded & 1), drift, count);
        var sample = (sbyte)(difference + bias);
        state = Ffv1RiceModel.Advance(error + Math.Abs(difference), drift + difference, bias, count);
        return sample;
    }

    /// <summary>Reads an unsigned folded symbol before applying the adaptive sign and bias.</summary>
    /// <param name="bits">The sample data reader.</param>
    /// <param name="order">The adaptive suffix width.</param>
    /// <returns>The folded symbol.</returns>
    /// <exception cref="InvalidDataException">The prefix or escape suffix encodes an invalid value.</exception>
    internal static int ReadFolded(ref MostSignificantBitReader bits, int order)
    {
        var value = (int)bits.ReadRice(order, Ffv1RiceModel.EscapePrefix, Ffv1RiceModel.SampleBits, out var escaped);
        if (escaped)
        {
            value += Ffv1RiceModel.EscapeOffset;
            if (value < (Ffv1RiceModel.EscapePrefix << order))
            {
                throw new InvalidDataException("An FFV1 Rice escape represents a value that did not require an escape.");
            }

            return value;
        }

        if (value > MaximumFolded)
        {
            throw new InvalidDataException("An FFV1 Rice residual exceeds the coded sample precision.");
        }

        return value;
    }
}
