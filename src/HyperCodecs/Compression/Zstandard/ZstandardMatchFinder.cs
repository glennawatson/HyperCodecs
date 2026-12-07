// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Finds a greedy sequence of non-overlapping matches inside one Zstandard block.</summary>
internal static class ZstandardMatchFinder
{
    /// <summary>The least number of matching bytes to represent as a sequence.</summary>
    internal const int MinimumMatch = sizeof(uint);

    /// <summary>The number of rolling hash slots.</summary>
    internal const int HashCount = 1 << HashBits;

    /// <summary>The number of high hash bits used to find an earlier four-byte prefix.</summary>
    private const int HashBits = 15;

    /// <summary>A multiplicative hash that spreads four-byte prefixes before indexing the table.</summary>
    private const uint HashMultiplier = 0x9E3779B1;

    /// <summary>Finds profitable matches and records the literal bytes preceding them.</summary>
    /// <param name="input">One uncompressed block.</param>
    /// <param name="hashSlots">Temporary history for this block.</param>
    /// <param name="matches">Space for every possible minimum-length match.</param>
    /// <param name="literalCount">The total number of unpaired literal bytes.</param>
    /// <param name="token">Cancels the scan between matched or unmatched candidate positions.</param>
    /// <returns>The number of recorded matches.</returns>
    internal static int Find(ReadOnlySpan<byte> input, Span<int> hashSlots, Span<ZstandardEncodeMatch> matches, out int literalCount, CancellationToken token)
    {
        const int HashShift = (sizeof(uint) * 8) - HashBits;
        hashSlots.Fill(-1);
        var count = 0;
        var position = 0;
        var literalStart = 0;
        var matched = 0;
        while (position <= input.Length - MinimumMatch)
        {
            token.ThrowIfCancellationRequested();
            var current = BinaryPrimitives.ReadUInt32LittleEndian(input[position..]);
            var hash = (int)(unchecked(current * HashMultiplier) >> HashShift);
            var previous = hashSlots[hash];
            hashSlots[hash] = position;
            if (previous < 0 || BinaryPrimitives.ReadUInt32LittleEndian(input[previous..]) != current)
            {
                position++;
                continue;
            }

            var length = MinimumMatch + input[(previous + MinimumMatch)..].CommonPrefixLength(input[(position + MinimumMatch)..]);
            matches[count] = new(literalStart, position - literalStart, length, position - previous);
            count++;
            matched += length;
            position += length;
            literalStart = position;
        }

        literalCount = input.Length - matched;
        return count;
    }
}
