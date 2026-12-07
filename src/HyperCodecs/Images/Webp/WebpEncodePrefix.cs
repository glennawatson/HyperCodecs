// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Assigns canonical VP8L prefix codes and reverses their bit order for emission.</summary>
internal static class WebpEncodePrefix
{
    /// <summary>The maximum prefix length in a VP8L pixel alphabet.</summary>
    internal const int MaximumLength = 15;

    /// <summary>Builds the prefix lengths and the corresponding on-wire codes.</summary>
    /// <param name="frequencies">Occurrences of each symbol in the output stream.</param>
    /// <param name="lengths">Receives the canonical tree lengths used in its description.</param>
    /// <param name="codes">Receives the reversed bit fields for emitting symbols.</param>
    /// <param name="maximumLength">The length limit of this tree's description.</param>
    internal static void Build(ReadOnlySpan<int> frequencies, Span<byte> lengths, Span<WebpEncodeCode> codes, int maximumLength)
    {
        codes.Clear();
        if (WebpHuffmanLengths.Build(frequencies, lengths, maximumLength) == 1)
        {
            return;
        }

        Span<int> next = stackalloc int[MaximumLength + 1];
        SetStartingCodes(lengths, next);
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            var length = lengths[symbol];
            if (length == 0)
            {
                continue;
            }

            codes[symbol] = new(Reverse(next[length], length), length);
            next[length]++;
        }
    }

    /// <summary>Reserves canonical code ranges in increasing order of length.</summary>
    /// <param name="lengths">The length for each symbol.</param>
    /// <param name="next">Receives the first code for each length.</param>
    private static void SetStartingCodes(ReadOnlySpan<byte> lengths, Span<int> next)
    {
        Span<int> counts = stackalloc int[MaximumLength + 1];
        counts.Clear();
        foreach (var length in lengths)
        {
            counts[length]++;
        }

        counts[0] = 0;
        var first = 0;
        for (var length = 1; length < next.Length; length++)
        {
            first = (first + counts[length - 1]) << 1;
            next[length] = first;
        }
    }

    /// <summary>Reverses a prefix so its root decision occupies the first written bit.</summary>
    /// <param name="value">The canonical prefix code.</param>
    /// <param name="length">The meaningful low bits.</param>
    /// <returns>The reversed prefix code.</returns>
    private static ushort Reverse(int value, int length)
    {
        var reversed = 0;
        for (var bit = 0; bit < length; bit++)
        {
            reversed = (reversed << 1) | (value & 1);
            value >>= 1;
        }

        return (ushort)reversed;
    }
}
