// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Codes signed values and out-of-band codes with the Annex A arithmetic model.</summary>
internal static class ArithmeticIntegers
{
    /// <summary>The number of probability states needed by all integer coders in one segment.</summary>
    internal const int StateCount = ((int)IntegerContext.RefinedY + 1) * ContextCount;

    /// <summary>The height, width and export states used by a direct-coded symbol dictionary.</summary>
    internal const int DirectDictionaryStateCount = ((int)IntegerContext.Export + 1) * ContextCount;

    /// <summary>The 512 probability contexts for each integer coder.</summary>
    private const int ContextCount = 0x200;

    /// <summary>The ninth bit in the saved bit history.</summary>
    private const int HistoryBit = 0x100;

    /// <summary>The low eight bits of the saved bit history.</summary>
    private const int HistoryMask = HistoryBit - 1;

    /// <summary>Gets the number of bits after the prefix in each magnitude range.</summary>
    private static ReadOnlySpan<byte> MagnitudeBits => [0x02, 0x04, 0x06, 0x08, 0x0C, 0x20];

    /// <summary>Gets the magnitude bases of the ranges in T.88 Table A.1.</summary>
    private static ReadOnlySpan<ushort> MagnitudeBases => [0x0000, 0x0004, 0x0014, 0x0054, 0x0154, 0x1154];

    /// <summary>Reads an integer where the enclosing field does not permit an out-of-band code.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="states">The states for all integer coders in the segment.</param>
    /// <param name="kind">The integer coder to use for this field.</param>
    /// <returns>The decoded signed value.</returns>
    /// <exception cref="InvalidDataException">The field uses an out-of-band code instead of an integer.</exception>
    internal static int ReadRequired(scoped ref ArithmeticDecoder decoder, scoped Span<byte> states, IntegerContext kind) =>
        Read(ref decoder, states, kind) ?? throw new InvalidDataException("An unexpected JBIG2 out-of-band code replaces a required integer.");

    /// <summary>Reads an integer or the out-of-band code from a specific context.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="states">The states for all integer coders in the segment.</param>
    /// <param name="kind">The integer coder to use for this field.</param>
    /// <returns>The decoded value, or null for out of band.</returns>
    /// <exception cref="InvalidDataException">The integer does not fit the signed range.</exception>
    internal static int? Read(scoped ref ArithmeticDecoder decoder, scoped Span<byte> states, IntegerContext kind)
    {
        var contexts = states.Slice((int)kind * ContextCount, ContextCount);
        var history = 1;
        var negative = ReadBit(ref decoder, contexts, ref history) != 0;
        var range = 0;
        while (range < MagnitudeBits.Length - 1 && ReadBit(ref decoder, contexts, ref history) != 0)
        {
            range++;
        }

        uint magnitude = 0;
        for (var remaining = MagnitudeBits[range]; remaining != 0; remaining--)
        {
            magnitude = (magnitude << 1) | (uint)ReadBit(ref decoder, contexts, ref history);
        }

        var value = (long)magnitude + MagnitudeBases[range];
        if (negative)
        {
            if (value == 0)
            {
                return null;
            }

            value = -value;
        }

        if (value is < int.MinValue or > int.MaxValue)
        {
            throw new InvalidDataException("A JBIG2 integer exceeds its signed range.");
        }

        return (int)value;
    }

    /// <summary>Writes a signed integer or out-of-band code with the Table A.1 magnitude ranges.</summary>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="states">The states for all integer coders in the segment.</param>
    /// <param name="kind">The integer coder to use for this field.</param>
    /// <param name="value">The integer, or null for out of band.</param>
    internal static void Write(scoped ref ArithmeticEncoder encoder, scoped Span<byte> states, IntegerContext kind, int? value)
    {
        var contexts = states.Slice((int)kind * ContextCount, ContextCount);
        var magnitude = (uint)Math.Abs((long)value.GetValueOrDefault());
        var history = 1;
        WriteBit(ref encoder, contexts, ref history, value is null or < 0 ? 1 : 0);
        var range = 0;
        var bases = MagnitudeBases;
        while (range < bases.Length - 1 && magnitude >= bases[range + 1])
        {
            WriteBit(ref encoder, contexts, ref history, 1);
            range++;
        }

        if (range < bases.Length - 1)
        {
            WriteBit(ref encoder, contexts, ref history, 0);
        }

        var residual = magnitude - bases[range];
        for (var bit = MagnitudeBits[range] - 1; bit >= 0; bit--)
        {
            WriteBit(ref encoder, contexts, ref history, (int)((residual >> bit) & 1));
        }
    }

    /// <summary>Reads a bit and retains up to eight previous bits under a leading one.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="contexts">The states for this integer coder.</param>
    /// <param name="history">The accumulated history and leading one.</param>
    /// <returns>The decoded bit.</returns>
    private static int ReadBit(scoped ref ArithmeticDecoder decoder, scoped Span<byte> contexts, ref int history)
    {
        var bit = decoder.ReadBit(ref contexts[history]);
        history = Advance(history, bit);
        return bit;
    }

    /// <summary>Writes a decision and updates the Annex A prefix history.</summary>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="contexts">The states for this integer coder.</param>
    /// <param name="history">The accumulated history and leading one.</param>
    /// <param name="bit">The coded decision.</param>
    private static void WriteBit(scoped ref ArithmeticEncoder encoder, scoped Span<byte> contexts, ref int history, int bit)
    {
        encoder.WriteBit(ref contexts[history], bit);
        history = Advance(history, bit);
    }

    /// <summary>Keeps up to eight previous bits under the leading one.</summary>
    /// <param name="history">The previous prefix history.</param>
    /// <param name="bit">The new decision.</param>
    /// <returns>The next probability state index.</returns>
    private static int Advance(int history, int bit)
    {
        var next = (history << 1) | bit;
        return history < HistoryBit ? next : (next & HistoryMask) | HistoryBit;
    }
}
