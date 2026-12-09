// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Expands FFV1 quantization runs and optional contexts under RFC 9043 §§4.1 and 4.2.15.</summary>
internal static class Ffv1QuantizationReader
{
    /// <summary>The number of gradient tables in a set.</summary>
    private const int Tables = 5;

    /// <summary>The positive-direction table entries before sign mirroring.</summary>
    private const int Half = Ffv1RangeStates.StateCount >> 1;

    /// <summary>The highest permitted context count.</summary>
    private const int MaximumContexts = 32_768;

    /// <summary>The bit position of the largest encoded run count.</summary>
    private const int RunExponent = 6;

    /// <summary>The bit position of the largest probability delta magnitude.</summary>
    private const int DeltaExponent = 7;

    /// <summary>Reads one set of gradient tables.</summary>
    /// <param name="reader">The configuration's default arithmetic decoder.</param>
    /// <returns>The set with default initial states.</returns>
    /// <exception cref="InvalidDataException">The runs or context count exceed their bounds.</exception>
    internal static Ffv1QuantizationSet Read(ref Ffv1RangeReader reader)
    {
        var values = new int[Tables * Ffv1RangeStates.StateCount];
        var scale = 1;
        for (var table = 0; table < Tables; table++)
        {
            var entries = values.AsSpan(table * Ffv1RangeStates.StateCount, Ffv1RangeStates.StateCount);
            var runs = ReadTable(ref reader, entries, scale);
            scale *= (runs << 1) - 1;
            if (scale > (MaximumContexts << 1) - 1)
            {
                throw new InvalidDataException("The FFV1 quantization set has too many contexts.");
            }
        }

        return new(values, (scale + 1) >> 1, null);
    }

    /// <summary>Reads memory states predicted from the preceding context in the same set.</summary>
    /// <param name="reader">The configuration's default arithmetic decoder.</param>
    /// <param name="set">The quantization set whose states are coded.</param>
    /// <returns>The set with its decoded initial probabilities.</returns>
    /// <exception cref="InvalidDataException">The table contains a zero probability or is truncated.</exception>
    internal static Ffv1QuantizationSet ReadInitialStates(ref Ffv1RangeReader reader, Ffv1QuantizationSet set)
    {
        Span<byte> deltaModels = stackalloc byte[Ffv1RangeStates.SymbolContexts * Ffv1RangeStates.SymbolContexts];
        deltaModels.Fill(Ffv1RangeStates.Initial);
        var initial = new byte[set.StateBytes];
        for (var index = 0; index < initial.Length; index++)
        {
            var states = deltaModels.Slice((index % Ffv1RangeStates.SymbolContexts) * Ffv1RangeStates.SymbolContexts, Ffv1RangeStates.SymbolContexts);
            var previous = index < Ffv1RangeStates.SymbolContexts ? Ffv1RangeStates.Initial : initial[index - Ffv1RangeStates.SymbolContexts];
            var value = (byte)(previous + reader.ReadInteger(states, signed: true, DeltaExponent));
            if (value == 0 || !reader.IsValid)
            {
                throw new InvalidDataException("The FFV1 initial probability table is invalid.");
            }

            initial[index] = value;
        }

        return set with { InitialStates = initial };
    }

    /// <summary>Reads positive runs and mirrors their signs for negative differences.</summary>
    /// <param name="reader">The configuration's arithmetic decoder.</param>
    /// <param name="table">The table receiving the signed offsets.</param>
    /// <param name="scale">The product of the preceding tables' context widths.</param>
    /// <returns>The number of positive runs.</returns>
    /// <exception cref="InvalidDataException">A run exceeds the positive table.</exception>
    private static int ReadTable(ref Ffv1RangeReader reader, Span<int> table, int scale)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        var index = 0;
        var value = 0;
        while (index < Half)
        {
            var count = reader.ReadInteger(states, signed: false, RunExponent) + 1;
            if (count > Half - index || !reader.IsValid)
            {
                throw new InvalidDataException("An FFV1 quantization run is invalid.");
            }

            table.Slice(index, count).Fill(value * scale);
            index += count;
            value++;
        }

        for (var sample = 1; sample < Half; sample++)
        {
            table[Ffv1RangeStates.StateCount - sample] = -table[sample];
        }

        table[Half] = -table[Half - 1];
        return value;
    }
}
