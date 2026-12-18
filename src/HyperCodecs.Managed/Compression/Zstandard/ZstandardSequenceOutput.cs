// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Restores literal and match bytes without reading past the generated frame history.</summary>
internal static class ZstandardSequenceOutput
{
    /// <summary>Copies the sequence's literal bytes and repeated match.</summary>
    /// <param name="sequence">The lengths and encoded offset of the sequence.</param>
    /// <param name="repeatOffsets">The repeat-offset history.</param>
    /// <param name="literals">The remaining literal bytes.</param>
    /// <param name="output">The output including the preceding decoded portion of this frame.</param>
    /// <param name="bounds">The current block's output and history limits.</param>
    /// <param name="position">The current output position, advanced past both parts of the sequence.</param>
    /// <exception cref="InvalidDataException">The literal or match data exceeds the block limits.</exception>
    internal static void Restore(
        ZstandardSequence sequence,
        scoped ref ZstandardRepeatOffsets repeatOffsets,
        scoped ReadOnlySpan<byte> literals,
        scoped Span<byte> output,
        in ZstandardOutputBounds bounds,
        ref int position)
    {
        var end = (long)position + sequence.LiteralLength + sequence.MatchLength;
        if (end > bounds.End || sequence.LiteralLength > literals.Length)
        {
            throw new InvalidDataException("A Zstandard sequence exceeds the block's decoded size.");
        }

        var matchStart = position + sequence.LiteralLength;
        var distance = repeatOffsets.Resolve(sequence.OffsetValue, sequence.LiteralLength);
        if (distance == 0 || distance > matchStart || distance > bounds.Window)
        {
            throw new InvalidDataException("A Zstandard match points beyond the available frame history.");
        }

        literals[..sequence.LiteralLength].CopyTo(output[position..]);
        CopyMatch(output, matchStart, (int)distance, sequence.MatchLength);
        position = (int)end;
    }

    /// <summary>Copies a match even when it repeats bytes written earlier in the same match.</summary>
    /// <param name="output">The frame output and its available history.</param>
    /// <param name="start">The first bytes to write.</param>
    /// <param name="distance">The verified backward distance.</param>
    /// <param name="length">The size of the match.</param>
    private static void CopyMatch(Span<byte> output, int start, int distance, int length)
    {
        var destination = output.Slice(start, length);
        if (distance == 1)
        {
            destination.Fill(output[start - 1]);
            return;
        }

        var initial = Math.Min(distance, length);
        output.Slice(start - distance, initial).CopyTo(destination);
        for (var copied = initial; copied < length;)
        {
            var count = Math.Min(copied, length - copied);
            destination[..count].CopyTo(destination[copied..]);
            copied += count;
        }
    }
}
