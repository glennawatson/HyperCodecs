// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Retains the most recent decoding table for one sequence alphabet.</summary>
/// <param name="entries">Storage for the largest allowed table.</param>
internal ref struct ZstandardSequenceTable(Span<ZstandardFiniteStateEntry> entries)
{
    /// <summary>The states of the current alphabet.</summary>
    private readonly Span<ZstandardFiniteStateEntry> _entries = entries;

    /// <summary>Gets the width of the initial state, or minus one before the first table.</summary>
    internal int Accuracy { get; private set; } = -1;

    /// <summary>Resolves a finite-state entry.</summary>
    /// <param name="state">The current bounded state.</param>
    /// <returns>The associated symbol and transition.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ZstandardFiniteStateEntry GetEntry(int state) => _entries[state];

    /// <summary>Applies a sequence symbol compression mode and consumes its table description if present.</summary>
    /// <param name="mode">The two-bit symbol compression mode.</param>
    /// <param name="alphabet">The symbol count, accuracy and predefined probabilities.</param>
    /// <param name="source">The remaining description and sequence bitstream.</param>
    /// <returns>The number of bytes consumed by this table description.</returns>
    /// <exception cref="InvalidDataException">The selected mode lacks a valid table.</exception>
    internal int Read(int mode, scoped ZstandardSequenceAlphabet alphabet, scoped ReadOnlySpan<byte> source)
    {
        const int Compressed = 2;
        const int Repeat = 3;
        switch (mode)
        {
            case 0:
            {
                ZstandardFiniteStateTable.Fill(alphabet.Predefined, alphabet.PredefinedAccuracy, _entries);
                Accuracy = alphabet.PredefinedAccuracy;
                return 0;
            }

            case 1:
            {
                if (source.IsEmpty || source[0] >= alphabet.Size)
                {
                    throw new InvalidDataException("An invalid Zstandard run-length sequence symbol was stored.");
                }

                _entries[0] = new(0, source[0], 0);
                Accuracy = 0;
                return 1;
            }

            case Compressed:
            {
                var consumed = ZstandardFiniteStateTable.ReadDescription(source, alphabet.Size, alphabet.AccuracyLimit, _entries, out var accuracy);
                Accuracy = accuracy;
                return consumed;
            }

            case Repeat when Accuracy >= 0:
            {
                return 0;
            }

            default:
            {
                throw new InvalidDataException("A Zstandard sequence cannot repeat an unavailable table.");
            }
        }
    }
}
